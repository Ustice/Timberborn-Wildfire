using Timberborn.Common;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

public sealed class TimberbornAshFieldService
{
    public const int MaxStrength = 3;
    public const int FertileAshDecayDays = 15;
    public const int TaintedAshDecayDays = 30;
    public const string FertileAshGoodId = "FertileAsh";

    private readonly Dictionary<int, TimberbornAshFieldEntry> _entries = new();
    private readonly List<FireSimAshWashoutInput> _washout = new();
    private readonly List<TimberbornTaintedAshSoilPoisoningCandidate> _soil = new();
    // Publish a new, sorted list only when a dose settles or leaves the soil.
    // The presenter can reuse its mesh across changes to loose ash and smoke.
    private readonly List<int> _worked = new();
    internal int[] WorkedSoil { get; private set; } = Array.Empty<int>();

    private readonly List<TimberbornAshFieldEntry> _next = new();
    private FireSimStepCoordinator.StationarySequence? _indexedSequence;
    private readonly Dictionary<int, int> _pendingDecayDays = new();
    private uint _decayQueuedAt;
    private long _earliestDecayDay = long.MaxValue;
    private readonly ITimberbornFireLogSink _logSink;
    private int _persistenceSaveCount;
    private int _persistenceLoadCount;

    public TimberbornAshFieldService(
        ITimberbornFireLogSink? logSink = null)
    {
        WashoutCandidates = _washout.AsReadOnly();
        SoilCandidates = _soil.AsReadOnly();
        _logSink = logSink ?? NullTimberbornFireLogSink.Instance;
        LastSummary = TimberbornAshFieldSummary.Empty;
    }

    public IReadOnlyDictionary<int, TimberbornAshFieldEntry> Entries => _entries;

    internal AshGatheringArea.Search Search(AshGatheringArea area, ReadOnlyHashSet<Vector3Int> tiles,
        AshCandidates candidates) => new(area, tiles, _entries, candidates);

    // This view follows the same lifetime as Entries. Only ash is indexed.
    // The native water level can change independently on every check.
    internal IReadOnlyList<FireSimAshWashoutInput> WashoutCandidates { get; }

    // A deposit is stable between fire steps. Its terrain column and barriers are not.
    internal IReadOnlyList<TimberbornTaintedAshSoilPoisoningCandidate> SoilCandidates { get; }

    public TimberbornAshFieldSummary LastSummary { get; private set; }

    // Accepted receipts arrive during the step. Bind only ash that actually settles.
    private readonly HashSet<int> _applications = new();
    // A move is queued immediately before dispatch, with no intervening save.
    // Adopt its age only if the destination survived the transport step.
    private readonly Dictionary<int, TimberbornAshFieldEntry> _relocated = new();
    internal void RecordMove(int from, int to) => _relocated[to] = _entries[from];

    internal void RecordApplication(int cell) => _applications.Add(cell);

    internal bool CanAcceptFertileAsh(int cellIndex, byte limit) =>
        !_applications.Contains(cellIndex) && (!_entries.TryGetValue(cellIndex, out var entry) ||
        (entry.Quality == WildfireAshQuality.Fertile && !entry.IsActiveSource && entry.Strength < limit));

    public bool TryGetEntry(int cellIndex, out TimberbornAshFieldEntry entry)
    {
        return _entries.TryGetValue(cellIndex, out entry);
    }

    internal bool HasLooseAsh(FireGrid grid, Vector3Int tile) =>
        AshGatheringArea.IndexOf(grid, tile) is { } index && _entries.TryGetValue(index, out var entry) &&
        !entry.IsActiveSource && entry.LooseStrength > 0;

    public TimberbornAshGrowthBonusRequest[] CaptureGrowthRequests() => _entries.Values
        .Where(static entry => entry.GrantsGrowth)
        .Select(static entry => new TimberbornAshGrowthBonusRequest(
            entry.CellIndex, entry.GrowthMultiplier(), entry.Quality, entry.Strength))
        .ToArray();

    public void Clear()
    {
        _indexedSequence = null;
        WorkedSoil = Array.Empty<int>();
        _applications.Clear();
        ResetDepositIndex();
        _entries.Clear();
        _pendingDecayDays.Clear();
        _relocated.Clear();
        LastSummary = TimberbornAshFieldSummary.Empty;
    }

    public TimberbornAshFieldSummary Advance(uint tick, int dayNumber = 0)
    {
        return ApplyDayDecay(tick, dayNumber);
    }

    // Removing a dose uses the same committed transport edit as decay, but
    // does not restart the clock on loose fallout. A due edit already removes
    // the bound unit first. Leave the published soil unchanged until commit.
    internal void QueueClearedPlots(ITimberbornFireChangeQueue system, uint tick, Func<int, bool> inUse)
    {
        const string source = "cleared_plot";
        int count = 0;
        foreach (int cell in WorkedSoil)
        {
            if (_pendingDecayDays.ContainsKey(cell) || inUse(cell)) continue;
            system.RegisterChange(new FireSimChange(cell, RemoveAsh: 1), source, shouldLog: false);
            _pendingDecayDays[cell] = _entries[cell].UpdatedDayNumber;
            _decayQueuedAt = tick;
            count++;
        }
        if (count > 0) system.LogRegisteredChanges(source, count);
    }

    // Day decay and cleared plots are the only standalone RemoveAsh edits.
    // Collection and washout use receipts, and a move sets the remaining amount.
    internal void RestorePendingDecay(uint tick, int dayNumber, ReadOnlySpan<FireSimChange> pending)
    {
        foreach (var change in pending)
        {
            if (change.RemoveAsh is not > 0 || !_entries.TryGetValue(change.CellIndex, out var entry)) continue;
            if (DecayEntryByDay(entry, dayNumber) is { } due && change == DecayChange(due))
                _pendingDecayDays[entry.CellIndex] = NextDecayDay(entry, dayNumber, due.StrengthRemoved);
            else if (entry.BoundStrength > 0 && change == new FireSimChange(entry.CellIndex, RemoveAsh: 1))
                _pendingDecayDays[entry.CellIndex] = entry.UpdatedDayNumber;
            else continue;
            _decayQueuedAt = tick;
        }
    }

    internal static FireSimChange DecayChange(TimberbornAshFieldCollectionRemoval removal) =>
        new(removal.CellIndex, RemoveAsh: StrengthToAshUnits(removal.StrengthRemoved));

    public TimberbornAshFieldSummary ApplyDayDecay(
        uint tick,
        int dayNumber,
        Action<TimberbornAshFieldCollectionRemoval>? onDecayedCell = null)
    {
        var due = PrepareDayDecay(tick, dayNumber);
        if (onDecayedCell is not null)
            foreach (var removal in due) onDecayedCell(removal);
        return LastSummary;
    }

    internal IReadOnlyList<TimberbornAshFieldCollectionRemoval> PrepareDayDecay(uint tick, int dayNumber)
    {
        if (_pendingDecayDays.Count > 0 && _decayQueuedAt == tick)
            return Array.Empty<TimberbornAshFieldCollectionRemoval>();

        // The deposit index already knows when the first pile is due.
        // A normal step has just published its summary for this tick.
        if (dayNumber < _earliestDecayDay)
        {
            if (LastSummary.Tick != tick) UpdateSummary(tick, 0, 0, 0);
            return Array.Empty<TimberbornAshFieldCollectionRemoval>();
        }

        var due = new List<TimberbornAshFieldCollectionRemoval>();
        _decayQueuedAt = tick;
        foreach (var entry in _entries.Values)
        {
            if (DecayEntryByDay(entry, dayNumber) is not { } removal) continue;
            _pendingDecayDays[entry.CellIndex] = NextDecayDay(entry, dayNumber, removal.StrengthRemoved);
            due.Add(removal);
        }
        UpdateSummary(tick, sourceEventCount: 0, newAshCells: 0, decayedAshCells: due.Count);
        return due;
    }

    public TimberbornAshFieldCollectionRemoval CalculateCollectedFertileStrengthRemoval(
        int cellIndex,
        int strengthToRemove)
    {
        if (strengthToRemove <= 0 ||
            !_entries.TryGetValue(cellIndex, out TimberbornAshFieldEntry entry) ||
            entry.Quality != WildfireAshQuality.Fertile ||
            entry.IsActiveSource)
        {
            return new TimberbornAshFieldCollectionRemoval(cellIndex, 0, RemovedEntry: false);
        }

        int removedStrength = Math.Min(entry.LooseStrength, strengthToRemove);
        return new TimberbornAshFieldCollectionRemoval(
            cellIndex,
            removedStrength,
            RemovedEntry: removedStrength >= entry.Strength);
    }

    public TimberbornAshFieldSnapshot SaveSnapshot()
    {
        _persistenceSaveCount++;
        return new TimberbornAshFieldSnapshot(
            TimberbornAshFieldEntry.CurrentPersistenceVersion,
            _entries.Values
                .OrderBy(static entry => entry.CellIndex)
                .ToArray());
    }

    public TimberbornAshFieldSummary RestoreSnapshot(
        uint tick,
        TimberbornAshFieldSnapshot snapshot,
        int dayNumber = 0)
    {
        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        Clear();
        snapshot.Entries
            .Where(static entry => entry.PersistenceVersion > 0 &&
                entry.PersistenceVersion <= TimberbornAshFieldEntry.CurrentPersistenceVersion)
            .Where(static entry => entry.CellIndex >= 0 && entry.Quality != WildfireAshQuality.None && entry.Strength > 0)
            .ToList()
            .ForEach(entry => _entries[entry.CellIndex] = entry with
            {
                Strength = Math.Clamp(entry.Strength, 1, MaxStrength),
                UpdatedTick = tick,
                UpdatedDayNumber = entry.UpdatedDayNumber == 0 ? dayNumber : entry.UpdatedDayNumber,
            });
        // Snapshot rows can arrive unordered and the last valid duplicate wins.
        foreach (var entry in _entries.Values.OrderBy(entry => entry.CellIndex))
            IndexDeposit(entry);
        PublishWorkedSoil();
        _persistenceLoadCount++;
        return UpdateSummary(tick, sourceEventCount: 0, newAshCells: 0, decayedAshCells: 0);
    }

    public TimberbornAshFieldSummary SyncFromTransportFields(
        uint tick,
        IReadOnlyList<uint> transportFields,
        int dayNumber = 0)
    {
        if (transportFields is null)
        {
            throw new ArgumentNullException(nameof(transportFields));
        }

        return SyncSettledTransport(tick, transportFields as uint[] ?? transportFields.ToArray(), dayNumber);
    }

    internal TimberbornAshFieldSummary SyncSettledTransport(uint tick, ReadOnlySpan<uint> transportFields,
        int dayNumber, FireSimStepCoordinator.StationarySequence? sequence = null)
    {
        // Rest and checked cold edits preserve the transport plane, even for
        // contaminated ash. Ticks and pending decay dates still advance.
        _next.Clear();
        int newAshCells = 0;
        if (_applications.Count == 0 && _relocated.Count == 0 && _pendingDecayDays.Count == 0 &&
            sequence?.SharesTransportWith(_indexedSequence) == true)
        {
            foreach (var entry in _entries.Values)
                _next.Add(entry with { UpdatedTick = tick });
        }
        else newAshCells = ReadDeposits(tick, transportFields, dayNumber);

        // Preserve the public dictionary and grid order. Decay dates now live
        // on the surviving entries. Washed-away cells lose their old dates.
        _entries.Clear();
        foreach (var entry in _next) _entries.Add(entry.CellIndex, entry);
        if (tick != _decayQueuedAt) _pendingDecayDays.Clear();
        _relocated.Clear();
        _applications.Clear();
        _indexedSequence = sequence;
        return UpdateSummary(tick, sourceEventCount: 0, newAshCells, decayedAshCells: 0);
    }

    private int ReadDeposits(uint tick, ReadOnlySpan<uint> transportFields, int dayNumber)
    {
        ResetDepositIndex();
        int newAshCells = 0;
        for (int i = WildfireTransportFieldState.FindAsh(transportFields); i >= 0;
             i = WildfireTransportFieldState.FindAsh(transportFields, i + 1))
        {
            var state = WildfireTransportFieldState.Unpack(transportFields[i]);
            bool existing = _entries.TryGetValue(i, out var prior);
            if (!existing && _relocated.TryGetValue(i, out var moved))
            {
                existing = true;
                prior = moved with { CellIndex = i, SourceKind = TimberbornAshSourceKind.Unknown };
            }
            if (!existing) newAshCells++;
            bool applied = _applications.Contains(i);
            // A same-tick inspection still sees the soil before the queued removal.
            if (tick != _decayQueuedAt && _pendingDecayDays.TryGetValue(i, out int decayDay))
                prior = prior with { UpdatedDayNumber = decayDay, SourceKind = TimberbornAshSourceKind.Unknown };
            bool bound = state.AshContamination == 0 && (applied || prior.BoundStrength > 0);
            var entry = new TimberbornAshFieldEntry(
                i,
                state.AshContamination > 0 ? WildfireAshQuality.Tainted : WildfireAshQuality.Fertile,
                state.Ash * TimberbornFertileAshCollectionService.StrengthPerGood,
                bound ? TimberbornAshSourceKind.WorkedSoil : TimberbornAshSourceKind.Unknown,
                CreatedTick: existing ? prior.CreatedTick : tick,
                UpdatedTick: tick,
                TimberbornAshFieldEntry.CurrentPersistenceVersion,
                CreatedDayNumber: existing ? prior.CreatedDayNumber : dayNumber,
                UpdatedDayNumber: existing && !applied ? prior.UpdatedDayNumber : dayNumber,
                IsActiveSource: state.Source);
            _next.Add(entry);
            IndexDeposit(entry);
        }
        PublishWorkedSoil();
        return newAshCells;
    }

    private void PublishWorkedSoil()
    {
        if (_worked.Count == WorkedSoil.Length)
        {
            int i = 0;
            while (i < _worked.Count && _worked[i] == WorkedSoil[i]) i++;
            if (i == _worked.Count) return;
        }
        WorkedSoil = _worked.ToArray();
    }

    private void ResetDepositIndex()
    {
        _worked.Clear();
        _washout.Clear();
        _soil.Clear();
        _earliestDecayDay = long.MaxValue;
    }

    private void IndexDeposit(TimberbornAshFieldEntry entry)
    {
        _earliestDecayDay = Math.Min(_earliestDecayDay, (long)entry.UpdatedDayNumber + entry.DecayInterval);
        if (entry.BoundStrength > 0) _worked.Add(entry.CellIndex);
        if (entry.SoilCandidate is { } source) _soil.Add(source);
        if (!entry.IsActiveSource && entry.Strength > 0)
            _washout.Add(new(entry.CellIndex, StrengthToAshUnits(entry.Strength)));
    }

    internal static byte StrengthToAshUnits(int strength)
    {
        if (strength <= 0)
        {
            return 0;
        }

        return checked((byte)Math.Clamp(
            (strength + TimberbornFertileAshCollectionService.StrengthPerGood - 1) /
                TimberbornFertileAshCollectionService.StrengthPerGood,
            1,
            MaxStrength));
    }

    public TimberbornAshFieldSummary SyncFromAtmosphericFields(
        uint tick,
        IReadOnlyList<uint> atmosphericFields,
        int dayNumber = 0)
    {
        return SyncFromTransportFields(tick, atmosphericFields, dayNumber);
    }

    private TimberbornAshFieldSummary UpdateSummary(
        uint tick,
        int sourceEventCount,
        int newAshCells,
        int decayedAshCells)
    {
        int fertile = 0, tainted = 0, spent = 0, growth = 0;
        foreach (var entry in _entries.Values)
        {
            switch (entry.Quality)
            {
                case WildfireAshQuality.Fertile: fertile++; break;
                case WildfireAshQuality.Tainted: tainted++; break;
                case WildfireAshQuality.Spent: spent++; break;
            }
            if (entry.GrantsGrowth) growth++;
        }

        LastSummary = new TimberbornAshFieldSummary(
            Tick: tick,
            SourceEventCount: sourceEventCount,
            ContaminatedBurnSourceCellCount: 0,
            ContaminatedAffectedCellCount: 0,
            NewAshCellCount: newAshCells,
            FertileAshCellCount: fertile,
            SpentAshCellCount: spent,
            TaintedAshCellCount: tainted,
            DecayedAshCellCount: decayedAshCells,
            GrowthCandidateCellCount: growth,
            GrowthAppliedGrowableCount: 0,
            GrowthSkippedTaintedCellCount: tainted,
            GrowthFailedConsequenceCount: 0,
            GrowthUnsupportedGrowableCount: 0,
            PersistenceSaveCount: _persistenceSaveCount,
            PersistenceLoadCount: _persistenceLoadCount);

        if (LastSummary.GrowthFailedConsequenceCount > 0)
            _logSink.Warning(LastSummary.ToLogToken());
        else if (LastSummary.SourceEventCount > 0 ||
            LastSummary.FertileAshCellCount > 0 ||
            LastSummary.SpentAshCellCount > 0 ||
            LastSummary.TaintedAshCellCount > 0 ||
            LastSummary.DecayedAshCellCount > 0 ||
            LastSummary.GrowthAppliedGrowableCount > 0)
        {
            _logSink.StepInfo(LastSummary.ToLogToken());
        }

        return LastSummary;
    }

    private static TimberbornAshFieldCollectionRemoval? DecayEntryByDay(
        TimberbornAshFieldEntry entry,
        int dayNumber)
    {
        if (entry.Quality == WildfireAshQuality.None || entry.Strength <= 0)
        {
            return null;
        }

        int intervalDays = entry.DecayInterval;
        int elapsedDays = Math.Max(0, dayNumber - entry.UpdatedDayNumber);
        int strengthToRemove = Math.Min(entry.Strength, elapsedDays / intervalDays);
        return strengthToRemove <= 0
            ? null
            : new TimberbornAshFieldCollectionRemoval(
                entry.CellIndex,
                strengthToRemove,
                RemovedEntry: strengthToRemove >= entry.Strength);
    }

    private static int NextDecayDay(TimberbornAshFieldEntry entry, int dayNumber, int strengthRemoved)
    {
        int intervalDays = entry.DecayInterval;
        return Math.Min(dayNumber, entry.UpdatedDayNumber + (strengthRemoved * intervalDays));
    }
}
