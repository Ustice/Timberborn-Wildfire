using static Wildfire.Timberborn.Beavers.TimberbornBeaverFieldExposureTelemetry;

namespace Wildfire.Timberborn.Beavers;

// One resident, one step. Classify each cell before combining peaks so that
// smoke in one cell and contamination in another cannot become a tainted plume.
internal struct NeighborhoodExposure
{
    private int _sampled, _respiratoryCells, _burnCells, _contaminatedSmokeCells;
    private int _toxicCells, _steamCells, _taintedAftermathCells;
    private float _fire, _smoke, _smokeContamination, _steam, _ash, _ashContamination;

    internal void Include(in VisualFieldReading sample)
    {
        _sampled++;
        if (sample.Smoke >= RespiratorySmokeThreshold)
        {
            _respiratoryCells++;
            if (sample.SmokeContamination > 0f) _contaminatedSmokeCells++;
        }
        if (sample.Fire >= BurnFireThreshold) _burnCells++;
        if (sample.Smoke >= ToxicSmokeThreshold || sample.SmokeContamination >= ToxicSmokeThreshold)
            _toxicCells++;
        if (sample.Steam >= RespiratorySmokeThreshold) _steamCells++;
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
