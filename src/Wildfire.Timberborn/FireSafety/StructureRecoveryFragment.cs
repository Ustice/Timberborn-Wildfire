using Timberborn.BaseComponentSystem;
using Timberborn.Buildings;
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
        _root = new VisualElement { name = "WildfireStructureRecovery" };
        _root.style.paddingLeft = 8; _root.style.paddingRight = 8;
        _root.style.paddingTop = 6; _root.style.paddingBottom = 6;
        _description = new Label(); _description.style.whiteSpace = WhiteSpace.Normal;
        _result = new Label(); _result.style.whiteSpace = WhiteSpace.Normal;
        _button = new Button(Rebuild) { text = _loc.T("Wildfire.Recovery.Rebuild") };
        _root.Add(_description); _root.Add(_button); _root.Add(_result);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _entity = entity.GetComponent<EntityComponent>();
        _status = entity.GetComponent<OwnedStructureFireStatus>();
        _supported = _status is not null && TimberbornOwnedStructureRebuildApi.Supports(entity.GetComponent<TemplateSpec>().TemplateName);
        _result.text = "";
        if (_supported)
        {
            var cost = TimberbornConstructionMaterials.Read(entity.GetComponent<Building>().Spec);
            var text = string.Join(", ", cost.Select(item => $"{item.Amount} {_loc.T($"Good.{item.ResourceId}.PluralDisplayName")}"));
            _description.text = _loc.T("Wildfire.Recovery.FullCost", text);
        }
        else _description.text = _loc.T("Wildfire.Recovery.Unsupported");
        UpdateFragment();
    }

    public void ClearFragment()
    { _entity = null; _status = null; _root.style.display = DisplayStyle.None; }

    public void UpdateFragment()
    {
        if (_entity is null || !_entity || _entity.Deleted || _status is null || !_status)
        { ClearFragment(); return; }
        if (!_status.Damaged && !_status.Dangerous) { _root.style.display = DisplayStyle.None; return; }
        _root.style.display = DisplayStyle.Flex;
        _button.style.display = _supported ? DisplayStyle.Flex : DisplayStyle.None;
        _button.SetEnabled(_supported && _status.Damaged && !_status.Dangerous && _runtime.CanRebuildOwnedStructure);
    }

    private void Rebuild()
    {
        if (_entity is null || !_entity || _entity.Deleted) return;
        _result.text = _loc.T(_runtime.RebuildOwnedStructure(_entity.EntityId, _rebuild));
    }
}
