using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Visuals;

// Presentation of a committed smoke step. A spark is still subject to the next site check.
internal readonly record struct KindlingCue(int Cell, int Remaining, bool Tainted = false)
{
    internal bool Glowing => Remaining == 0;
    internal float Density => Remaining switch { >= 3 => .33f, 2 => .60f, 1 => .85f, _ => 1f };

    internal Vector3 Center(FireGrid grid)
    {
        var (x, y, z) = grid.FromIndex(Cell);
        return new Vector3(x + .5f, z + .25f, y + .5f);
    }

    internal static Vector3? NearestGlow(ReadOnlySpan<KindlingCue> cues, FireGrid grid, Vector3 listener)
    {
        Vector3? picked = null;
        float best = Audio.FireAmbience.Range * Audio.FireAmbience.Range;
        foreach (var cue in cues)
        {
            if (!cue.Glowing) continue;
            var center = cue.Center(grid);
            float distance = (listener - center).sqrMagnitude;
            if (distance >= best) continue;
            picked = center;
            best = distance;
        }
        return picked;
    }
}

// Track only the brief overlap with the rising flame. Discarded orders
// disappear immediately. The simulation and audio never see the fading copy.
internal sealed class KindlingPresentation
{
    internal KindlingCue[] Active { get; private set; } = Array.Empty<KindlingCue>();
    private readonly List<(KindlingCue Cue, float Age)> _trails = new();
    internal bool Visible => Active.Length != 0 || _trails.Count != 0;
    internal IReadOnlyList<(KindlingCue Cue, float Age)> Trails => _trails;

    internal void Commit(KindlingCue[] next, int[] sparks, IReadOnlyList<CellDelta> changes)
    {
        if (Active.Length != 0 && sparks.Length != 0)
        {
            // The previous cues and submitted sparks are both sorted by cell.
            foreach (var delta in changes)
            {
                if (PackedCell.BurningLevel(delta.OldCell) != 0 || PackedCell.BurningLevel(delta.NewCell) == 0 ||
                    Array.BinarySearch(sparks, delta.CellIndex) < 0) continue;
                int i = Array.BinarySearch(Active, new KindlingCue(delta.CellIndex, 0), ByCell);
                if (i >= 0 && Active[i].Glowing) _trails.Add((Active[i], 0));
            }
        }
        Active = next;
    }

    private static readonly IComparer<KindlingCue> ByCell =
        Comparer<KindlingCue>.Create((left, right) => left.Cell.CompareTo(right.Cell));

    internal void Advance(float seconds)
    {
        for (int i = _trails.Count - 1; i >= 0; i--)
        {
            var (cue, age) = _trails[i];
            age += seconds;
            if (age >= 1.5f) _trails.RemoveAt(i);
            else _trails[i] = (cue, age);
        }
    }

    internal void Clear()
    {
        Active = Array.Empty<KindlingCue>();
        _trails.Clear();
    }
}
