using Timberborn.WaterBuildings;
using Wildfire.Timberborn.Automation;
using Timberborn.BaseComponentSystem;
using Timberborn.Buildings;
using Timberborn.EntityPanelSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.TemplateSystem;
using UnityEngine;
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
    private bool _supported, _instrument;

    public StructureRecoveryFragment(ILoc loc, TimberbornFireRuntime runtime, TimberbornOwnedStructureRebuildApi rebuild)
    { _loc = loc; _runtime = runtime; _rebuild = rebuild; }

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireStructureRecovery");
        _description = FirePanel.Text();
        _result = FirePanel.Text();
        _button = new Button(Rebuild) { text = _loc.T("Wildfire.Recovery.Rebuild") };
        _button.style.height = 28;
        _button.style.marginTop = 6; _button.style.marginBottom = 4;
        _button.style.backgroundColor = new Color(.07f, .27f, .25f);
        _button.style.color = new Color(.93f, .89f, .73f);
        _button.style.borderTopWidth = _button.style.borderBottomWidth = 2;
        _button.style.borderLeftWidth = _button.style.borderRightWidth = 2;
        _button.style.borderTopColor = _button.style.borderBottomColor = new Color(.55f, .43f, .24f);
        _button.style.borderLeftColor = _button.style.borderRightColor = new Color(.55f, .43f, .24f);
        _root.Add(_description); _root.Add(_button); _root.Add(_result);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _entity = entity.GetComponent<EntityComponent>();
        _instrument = entity.GetComponent<FieldSensor>();
        _status = entity.GetComponent<OwnedStructureFireStatus>();
        var template = _status is null ? string.Empty : entity.GetComponent<TemplateSpec>().TemplateName;
        _supported = TimberbornOwnedStructureRebuildApi.Supports(template);
        _result.text = "";
        if (_supported)
        {
            var cost = TimberbornConstructionMaterials.Read(entity.GetComponent<Building>().Spec);
            var text = string.Join(", ", cost.Select(item => $"{item.Amount} {_loc.T($"Good.{item.ResourceId}.PluralDisplayName")}"));
            bool deck = TimberbornOwnedStructureRebuildApi.IsSinglePlatform(template);
            _description.text = _loc.T(deck ? "Wildfire.Recovery.Platform" : "Wildfire.Recovery.FullCost", text);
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
        if (!_status.Damaged && (_instrument || !_status.Dangerous)) { _root.style.display = DisplayStyle.None; return; }
        _root.style.display = DisplayStyle.Flex;
        _button.style.display = _supported ? DisplayStyle.Flex : DisplayStyle.None;
        bool enabled = _supported && _status.Damaged && !_status.Dangerous && _runtime.CanRebuildOwnedStructure;
        _button.SetEnabled(enabled);
        _button.style.opacity = enabled ? 1f : .45f;
    }

    private void Rebuild()
    {
        if (_entity is null || !_entity || _entity.Deleted) return;
        _result.text = _loc.T(_runtime.RebuildOwnedStructure(_entity.EntityId, _rebuild));
    }
}
