using System.Reflection;
using Timberborn.AssetSystem;
using Timberborn.BatchControl;
using Timberborn.CoreUI;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using Timberborn.TooltipSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.FireBell;

public sealed class BrigadeWorkplacesTab : ILoadableSingleton, ILateUpdatableSingleton, IUnloadableSingleton
{
    private readonly EventBus _events;
    private readonly TimberbornFireRuntime _runtime;
    private readonly VisualElementLoader _views;
    private readonly IAssetLoader _assets;
    private readonly ITooltipRegistrar _tips;
    private readonly ILoc _loc;
    private List<BatchControlRowGroup>? _groups;
    private BatchControlRowGroup? _first;
    private Sprite? _icon;

    public BrigadeWorkplacesTab(EventBus events, TimberbornFireRuntime runtime, VisualElementLoader views,
        IAssetLoader assets, ITooltipRegistrar tips, ILoc loc)
    {
        _events = events;
        _runtime = runtime;
        _views = views;
        _assets = assets;
        _tips = tips;
        _loc = loc;
    }

    public void Load() => _events.Register(this);
    public void Unload() => _events.Unregister(this);

    // The public GetEntityRows searches the entire tab for each building.
    // Read the lists once per rebuild instead. If Timberborn changes the
    // layout, the individual workplace panel remains available.
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo? Groups = typeof(BatchControlTab).GetField("_rowGroups", Private);
    private static readonly FieldInfo? Rows = typeof(BatchControlRowGroup).GetField("_rows", Private);

    [OnEvent]
    public void OnTab(BatchControlTabShownEvent shown)
    {
        var tab = shown.BatchControlTab;
        _groups = tab.BindingKey == "WorkplacesTab" && _runtime.IsWildfireEnabled()
            ? Groups?.GetValue(tab) as List<BatchControlRowGroup> : null;
        _first = null;
    }

    [OnEvent]
    public void OnHidden(BatchControlBoxHiddenEvent _)
    {
        _groups = null;
        _first = null;
    }

    public void LateUpdateSingleton()
    {
        // A refresh replaces the groups in place without another tab event.
        if (_groups is not { Count: > 0 } || _first == _groups[0]) return;
        _first = _groups[0];
        foreach (var group in _groups)
            if (Rows?.GetValue(group) is List<BatchControlRow> rows)
                foreach (var row in rows)
                    if (row.Entity && row.Entity.GetComponent<FireBrigadeWorkplace>() is { Supported: true } site)
                        AddOrRefresh(row.Root, site);
    }

    private static Color Tint(bool active) => active ? Color.white : new Color(.65f, .68f, .65f, .58f);

    private const string Name = "WildfireBrigadeDuty";

    private void AddOrRefresh(VisualElement row, FireBrigadeWorkplace site)
    {
        if (row.Q<Toggle>(Name) is { } existing)
        {
            existing.SetValueWithoutNotify(site.Volunteers);
            existing.Q<Image>("BrigadeBell").tintColor = Tint(site.Volunteers);
            return;
        }
        var root = _views.LoadVisualElement("Common/SquareToggle");
        var toggle = root as Toggle ?? root.Q<Toggle>("Toggle");
        if (toggle == null) return;
        toggle.name = Name;
        root.style.width = root.style.height = 30;
        root.style.alignSelf = Align.Center;
        root.style.flexShrink = 0;
        _icon ??= _assets.Load<Sprite>("Sprites/FireResponse/FireBell");
        var image = new Image { name = "BrigadeBell", sprite = _icon, pickingMode = PickingMode.Ignore };
        image.style.position = Position.Absolute;
        image.style.left = image.style.top = image.style.right = image.style.bottom = 2;
        toggle.Add(image);
        toggle.SetValueWithoutNotify(site.Volunteers);
        image.tintColor = Tint(site.Volunteers);
        toggle.RegisterValueChangedCallback(change =>
        {
            if (!site) return;
            site.SetVolunteers(change.newValue);
            image.tintColor = Tint(site.Volunteers);
        });
        _tips.Register(root, () => _loc.T("Wildfire.FireBell.Volunteers"));
        row.Insert(0, root);
    }
}
