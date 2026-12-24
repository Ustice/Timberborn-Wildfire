using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Persistence;

/// <summary>One validated association of complete simulator state and retained native identity bindings.</summary>
public sealed class TimberbornOwnedMaterialSnapshot
{
    private readonly FireSimSnapshot _simulation;
    private readonly TimberbornMaterialBindingSnapshot _bindings;

    public TimberbornOwnedMaterialSnapshot(FireSimSnapshot simulation, TimberbornMaterialBindingSnapshot bindings, TimberbornOwnedConsequenceSnapshot? history = null)
    {
        History = history;
        _simulation = FireSimSnapshotValidation.ValidateAndClone(simulation);
        var registry = new TimberbornNativeMaterialRegistry(_simulation.Grid, Array.Empty<int>());
        registry.RestoreBindings(bindings);
        _bindings = registry.CaptureBindings();
        var available = _bindings.Entities.SelectMany(entity => entity.Slots.Select(slot =>
            new FireSimMaterialIdentity(entity.TargetId, slot.SlotId))).ToHashSet();
        if (_simulation.MaterialAuthority.KnownSlots.Any(identity => !available.Contains(identity)))
            throw new ArgumentException("Every simulator material identity requires an exact retained native Guid/local-slot binding.");
    }

    public TimberbornOwnedConsequenceSnapshot? History { get; }
    public OwnedConsequenceHistoryCapability HistoryCapability => History is null ? OwnedConsequenceHistoryCapability.Unavailable : OwnedConsequenceHistoryCapability.Complete;

    // Inspect the validated save without cloning every simulation plane.
    internal FireGrid Grid => _simulation.Grid;
    internal int FirstBurningCell => PackedCell.FindBurningFuel(_simulation.Cells);

    // The constructor owns a validated copy. Fixed reads can use it directly.
    // Only CaptureSimulation hands mutable state to a caller, as a fresh copy.
    internal void ValidateConsequences(TimberbornConsequencePersistenceSnapshot damage) =>
        History?.ValidateAssociation(_simulation, _bindings, damage);

    internal string Encode() => TimberbornOwnedMaterialCodec.Encode(_simulation, _bindings, History);

    internal void RestoreAsh(TimberbornAshFieldService ash, TimberbornAshFieldSnapshot saved, int dayNumber)
    {
        uint tick = _simulation.Tick;
        ash.RestoreSnapshot(tick, saved, dayNumber);
        ash.SyncSettledTransport(tick, _simulation.TransportFields, dayNumber);
        ash.RestorePendingDecay(tick, dayNumber, _simulation.PendingChanges);
    }

    public FireSimSnapshot CaptureSimulation() => FireSimSnapshotValidation.ValidateAndClone(_simulation);
    public TimberbornMaterialBindingSnapshot Bindings => _bindings;

    public static TimberbornOwnedMaterialSnapshot Capture(IFireSimSnapshotSimulator simulator, TimberbornNativeMaterialRegistry registry) =>
        new(simulator.CaptureSnapshot(), registry.CaptureBindings());

    /// <summary>
    /// Stage a new pair without touching a running simulator or publishing registry bindings.
    /// The factory owns cleanup on construction failure; the caller owns the returned simulator's lifetime.
    /// Runtime publication still requires settled provider projection and exact-origin consequence routing.
    /// </summary>
    public TimberbornOwnedMaterialSession PrepareRestore(IEnumerable<int> solidTerrainCells, Func<FireSimSnapshot, IGpuFireSimulator> createNewSimulator)
    {
        if (createNewSimulator is null) throw new ArgumentNullException(nameof(createNewSimulator));
        var simulation = CaptureSimulation();
        var registry = new TimberbornNativeMaterialRegistry(simulation.Grid, solidTerrainCells);
        registry.RestoreBindings(_bindings);
        var simulator = createNewSimulator(simulation) ?? throw new InvalidOperationException("Snapshot factory returned no simulator.");
        return new TimberbornOwnedMaterialSession(simulator, registry);
    }
}

public sealed record TimberbornOwnedMaterialSession(IGpuFireSimulator Simulator, TimberbornNativeMaterialRegistry Registry);
