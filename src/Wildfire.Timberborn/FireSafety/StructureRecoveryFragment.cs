using Timberborn.WaterBuildings;
using Timberborn.BaseComponentSystem;
using Timberborn.Buildings;
using Timberborn.DwellingSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.TemplateSystem;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>Player-selected full-cost replacement; eligibility is rechecked at the mutation boundary.</summary>
public sealed class StructureRecoveryFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly TimberbornFireRuntime _runtime;
    private readonly TimberbornOwnedStructureRebuildApi _rebuild;
    private VisualElement _root = null!;
    private Label _description = null!, _result = null!;
    private Button _button = null!;
    private EntityComponent? _entity;
    private OwnedStructureFireStatus? _status;
    private bool _supported;

    public StructureRecoveryFragment(ILoc loc, TimberbornFireRuntime runtime, TimberbornOwnedStructureRebuildApi rebuild)
    { _loc = loc; _runtime = runtime; _rebuild = rebuild; }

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
        _status = entity.GetComponent<OwnedStructureFireStatus>();
        var template = _status is null ? string.Empty : entity.GetComponent<TemplateSpec>().TemplateName;
        _supported = TimberbornOwnedStructureRebuildApi.Supports(template);
        _result.text = "";
        if (_supported)
        {
            var cost = TimberbornConstructionMaterials.Read(entity.GetComponent<Building>().Spec);
            var text = string.Join(", ", cost.Select(item => $"{item.Amount} {_loc.T($"Good.{item.ResourceId}.PluralDisplayName")}"));
            if (TimberbornOwnedStructureRebuildApi.IsHousing(template))
            {
                _supported = entity.TryGetComponent(out Dwelling dwelling);
                _description.text = _supported ? _loc.T("Wildfire.Recovery.Housing", text, dwelling.MaxBeavers)
                    : _loc.T("Wildfire.Recovery.Unsupported");
            }
            else
            {
                bool deck = TimberbornOwnedStructureRebuildApi.IsSinglePlatform(template);
                _description.text = _loc.T(deck ? "Wildfire.Recovery.Platform" : "Wildfire.Recovery.FullCost", text);
            }
        }
        else _description.text = _loc.T(entity.GetComponent<Floodgate>()
            ? "Wildfire.Recovery.Gate" : "Wildfire.Recovery.Unsupported");
        UpdateFragment();
    }

    public void ClearFragment()
    { _entity = null; _status = null; _root.style.display = DisplayStyle.None; }

    public void UpdateFragment()
    {
        if (_entity is null || !_entity || _entity.Deleted || _status is null || !_status)
        { ClearFragment(); return; }
        // Nearby heat alone needs a safety warning, not a rebuilding prompt.
        if (!_status.Damaged) { _root.style.display = DisplayStyle.None; return; }
        _root.style.display = DisplayStyle.Flex;
        _button.style.display = _supported ? DisplayStyle.Flex : DisplayStyle.None;
        bool enabled = _supported && !_status.Dangerous && _runtime.CanRebuildOwnedStructure;
        _button.SetEnabled(enabled);
        _button.style.opacity = enabled ? 1f : .45f;
    }

    private void Rebuild()
    {
        if (_entity is null || !_entity || _entity.Deleted) return;
        _result.text = _loc.T(_runtime.RebuildOwnedStructure(_entity.EntityId, _rebuild));
    }
}
