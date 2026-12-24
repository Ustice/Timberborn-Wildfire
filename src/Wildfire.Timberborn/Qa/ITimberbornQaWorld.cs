using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

internal interface ITimberbornQaWorld : ITimberbornFireChangeQueue
{
    FireGrid RequireInitializedGrid();
    // Sparse, in strictly increasing CellIndex order. Empty on owned worlds.
    IReadOnlyList<TimberbornImportedFieldTarget> ImportedTargets { get; }
    uint? LastTick { get; }
    TimberbornSustainedIgnitionScheduler SustainedIgnition { get; }
}

public interface ITimberbornQaSelectedTreeTargetProvider
{
    TimberbornImportedFieldTarget FindSelectedTreeTarget(
        FireGrid grid,
        IReadOnlyList<TimberbornImportedFieldTarget> importedTargets);
}

public readonly record struct TimberbornQaBurnDamageProbeTarget(
    TimberbornBurnDamageTargetState State,
    TimberbornImportedFieldTarget FieldTarget,
    byte ProbeFuel,
    byte SpendFuel,
    byte ProbeFlammability);

public readonly record struct TimberbornQaDirectConsequenceTarget(
    string Kind,
    string StableId,
    int CellIndex,
    int X,
    int Y,
    int Z,
    ushort InitialCell,
    int ScannedCellCount);
