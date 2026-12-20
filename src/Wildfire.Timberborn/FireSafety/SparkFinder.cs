using System.Diagnostics;
using Timberborn.CameraSystem;
using Timberborn.Localization;
using Timberborn.SelectionSystem;
using Timberborn.TooltipSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Ignition;

namespace Wildfire.Timberborn.FireSafety;

// A player request visits each registered source at most once. The native
// selection sets the next starting point. No roll or pending order.
internal sealed class SparkFinder
{
    private readonly TimberbornNaturalIgnition _ignition;
    private readonly EntitySelectionService _selection;
    private readonly CameraService _camera;
    private readonly ILoc _loc;

    private Label _status = null!;
    private VisualElement _row = null!;
    private IEnumerator<NaturalIgnitionSource>? _search;
    private SelectableObject? _previous;
    private int _level;
    private NaturalIgnitionKind _kind;
    private float _clearAt;

    internal SparkFinder(TimberbornNaturalIgnition ignition, EntitySelectionService selection,
        CameraService camera, ILoc loc)
    {
        _ignition = ignition;
        _selection = selection;
        _camera = camera;
        _loc = loc;
    }

    internal VisualElement CreateRow(ITooltipRegistrar tips)
    {
        _row = new VisualElement { pickingMode = PickingMode.Ignore };
        var buttons = new VisualElement { pickingMode = PickingMode.Ignore };
        buttons.style.flexDirection = FlexDirection.Row;
        buttons.style.alignItems = Align.Center;
        var title = FirePanel.Text();
        title.pickingMode = PickingMode.Ignore;
        title.text = _loc.T("Wildfire.Find.Risk");
        title.style.flexGrow = 1;
        buttons.Add(title);
        _row.Add(buttons);
        _status = FirePanel.Text();
        _status.name = "WildfireFindStatus";
        _status.pickingMode = PickingMode.Ignore;
        _status.style.alignSelf = Align.Center;
        _status.style.marginTop = 4;
        _row.Add(_status);
        Add("Plants", NaturalIgnitionKind.DeadVegetation);
        Add("Workshops", NaturalIgnitionKind.FireUsingBuilding);

        return _row;

        void Add(string key, NaturalIgnitionKind kind)
        {
            var button = FirePanel.LegendButton(_loc.T("Wildfire.Find." + key), () => Start(kind));
            button.name = "WildfireFind" + key;
            button.style.height = 24;
            button.style.marginBottom = 0;
            button.style.marginLeft = 3;
            button.style.flexGrow = 1;
            tips.Register(button, () => _loc.T("Wildfire.Find." + key + "Help"));
            buttons.Add(button);
        }
    }

    internal void Reset(bool available, int level)
    {
        Cancel();
        _level = level;
        _row.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void Start(NaturalIgnitionKind kind)
    {
        Cancel();
        ShowStatus("Searching");
        _kind = kind;
        _previous = _selection.SelectedObject;
        var selected = _previous?.GetComponent<NaturalIgnitionSource>();
        Guid after = selected is not null && selected && selected.Kind == kind ? selected.Id : Guid.Empty;
        _search = _ignition.Review(kind, after).GetEnumerator();
    }

    internal void Advance(int level)
    {
        if (level != _level) { Reset(true, level); return; }
        if (_clearAt > 0 && Time.unscaledTime >= _clearAt) Cancel();
        if (_search is null) return;
        if (_previous != _selection.SelectedObject) { Cancel(); return; }

        // Spread a scan over frames even while paused. Limit both time and
        // owner count, since the cost of inspecting a workshop varies.
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 128; i++)
        {
            if (!_search.MoveNext())
            {
                Cancel();
                ShowStatus(_kind == NaturalIgnitionKind.FireUsingBuilding ? "NoWorkshop" : "NoPlant");
                _clearAt = Time.unscaledTime + 3f;
                return;
            }
            var source = _search.Current;
            if (source && source.Active && source.Block.Coordinates.z <= level && _ignition.IsVisibleRisk(source))
            {
                Cancel();
                var position = source.Block.Coordinates;
                _selection.Select(source.Block);
                _camera.MoveTargetTo(new Vector3(position.x + .5f, position.z, position.y + .5f));
                return;
            }
            if (Stopwatch.GetTimestamp() - start >= Stopwatch.Frequency / 1000) break;
        }
    }

    internal void Cancel()
    {
        _search?.Dispose();
        _search = null;
        _previous = null;
        _clearAt = 0;
        if (_status is not null) ShowStatus(null);
    }

    private void ShowStatus(string? message)
    {
        _status.style.display = message is null ? DisplayStyle.None : DisplayStyle.Flex;
        _status.text = message is null ? string.Empty : _loc.T("Wildfire.Find." + message);
    }
}
