using Wildfire.Core;
using static Wildfire.Timberborn.Beavers.TimberbornBeaverFieldExposureTelemetry;

namespace Wildfire.Timberborn.Beavers;

internal readonly record struct ResidentAir(float Smoke, float Steam, float Contamination)
{
    internal static ResidentAir From(WildfireTransportFieldState air) =>
        new(air.Smoke / 7f, air.Steam / 7f, air.SmokeContamination / 7f);

    internal bool Smoky => Smoke >= RespiratorySmokeThreshold;
    internal bool Toxic => Smoke >= ToxicSmokeThreshold || Contamination >= ToxicSmokeThreshold;
    internal bool Steamy => Steam >= RespiratorySmokeThreshold;
    internal bool HasExposure => Smoky || Toxic || Steamy;
}

// Classify each cell before combining peaks. Smoke in one cell and
// contamination in another must not become a tainted plume.
internal struct NeighborhoodExposure
{
    private int _sampled, _respiratoryCells, _burnCells, _contaminatedSmokeCells;
    private int _toxicCells, _steamCells, _taintedAftermathCells;
    private float _fire, _smoke, _smokeContamination, _steam, _ash, _ashContamination;

    internal void Include(in VisualFieldReading sample)
    {
        _sampled++;
        // Count empty cells for coverage. Even a trace below a hazard threshold can raise a peak.
        if (sample.Fire == 0 && sample.Smoke == 0 && sample.Steam == 0 &&
            sample.SmokeContamination == 0 && sample.Ash == 0 && sample.AshContamination == 0) return;

        var air = new ResidentAir(sample.Smoke, sample.Steam, sample.SmokeContamination);
        if (air.Smoky)
        {
            _respiratoryCells++;
            if (sample.SmokeContamination > 0f) _contaminatedSmokeCells++;
        }
        if (sample.Fire >= BurnFireThreshold) _burnCells++;
        if (air.Toxic) _toxicCells++;
        if (air.Steamy) _steamCells++;
        if (sample.Ash >= TaintedAftermathAshThreshold && sample.AshContamination > 0f &&
            sample.Fire < BurnFireThreshold)
            _taintedAftermathCells++;

        _fire = Math.Max(_fire, sample.Fire);
        _smoke = Math.Max(_smoke, sample.Smoke);
        _smokeContamination = Math.Max(_smokeContamination, sample.SmokeContamination);
        _steam = Math.Max(_steam, sample.Steam);
        _ash = Math.Max(_ash, sample.Ash);
        _ashContamination = Math.Max(_ashContamination, sample.AshContamination);
    }

    internal readonly TimberbornBeaverFieldExposureClassification Classify(
        TimberbornBeaverPositionSample beaver, IReadOnlyList<int> cells) =>
        new(beaver.BeaverId, beaver.X, beaver.Y, beaver.Z, cells.Count,
            _respiratoryCells, _burnCells, _contaminatedSmokeCells, _toxicCells, _steamCells,
            _taintedAftermathCells, cells, _sampled,
            _fire, _smoke, _smokeContamination, _steam, _ash, _ashContamination,
            beaver.WorldX, beaver.WorldY, beaver.WorldZ);
}
