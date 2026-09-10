namespace Wildfire.Core;

public enum NaturalIgnitionKind { FireUsingBuilding, DeadVegetation }

/// <summary>Host observations, not permission to overwrite simulator material or water.</summary>
public readonly record struct NaturalIgnitionCandidate(int CellIndex, NaturalIgnitionKind Kind,
    ushort Cell, float SoilMoisture, bool Active);

public readonly record struct NaturalIgnitionParameters(uint IntervalTicks, uint ChanceOutOf64)
{
    // A single settlement-wide opportunity; candidate count never multiplies the hazard.
    public static readonly NaturalIgnitionParameters Default = new(480, 1);
    public static readonly NaturalIgnitionParameters Test = new(8, 64);
    public bool IsDue(uint tick) => IntervalTicks > 0 && tick > 0 && tick % IntervalTicks == 0;
}

public readonly record struct NaturalIgnitionDecision(int? CellIndex, NaturalIgnitionKind Kind,
    int Buildings, int Vegetation, int Inactive, int Wet, int SpentOrHot, uint Roll, uint Chance);

/// <summary>Deterministic, bounded spontaneous heat input. The GPU still decides combustion and spread.</summary>
public static class NaturalIgnition
{
    public static NaturalIgnitionDecision Evaluate(ReadOnlySpan<NaturalIgnitionCandidate> candidates,
        uint tick, uint seed, bool drought, NaturalIgnitionParameters parameters)
    {
        if (parameters.IntervalTicks == 0 || parameters.ChanceOutOf64 > 64)
            throw new ArgumentOutOfRangeException(nameof(parameters));
        int buildings = 0, vegetation = 0, inactive = 0, wet = 0, spentOrHot = 0;
        int? selected = null;
        var kind = default(NaturalIgnitionKind);
        uint rank = uint.MaxValue;
        uint season = drought ? 0xD704A19Bu : 0x3C6EF372u;
        uint roll = Hash(tick, seed, season) & 63u;
        uint chance = Math.Min(64u, parameters.ChanceOutOf64 * (drought ? 4u : 1u));
        foreach (var candidate in candidates)
        {
            if (!candidate.Active) { inactive++; continue; }
            if (!float.IsFinite(candidate.SoilMoisture) || candidate.SoilMoisture != 0 || PackedCell.Water(candidate.Cell) > 0)
            { wet++; continue; }
            if (candidate.CellIndex < 0 || PackedCell.Fuel(candidate.Cell) == 0 || PackedCell.Terrain(candidate.Cell) == 0 ||
                PackedCell.Heat(candidate.Cell) > 0 || PackedCell.BurningLevel(candidate.Cell) > 0)
            { spentOrHot++; continue; }
            if (candidate.Kind == NaturalIgnitionKind.FireUsingBuilding) buildings++;
            else if (candidate.Kind == NaturalIgnitionKind.DeadVegetation) vegetation++;
            else { inactive++; continue; }
            uint candidateRank = Hash((uint)candidate.CellIndex, tick ^ seed, season);
            if (selected is null || candidateRank < rank || candidateRank == rank && candidate.CellIndex < selected)
            { selected = candidate.CellIndex; kind = candidate.Kind; rank = candidateRank; }
        }
        if (!parameters.IsDue(tick) || roll >= chance) selected = null;
        return new(selected, kind, buildings, vegetation, inactive, wet, spentOrHot, roll, chance);
    }

    private static uint Hash(uint cell, uint tick, uint seed)
    {
        unchecked
        {
            uint value = cell * 0x9E3779B9u ^ tick * 0x85EBCA6Bu ^ seed;
            value ^= value >> 16; value *= 0x7FEB352Du;
            value ^= value >> 15; value *= 0x846CA68Bu;
            return value ^ (value >> 16);
        }
    }
}
