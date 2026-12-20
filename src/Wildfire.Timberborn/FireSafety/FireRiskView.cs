using Timberborn.BlockSystem;
using Timberborn.MapStateSystem;
using Timberborn.Rendering;
using Timberborn.SelectionSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Ignition;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Wildfire.Timberborn.FireSafety;

// Only scan while the risk tab is visible. Post footprints and ignition
// sources update independently so a large forest cannot delay the next post.
public sealed class FireRiskView
{
    internal static readonly Color Coverage = new(.07f, .83f, .48f, .39f);
    internal static readonly Color Check = new(1f, .60f, .07f, .48f);
    internal static readonly Color Water = new(.04f, .66f, 1f, .91f);
    internal static readonly Color Spark = new(1f, .14f, .03f, .87f);

    private readonly FireResponseCoverage _posts;
    private readonly StackableBlockService _surfaces;
    private readonly MapSize _map;
    private readonly TimberbornNaturalIgnition _ignition;
    private readonly Layer _coverage, _check;
    private HashSet<Vector3Int> _water = new(), _nextWater = new();
    internal IReadOnlyCollection<Vector3Int> Pickups => _water;
    private readonly Highlighter _highlight = new();
    private readonly HashSet<NaturalIgnitionSource> _lit = new();
    private readonly HashSet<NaturalIgnitionSource> _seen = new();
    private IEnumerator<bool>? _ranges;
    private IEnumerator<NaturalIgnitionSource>? _sources;
    private float _surveyAt, _scanAt;
    private int? _top;

    public FireRiskView(AreaTileDrawerFactory factory, FireResponseCoverage posts, StackableBlockService surfaces,
        MapSize map, TimberbornNaturalIgnition ignition)
    {
        _posts = posts;
        _surfaces = surfaces;
        _map = map;
        _ignition = ignition;
        _coverage = new(factory, Coverage);
        _check = new(factory, Check);
    }

    internal int ReadyPosts => _coverage.Posts.Count;
    internal int CheckPosts => _check.Posts.Count;

    internal BlockObject? NextPost(bool ready, SelectableObject? current) =>
        (ready ? _coverage : _check).NextPost(current is not null && current ? current.GetComponent<BlockObject>() : null);

    internal bool HasBells => _posts.Bells.Count > 0;

    internal void Advance(int top)
    {
        if (_top != top)
        {
            Hide();
            _top = top;
        }
        if (Time.unscaledTime >= _surveyAt)
        {
            _ranges ??= Survey(top).GetEnumerator();
            if (!_ranges.MoveNext())
            {
                _ranges.Dispose();
                _ranges = null;
                _surveyAt = Time.unscaledTime + 1f;
            }
        }
        if (Time.unscaledTime >= _scanAt) Scan(top);
    }

    private IEnumerable<bool> Survey(int top)
    {
        _coverage.Begin();
        _check.Begin();
        _nextWater.Clear();
        // Post membership can change between frames. Do one post per frame.
        foreach (var bell in _posts.Bells.ToArray())
        {
            if (!bell || !bell.Finished || bell.Access.Accesses.Count == 0) continue;
            var center = bell.Access.Accesses[0];
            bool supply = false;
            foreach (var bank in bell.Mobilization.WaterAccess(bell, center))
            {
                supply = true;
                var cell = new Vector3Int(Mathf.FloorToInt(bank.x), Mathf.FloorToInt(bank.z), Mathf.RoundToInt(bank.y));
                if (cell.z <= top) _nextWater.Add(cell);
            }
            Add(bell.GetComponent<BlockObject>(), center, FireBellStation.ResponseRange, supply && FireResponseCoverage.OnWatch(bell));
            yield return true;
        }
        foreach (var station in _posts.Wardens.ToArray())
        {
            if (!station || !station.Finished || station.Access.Accesses.Count == 0) continue;
            Add(station.GetComponent<BlockObject>(), station.Access.Accesses[0],
                WardenTargetSelector.ResponseRange, FireResponseCoverage.OnWatch(station));
            yield return true;
        }
        _check.Next.ExceptWith(_coverage.Next);
        _coverage.Next.ExceptWith(_nextWater);
        _check.Next.ExceptWith(_nextWater);
        if (!_water.SetEquals(_nextWater)) (_water, _nextWater) = (_nextWater, _water);
        _coverage.Show();
        _check.Show();

        void Add(BlockObject post, Vector3 center, int radius, bool ready)
        {
            var layer = ready ? _coverage : _check;
            layer.NextPosts.Add(post);
            foreach (var cell in FireResponseCoverage.Surfaces(_surfaces, _map.TotalSize, center, radius))
                if (cell.z <= top) layer.Next.Add(cell);
        }
    }

    private void Scan(int top)
    {
        _sources ??= _ignition.Review(NaturalIgnitionKind.FireUsingBuilding, Guid.Empty)
            .Concat(_ignition.Review(NaturalIgnitionKind.DeadVegetation, Guid.Empty)).GetEnumerator();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 128; i++)
        {
            if (!_sources.MoveNext())
            {
                _sources.Dispose();
                _sources = null;
                foreach (var old in _lit)
                    if (old && !_seen.Contains(old)) _highlight.UnhighlightSecondary(old);
                _lit.IntersectWith(_seen);
                _seen.Clear();
                _scanAt = Time.unscaledTime + 1f;
                break;
            }
            var source = _sources.Current;
            if (source && source.Active && source.Block.Coordinates.z <= top &&
                _ignition.IsVisibleRisk(source) && source.GetComponent<HighlightableObject>())
            {
                _seen.Add(source);
                if (_lit.Add(source)) _highlight.HighlightSecondary(source, Spark);
            }
            if (Stopwatch.GetTimestamp() - start >= Stopwatch.Frequency / 1000) break;
        }
    }

    internal void Hide()
    {
        if (!_top.HasValue) return;
        _top = null;
        _ranges?.Dispose();
        _ranges = null;
        _sources?.Dispose();
        _sources = null;
        _surveyAt = _scanAt = 0;
        _highlight.UnhighlightAllSecondary();
        _lit.Clear();
        _seen.Clear();
        _coverage.Hide();
        _water.Clear();
        _check.Hide();
    }

    internal sealed class Layer
    {
        private readonly AreaTileDrawerFactory _factory;
        private readonly Color _color;

        internal Layer(AreaTileDrawerFactory factory, Color color) => (_factory, _color) = (factory, color);
        private AreaTileDrawer? _tiles;
        private HashSet<Vector3Int> _shown = new();
        internal HashSet<Vector3Int> Next { get; private set; } = new();

        internal List<BlockObject> Posts { get; private set; } = new();
        internal List<BlockObject> NextPosts { get; private set; } = new();

        // Coverage can hide every amber tile under green. Keep navigation
        // independent of drawn tiles and skip posts removed since the survey.
        internal BlockObject? NextPost(BlockObject? current)
        {
            int start = current is null ? 0 : Posts.IndexOf(current) + 1;
            for (int i = 0; i < Posts.Count; i++)
            {
                var post = Posts[(start + i) % Posts.Count];
                if (post && post.AddedToService && post.IsFinished) return post;
            }
            return null;
        }

        internal void Begin()
        {
            Next.Clear();
            NextPosts.Clear();
        }

        internal void Show()
        {
            (Posts, NextPosts) = (NextPosts, Posts);
            if (_shown.SetEquals(Next)) return;
            if (Next.Count == 0) { HideTiles(); return; }
            _tiles ??= _factory.Create(_color, new GameObject("Wildfire.Risk"));
            _tiles.UpdateArea(Next);
            _tiles.ShowAllTiles();
            (_shown, Next) = (Next, _shown);
        }

        internal void Hide()
        {
            Posts.Clear();
            NextPosts.Clear();
            HideTiles();
        }

        private void HideTiles()
        {
            _tiles?.HideAllTiles();
            _shown.Clear();
        }
    }
}
