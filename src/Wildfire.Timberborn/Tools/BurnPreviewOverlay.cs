using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.SelectionSystem;
using Timberborn.ToolSystemUI;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tools;

internal interface IBurnPreviewSource
{
    long? FieldRevision { get; }
    BurnPreview? Preview(IEnumerable<Guid> owners);
    BlockObject? LiveBlock(Guid owner);
    BlockObject? LinkedBlock(int cell);
}

/// <summary>The picker still owns the rectangle. Only eligible targets get its orange highlight.</summary>
internal sealed class BurnPreviewOverlay
{
    // A wide drag should stay responsive. The actual review has no selection limit.
    internal const int SelectionLimit = 256;
    private readonly IBurnPreviewSource _burns;
    private readonly BurnHighlights _highlights = new();
    private HashSet<Guid> _selection = new();
    private HashSet<Guid> _previous = new();
    private long _revision;
    private PreviewState _state;
    private enum PreviewState { Empty, Waiting, Ready, Large }

    internal BurnPreviewOverlay(IBurnPreviewSource burns) => _burns = burns;

    internal IEnumerable<BlockObject> Update(IEnumerable<BlockObject> blocks)
    {
        _selection.Clear();
        foreach (var block in blocks)
        {
            if (!block || !block.Positioned || !block.TryGetComponent(out EntityComponent entity)) continue;
            _selection.Add(entity.EntityId);
            if (_selection.Count > SelectionLimit) return Clear(PreviewState.Large);
        }
        if (_selection.Count == 0) return Clear(PreviewState.Empty);
        if (_burns.FieldRevision is not { } revision) return Clear(PreviewState.Waiting);
        if (_state == PreviewState.Ready && _revision == revision && _selection.SetEquals(_previous))
            return _highlights.Sparks;

        if (_burns.Preview(_selection) is not { } preview) return Clear(PreviewState.Waiting);
        _highlights.Show(preview, _burns);
        (_previous, _selection) = (_selection, _previous);
        _revision = revision;
        _state = PreviewState.Ready;
        return _highlights.Sparks;
    }

    internal void Clear() => Clear(PreviewState.Empty);

    private IEnumerable<BlockObject> Clear(PreviewState state)
    {
        if (_state == PreviewState.Ready) _highlights.Clear();
        _state = state;
        return _highlights.Sparks;
    }

    internal void AddLegend(ToolDescription.Builder description, ILoc loc)
    {
        var label = FirePanel.Text();
        var last = (PreviewState.Empty, 0, 0, false);
        label.style.display = DisplayStyle.None;
        description.AddUpdatableSection(label, () =>
        {
            var current = (_state, _highlights.Sparks.Count, _highlights.LinkedCount, _highlights.Limited);
            if (current == last) return;
            last = current;
            label.style.display = _state == PreviewState.Empty
                ? DisplayStyle.None : DisplayStyle.Flex;
            label.text = _state switch
            {
                PreviewState.Large => loc.T("Wildfire.Burn.Large"),
                PreviewState.Waiting => loc.T("Wildfire.Burn.Unavailable"),
                PreviewState.Ready when _highlights.Sparks.Count == 0 => loc.T("Wildfire.Burn.NoSites"),
                PreviewState.Ready => loc.T("Wildfire.Burn.Preview", _highlights.Sparks.Count, _highlights.LinkedCount)
                    + (_highlights.Limited ? "\n" + loc.T("Wildfire.Burn.Partial") : string.Empty),
                _ => string.Empty
            };
        });
    }
}

// Keep a separate native secondary channel. Removing the preview must not
// clear highlights belonging to another tool, or mask the orange selection.
internal sealed class BurnHighlights
{
    private static readonly Color Violet = new(.68f, .36f, 1f, .85f);
    private readonly Highlighter _highlight = new();
    private HashSet<BlockObject> _linked = new();
    private HashSet<BlockObject> _next = new();

    internal HashSet<BlockObject> Sparks { get; } = new();
    internal int LinkedCount => _linked.Count;
    internal bool Limited { get; private set; }

    internal void Show(BurnPreview preview, IBurnPreviewSource source)
    {
        Sparks.Clear();
        foreach (var spark in preview.Sites)
            if (source.LiveBlock(spark.Owner) is { } block) Sparks.Add(block);
        _next.Clear();
        Limited = preview.ConnectedTiles >= PlannedBurn.ConnectedTileLimit;
        foreach (int cell in preview.LinkedCells)
        {
            var block = source.LinkedBlock(cell);
            if (block is null || !block || !block.TryGetComponent<HighlightableObject>(out _))
            {
                Limited = true;
                continue;
            }
            if (Sparks.Contains(block) || _next.Contains(block)) continue;
            if (_next.Count >= PlannedBurn.ConnectedTileLimit) { Limited = true; break; }
            _next.Add(block);
        }
        foreach (var block in _linked)
            if (!_next.Contains(block)) _highlight.UnhighlightSecondary(block);
        foreach (var block in _next)
            if (!_linked.Contains(block)) _highlight.HighlightSecondary(block, Violet);
        (_linked, _next) = (_next, _linked);
    }

    internal void Clear()
    {
        Sparks.Clear();
        _highlight.UnhighlightAllSecondary();
        _linked.Clear();
        _next.Clear();
        Limited = false;
    }
}
