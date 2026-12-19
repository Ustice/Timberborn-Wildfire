using Timberborn.Automation;
using Timberborn.BlockObjectAccesses;
using Timberborn.BlockSystem;
using Timberborn.BuildingsNavigation;
using Timberborn.MapStateSystem;
using Timberborn.Navigation;
using Timberborn.WaterBuildings;
using Timberborn.BaseComponentSystem;
using Timberborn.Buildings;
using Timberborn.DwellingSystem;
using Timberborn.EnterableSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.Stockpiles;
using Timberborn.TemplateSystem;
using Timberborn.Workshops;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>Player-selected full-cost replacement; eligibility is rechecked at the mutation boundary.</summary>
public sealed class StructureRecoveryFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly IDistrictService _districts;
    private readonly MapSize _map;
    private readonly TimberbornFireRuntime _runtime;
    private readonly TimberbornOwnedStructureRebuildApi _rebuild;
    private VisualElement _root = null!;
    private Label _description = null!, _result = null!;
    private Button _button = null!;
    private EntityComponent? _entity;
    private Automator? _automator;
    private OwnedStructureFireStatus? _status;
    private bool _supported;
    private Stockpile? _storage;
    private Manufactory? _workshop;
    private Dwelling? _home;
    private Enterable? _entrance;
    private string? _blocker;

    public StructureRecoveryFragment(ILoc loc, TimberbornFireRuntime runtime, TimberbornOwnedStructureRebuildApi rebuild,
        IDistrictService districts, MapSize map)
    {
        _loc = loc;
        _runtime = runtime;
        _rebuild = rebuild;
        _districts = districts;
        _map = map;
    }

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireStructureRecovery");
        _description = FirePanel.Text();
        _result = FirePanel.Text();
        _button = FirePanel.ActionButton(_loc.T("Wildfire.Recovery.Rebuild"), Rebuild);
        _root.Add(_description); _root.Add(_button); _root.Add(_result);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _entity = entity.GetComponent<EntityComponent>();
        _automator = entity.GetComponent<Automator>();
        _status = entity.GetComponent<OwnedStructureFireStatus>();
        var template = _status is null ? string.Empty : entity.GetComponent<TemplateSpec>().TemplateName;
        bool storage = TimberbornOwnedStructureRebuildApi.IsStorage(template);
        bool housing = TimberbornOwnedStructureRebuildApi.IsHousing(template);
        bool workshop = TimberbornOwnedStructureRebuildApi.IsWorkshop(template);
        _workshop = workshop ? entity.GetComponent<Manufactory>() : null;
        _storage = storage ? entity.GetComponent<Stockpile>() : null;
        _home = housing ? entity.GetComponent<Dwelling>() : null;
        _entrance = storage || housing || workshop ? entity.GetComponent<Enterable>() : null;
        _supported = TimberbornOwnedStructureRebuildApi.Supports(template) &&
            (!workshop || (_workshop is not null && _entrance is not null)) &&
            (!storage || _storage is not null) && (!housing || (_home is not null && _entrance is not null));
        _blocker = null;
        _result.text = "";
        _description.text = _supported
            ? DescribeCost(entity.GetComponent<Building>(), template)
            : _loc.T(entity.GetComponent<Floodgate>() ? "Wildfire.Recovery.Gate" : "Wildfire.Recovery.Unsupported");
        if (_supported && _status is { Damaged: true } && OutsideDistrict(entity))
            _description.text += "\n" + _loc.T("Wildfire.Recovery.NoAccess");
        UpdateFragment();
    }

    // A finished building has cleared its construction accesses. Ask the same generator
    // as a new site, once on selection. The player can still queue work ahead of a path.
    private bool OutsideDistrict(BaseComponent entity)
    {
        if (entity.GetComponent<IConstructionSiteAccessProvider>() != null ||
            !entity.TryGetComponent(out BlockObjectAccessGenerator generator)) return false;
        int floor = entity.GetComponent<BlockObject>().CoordinatesAtBaseZ.z;
        return !generator.GenerateAccesses(floor - 1, _map.TotalSize.z - 1)
            .Any(_districts.IsOnInstantDistrictRoadSpill);
    }

    private string DescribeCost(Building building, string template)
    {
        var cost = TimberbornConstructionMaterials.Read(building.Spec);
        var text = string.Join(", ", cost.Select(item =>
        {
            string name = item.Amount == 1 ? "DisplayName" : "PluralDisplayName";
            return $"{item.Amount} {_loc.T($"Good.{item.ResourceId}.{name}")}";
        }));
        if (_workshop is not null)
            return _loc.T(TimberbornOwnedStructureRebuildApi.IsPoweredWorkshop(template)
                ? "Wildfire.Recovery.PoweredWorkshop" : "Wildfire.Recovery.Workshop", text);
        if (_storage is not null) return _loc.T("Wildfire.Recovery.Storage", text);
        if (_home is not null) return _loc.T("Wildfire.Recovery.Housing", text, _home.MaxBeavers);
        if (TimberbornOwnedStructureRebuildApi.IsSinglePlatform(template)) return _loc.T("Wildfire.Recovery.Platform", text);
        if (TimberbornOwnedStructureRebuildApi.IsPowerShaft(template)) return _loc.T("Wildfire.Recovery.Shaft", text);
        if (TimberbornOwnedStructureRebuildApi.IsGeothermal(template)) return _loc.T("Wildfire.Recovery.Geothermal", text);
        return _loc.T("Wildfire.Recovery.FullCost", text);
    }

    public void ClearFragment()
    {
        _entity = null;
        _automator = null;
        _status = null;
        _storage = null;
        _workshop = null;
        _home = null;
        _entrance = null;
        _root.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (_entity is null || !_entity || _entity.Deleted || _status is null || !_status)
        { ClearFragment(); return; }
        // Nearby heat alone needs a safety warning, not a rebuilding prompt.
        if (!_status.Damaged) { _root.style.display = DisplayStyle.None; return; }
        _root.style.display = DisplayStyle.Flex;
        _button.style.display = _supported ? DisplayStyle.Flex : DisplayStyle.None;
        var blocker = CurrentBlocker();
        if (_blocker != blocker)
        {
            _blocker = blocker;
            _result.text = blocker is null ? "" : _loc.T("Wildfire.Recovery." + blocker);
        }
        bool enabled = _supported && blocker is null && !_status.Dangerous && _runtime.CanRebuildOwnedStructure;
        _button.SetEnabled(enabled);
        _button.style.opacity = enabled ? 1f : .45f;
    }

    // Observe the selection only. The support stack and full fire field are
    // checked under the native transaction guard when the player confirms.
    private string? CurrentBlocker()
    {
        if (_supported && TimberbornOwnedStructureRebuildApi.HasWiring(_automator)) return "Wired";
        if (_workshop is not null)
            return TimberbornOwnedStructureRebuildApi.WorkshopBlocker(_workshop.Inventory, _entrance);
        if (_storage is not null)
            return TimberbornOwnedStructureRebuildApi.StorageBlocker(_storage.Inventory, _entrance);
        if (_home is not null && _entrance is not null && !TimberbornOwnedStructureRebuildApi.Vacant(_home, _entrance))
            return "Occupied";
        return null;
    }

    private void Rebuild()
    {
        if (_entity is null || !_entity || _entity.Deleted) return;
        _result.text = _loc.T(_runtime.RebuildOwnedStructure(_entity.EntityId, _rebuild));
    }
}
