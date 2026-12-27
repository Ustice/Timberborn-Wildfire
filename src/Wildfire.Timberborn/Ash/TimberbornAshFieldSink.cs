using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

public interface ITimberbornAshFieldSink
{
    TimberbornAshFieldSummary ApplyConsequences(
        uint tick,
        IReadOnlyList<TimberbornFireCellDeltaDecision> decisions);
}

public sealed class NullTimberbornAshFieldSink : ITimberbornAshFieldSink
{
    public static readonly NullTimberbornAshFieldSink Instance = new();

    private NullTimberbornAshFieldSink()
    {
    }

    public TimberbornAshFieldSummary ApplyConsequences(
        uint tick,
        IReadOnlyList<TimberbornFireCellDeltaDecision> decisions)
    {
        return TimberbornAshFieldSummary.Empty with { Tick = tick };
    }
}

/// <summary>Reports what burned this step. Only simulator transport determines what settles on the ground.</summary>
public sealed class TimberbornAshFieldSink : ITimberbornAshFieldSink
{
    private readonly ITimberbornBurnDamageTargetStateProvider _targetStateProvider;
    private readonly TimberbornResourceFuelCatalog _resourceFuelCatalog;
    private readonly Func<int, bool> _affectedCellContaminationProvider;

    public TimberbornAshFieldSink(
        ITimberbornBurnDamageTargetStateProvider targetStateProvider,
        TimberbornAshFieldService ashFieldService,
        TimberbornResourceFuelCatalog? resourceFuelCatalog = null,
        Func<int, bool>? affectedCellContaminationProvider = null)
        : this(targetStateProvider, resourceFuelCatalog ?? TimberbornResourceFuelCatalog.Default,
            affectedCellContaminationProvider ?? (_ => false))
    {
        // Retain the original public constructor for existing callers.
        _ = ashFieldService ?? throw new ArgumentNullException(nameof(ashFieldService));
    }

    internal TimberbornAshFieldSink(
        ITimberbornBurnDamageTargetStateProvider targetStateProvider,
        TimberbornResourceFuelCatalog resourceFuelCatalog,
        Func<int, bool> affectedCellContaminationProvider)
    {
        _targetStateProvider = targetStateProvider ?? throw new ArgumentNullException(nameof(targetStateProvider));
        _resourceFuelCatalog = resourceFuelCatalog;
        _affectedCellContaminationProvider = affectedCellContaminationProvider;
    }

    public TimberbornAshFieldSummary ApplyConsequences(
        uint tick,
        IReadOnlyList<TimberbornFireCellDeltaDecision> decisions)
    {
        if (decisions is null)
        {
            throw new ArgumentNullException(nameof(decisions));
        }

        // Finish reading the native owners and ground before classifying their goods.
        // Empty steps and changes without a burn have no source list to allocate.
        List<TimberbornAshSourceEvent>? sources = null;
        foreach (var decision in decisions)
        {
            if (decision.OldFuel <= decision.NewFuel) continue;
            if (CreateSourceEvent(tick, decision) is { CellIndex: >= 0, Strength: > 0 } source)
                (sources ??= new()).Add(source);
        }

        return sources is null
            ? TimberbornAshFieldSummary.Empty with { Tick = tick }
            : SummarizeSourceEvents(tick, sources);
    }

    private static TimberbornAshFieldSummary SummarizeSourceEvents(uint tick, List<TimberbornAshSourceEvent> sources)
    {
        int contaminatedSources = 0, contaminatedCells = 0;
        int fertileCells = 0, taintedCells = 0, spentCells = 0;
        foreach (var source in sources)
        {
            if (source.IsSourceContaminated) contaminatedSources++;
            if (source.IsAffectedCellContaminated) contaminatedCells++;
            switch (ClassifyQuality(source))
            {
                case WildfireAshQuality.Fertile: fertileCells++; break;
                case WildfireAshQuality.Tainted: taintedCells++; break;
                case WildfireAshQuality.Spent: spentCells++; break;
            }
        }

        return TimberbornAshFieldSummary.Empty with
        {
            Tick = tick,
            SourceEventCount = sources.Count,
            ContaminatedBurnSourceCellCount = contaminatedSources,
            ContaminatedAffectedCellCount = contaminatedCells,
            FertileAshCellCount = fertileCells,
            SpentAshCellCount = spentCells,
            TaintedAshCellCount = taintedCells,
            GrowthCandidateCellCount = fertileCells,
            GrowthSkippedTaintedCellCount = taintedCells,
        };
    }

    private TimberbornAshSourceEvent? CreateSourceEvent(uint tick, TimberbornFireCellDeltaDecision decision)
    {
        if (!_targetStateProvider.TryGetStateForCell(decision.CellIndex, out TimberbornBurnDamageTargetState state))
        {
            return null;
        }

        int damageApplied = _targetStateProvider.TryGetAppliedEvent(state.TargetKey, out TimberbornBurnDamageAppliedEvent appliedEvent)
            ? appliedEvent.DamageApplied
            : Math.Max(1, decision.OldFuel - decision.NewFuel);
        int strength = state.DamageCapacity > 0
            ? (int)Math.Ceiling((double)damageApplied / state.DamageCapacity * TimberbornAshFieldService.MaxStrength)
            : Math.Max(1, Math.Min(TimberbornAshFieldService.MaxStrength, damageApplied * 10));

        return new TimberbornAshSourceEvent(
            decision.CellIndex,
            tick,
            ToAshSourceKind(state.TargetKind),
            state.MaterialKind,
            strength,
            IsSourceContaminated: IsSourceContaminated(state),
            IsAffectedCellContaminated: _affectedCellContaminationProvider(decision.CellIndex),
            state.AccountedResourceIds);
    }

    private bool IsSourceContaminated(TimberbornBurnDamageTargetState state)
    {
        if (state.AccountedResourceIds.Any(resourceId => _resourceFuelCatalog.Lookup(resourceId).Contaminated))
        {
            return true;
        }

        return state.SpecId.Contains("Badwater", StringComparison.OrdinalIgnoreCase) ||
            state.SpecId.Contains("Contaminated", StringComparison.OrdinalIgnoreCase);
    }

    private static TimberbornAshSourceKind ToAshSourceKind(TimberbornBurnDamageTargetKind targetKind)
    {
        return targetKind switch
        {
            TimberbornBurnDamageTargetKind.Crop => TimberbornAshSourceKind.Crop,
            TimberbornBurnDamageTargetKind.Tree => TimberbornAshSourceKind.Tree,
            TimberbornBurnDamageTargetKind.Resource or TimberbornBurnDamageTargetKind.Brush => TimberbornAshSourceKind.Resource,
            TimberbornBurnDamageTargetKind.Structure => TimberbornAshSourceKind.Structure,
            TimberbornBurnDamageTargetKind.Storage => TimberbornAshSourceKind.Storage,
            TimberbornBurnDamageTargetKind.Infrastructure => TimberbornAshSourceKind.Infrastructure,
            _ => TimberbornAshSourceKind.Unknown,
        };
    }

    private static WildfireAshQuality ClassifyQuality(TimberbornAshSourceEvent sourceEvent)
    {
        if (sourceEvent.IsSourceContaminated || sourceEvent.IsAffectedCellContaminated)
        {
            return WildfireAshQuality.Tainted;
        }

        if (sourceEvent.MaterialKind is TimberbornBurnMaterialKind.Organic or TimberbornBurnMaterialKind.Wood)
        {
            return WildfireAshQuality.Fertile;
        }

        if (sourceEvent.AccountedResourceIds.Any(IsCleanOrganicResource))
        {
            return WildfireAshQuality.Fertile;
        }

        return sourceEvent.MaterialKind is TimberbornBurnMaterialKind.Constructed or
            TimberbornBurnMaterialKind.StoredGood
                ? WildfireAshQuality.Spent
                : WildfireAshQuality.None;
    }

    private static bool IsCleanOrganicResource(string resourceId)
    {
        return resourceId is "Berries" or
            "Blueberry" or
            "Carrot" or
            "Cassava" or
            "CattailRoot" or
            "Chestnut" or
            "CoffeeBean" or
            "Corn" or
            "Dandelion" or
            "Eggplant" or
            "Kohlrabi" or
            "Log" or
            "MangroveFruit" or
            "MapleSyrup" or
            "Paper" or
            "PineResin" or
            "Plank" or
            "Potato" or
            "Soybean" or
            "Spadderdock" or
            "SunflowerSeeds" or
            "Wheat";
    }
}
