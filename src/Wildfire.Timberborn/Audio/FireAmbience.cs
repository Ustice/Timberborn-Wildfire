using Wildfire.Core;

namespace Wildfire.Timberborn.Audio;

// The sound field uses fire grid coordinates. Keep the nearest audible flame
// as the spatial source and give distant cells less influence on its timbre.
internal sealed class FireAmbience
{
    internal const float Range = 32;
    private readonly Dictionary<int, byte> _levels = new();

    internal int ActiveCells => _levels.Count;

    internal void Reset(ReadOnlySpan<ushort> cells)
    {
        _levels.Clear();
        for (int i = 0; i < cells.Length; i++)
            if (PackedCell.HasBurningFuel(cells[i])) _levels.Add(i, (byte)PackedCell.BurningLevel(cells[i]));
    }

    internal void Observe(IReadOnlyList<CellDelta> deltas)
    {
        for (int i = 0; i < deltas.Count; i++)
        {
            var change = deltas[i];
            if (PackedCell.HasBurningFuel(change.NewCell))
                _levels[change.CellIndex] = (byte)PackedCell.BurningLevel(change.NewCell);
            else if (PackedCell.HasBurningFuel(change.OldCell))
                _levels.Remove(change.CellIndex);
        }
    }

    internal FireScene Listen(FireGrid grid, float x, float y, float z)
    {
        if (_levels.Count == 0) return new(-1, 0);
        const float limit = Range * Range;
        float nearest = limit, strength = 0;
        int cell = -1;
        foreach (var entry in _levels)
        {
            var (cx, cy, cz) = grid.FromIndex(entry.Key);
            float dx = cx + .5f - x, dy = cy + .5f - y, dz = cz + .5f - z;
            float distance = dx * dx + dy * dy + dz * dz;
            if (distance >= limit) continue;
            if (distance < nearest || (distance == nearest && entry.Key < cell))
            {
                nearest = distance;
                cell = entry.Key;
            }
            float weight = 1 - distance / limit;
            strength += weight * weight * (.25f + .75f * entry.Value / 7);
        }
        return new(cell, strength);
    }
}

internal readonly record struct FireScene(int Nearest, float Strength)
{
    internal FireMix Mix(float wind)
    {
        if (Strength <= 0) return default;
        // One fully burning cell is still a crackle. As more fuel catches,
        // let the lower frequencies take over without losing the finer crackle.
        float activity = MathF.Sqrt(Math.Min(1, Strength / 5));
        float blaze = 1 - MathF.Exp(-Math.Max(0, Strength - 1) / 7);
        return new(.14f + .26f * activity - .07f * blaze, .76f * blaze,
            .42f * activity * Math.Clamp(wind, 0, 1));
    }
}

internal readonly record struct FireMix(float Crackle, float Roar, float Gust)
{
    // Bounded attack and release, with an exact silent endpoint so the
    // sources can stop. A paused world supplies no elapsed audio time.
    internal FireMix Toward(FireMix target, float elapsed)
    {
        float seconds = Math.Clamp(elapsed, 0, .1f);
        return new(Fade(Crackle, target.Crackle, seconds * .62f),
            Fade(Roar, target.Roar, seconds * .83f),
            Fade(Gust, target.Gust, seconds * .38f));
    }

    private static float Fade(float current, float target, float step) =>
        current < target ? Math.Min(current + step, target) : Math.Max(current - step, target);
}
