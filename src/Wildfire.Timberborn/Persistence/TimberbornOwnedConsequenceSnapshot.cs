using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Persistence;

public enum OwnedBodyRetention { RetainedBody, RetiredNativeOwner }
public enum OwnedCharredPresentation { None, BurnedBody, BurnedLeftover }
public enum OwnedConsequenceHistoryCapability { Unavailable, Complete }

/// <summary>Immutable accounting definition, never current inventory, yield, or remaining GPU fuel.</summary>
public sealed class OwnedBodyAccountingProfile
{
    public string SpecId { get; }
    public TimberbornBurnDamageTargetKind TargetKind { get; }
    public TimberbornBurnMaterialKind MaterialKind { get; }
    public int Capacity { get; }
    public byte FuelValue { get; }
    public byte Flammability { get; }
    public IReadOnlyList<string> MissingResources { get; }
    public IReadOnlyList<string> AccountedResources { get; }
    public TimberbornBurnableProfile? BurnableProfile { get; }
    public IReadOnlyList<TimberbornBurnDamageResourceStack> ResourceYields { get; }
    public IReadOnlyList<TimberbornBurnDamageResourceStack> ConstructionResources { get; }

    public OwnedBodyAccountingProfile(string specId, TimberbornBurnDamageTargetKind kind, TimberbornBurnMaterialKind material,
        int capacity, byte fuelValue, byte flammability, IEnumerable<string> missing, IEnumerable<string> accounted,
        TimberbornBurnableProfile? burnable, IEnumerable<TimberbornBurnDamageResourceStack> yields,
        IEnumerable<TimberbornBurnDamageResourceStack> construction)
    {
        if (string.IsNullOrWhiteSpace(specId) || capacity < 0 || !Enum.IsDefined(typeof(TimberbornBurnDamageTargetKind), kind) ||
            !Enum.IsDefined(typeof(TimberbornBurnMaterialKind), material)) throw new ArgumentException("Invalid owned accounting definition.");
        SpecId = specId; TargetKind = kind; MaterialKind = material; Capacity = capacity; FuelValue = fuelValue; Flammability = flammability;
        MissingResources = Strings(missing); AccountedResources = Strings(accounted); BurnableProfile = burnable;
        ResourceYields = Stacks(yields); ConstructionResources = Stacks(construction);
    }
    private static IReadOnlyList<string> Strings(IEnumerable<string> values)
    {
        var items = values.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        if (items.Any(string.IsNullOrWhiteSpace) || items.Distinct(StringComparer.Ordinal).Count() != items.Length)
            throw new ArgumentException("Invalid accounting resource ids.");
        return new PublishedRows<string>(items);
    }
    private static IReadOnlyList<TimberbornBurnDamageResourceStack> Stacks(IEnumerable<TimberbornBurnDamageResourceStack> values)
    {
        var items = values.OrderBy(value => value.ResourceId, StringComparer.Ordinal).ThenBy(value => value.Amount).ToArray();
        if (items.Any(value => string.IsNullOrWhiteSpace(value.ResourceId) || value.Amount < 0)) throw new ArgumentException("Invalid accounting stack.");
        return new PublishedRows<TimberbornBurnDamageResourceStack>(items);
    }
    internal bool Matches(OwnedBodyAccountingProfile other) => SpecId == other.SpecId && TargetKind == other.TargetKind &&
        MaterialKind == other.MaterialKind && Capacity == other.Capacity && FuelValue == other.FuelValue && Flammability == other.Flammability &&
        BurnableProfile == other.BurnableProfile && MissingResources.SequenceEqual(other.MissingResources) &&
        AccountedResources.SequenceEqual(other.AccountedResources) && ResourceYields.SequenceEqual(other.ResourceYields) &&
        ConstructionResources.SequenceEqual(other.ConstructionResources);
}

public sealed class OwnedConsequenceOwner
{
    public Guid EntityId { get; }
    public NativeBurnTargetFamily Family { get; }
    public OwnedBodyRetention Retention { get; }
    public OwnedBodyAccountingProfile? Profile { get; }
    public TimberbornBurnDamageTargetKey TargetKey { get; }
    internal bool TracksNaturalProgress => Family is NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop;

    public OwnedConsequenceOwner(Guid entityId, NativeBurnTargetFamily family, OwnedBodyRetention retention, OwnedBodyAccountingProfile? profile)
    {
        if (entityId == Guid.Empty || family is not (NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop or
            NativeBurnTargetFamily.Stockpile or NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Passive or
            NativeBurnTargetFamily.RecoveredStock or NativeBurnTargetFamily.Brush) ||
            !Enum.IsDefined(typeof(OwnedBodyRetention), retention) || (retention == OwnedBodyRetention.RetainedBody) != (profile is not null))
            throw new ArgumentException("Owned retention requires exactly its supported family and retained body profile.");
        if (family is (NativeBurnTargetFamily.Passive or NativeBurnTargetFamily.RecoveredStock) && profile is not null &&
            (profile.Capacity != 0 || profile.FuelValue != 0 || profile.Flammability != 0 ||
             profile.MaterialKind != TimberbornBurnMaterialKind.NonBurnable ||
             profile.ResourceYields.Count != 0 || profile.ConstructionResources.Count != 0 || profile.BurnableProfile is not null ||
             profile.MissingResources.Count != 0 || profile.AccountedResources.Count != 0 ||
             profile.TargetKind is not (TimberbornBurnDamageTargetKind.Unknown or TimberbornBurnDamageTargetKind.Infrastructure or TimberbornBurnDamageTargetKind.Storage)))
            throw new ArgumentException("Passive retained body must have zero nonburnable accounting.");
        EntityId = entityId; Family = family; Retention = retention; Profile = profile;
        TargetKey = new(TimberbornBurnDamageIdentity.ForEntity(entityId, family));
    }
}

public sealed class OwnedNaturalProgress
{
    public Guid EntityId { get; }
    public int AppliedYieldLoss { get; }
    public bool DryRequestSatisfied { get; }
    public bool DeathRequestSatisfied { get; }
    public bool LeftoverRequestSatisfied { get; }
    public OwnedCharredPresentation DesiredPresentation { get; }
    public OwnedNaturalProgress(Guid id, int appliedYieldLoss, bool dry, bool death, bool leftover, OwnedCharredPresentation presentation)
    {
        if (id == Guid.Empty || appliedYieldLoss < 0 || !Enum.IsDefined(typeof(OwnedCharredPresentation), presentation))
            throw new ArgumentException("Invalid natural consequence progress.");
        EntityId = id; AppliedYieldLoss = appliedYieldLoss; DryRequestSatisfied = dry; DeathRequestSatisfied = death;
        LeftoverRequestSatisfied = leftover; DesiredPresentation = presentation;
    }
}

public sealed class OwnedStorageCredit
{
    public Guid EntityId { get; }
    public string ResourceId { get; }
    public int FractionalBudget { get; }
    public byte FuelValue { get; }
    public OwnedStorageCredit(Guid entityId, string resourceId, int fractionalBudget, byte fuelValue)
    {
        if (entityId == Guid.Empty || string.IsNullOrWhiteSpace(resourceId) || fractionalBudget <= 0 || fractionalBudget >= fuelValue)
            throw new ArgumentException("Invalid fractional burn credit.");
        EntityId = entityId; ResourceId = resourceId; FractionalBudget = fractionalBudget; FuelValue = fuelValue;
    }
}

public sealed class TimberbornOwnedConsequenceSnapshot
{
    private readonly OwnedConsequenceOwner[] _owners;
    private readonly OwnedNaturalProgress[] _natural;

    public IReadOnlyList<OwnedConsequenceOwner> Owners { get; }
    internal ReadOnlySpan<OwnedConsequenceOwner> OwnerRows => _owners;
    internal ReadOnlySpan<OwnedNaturalProgress> NaturalRows => _natural;

    // Handoff planning visits the entire history, including retired owners.
    // Walk the immutable rows directly without exposing the backing array.
    internal IEnumerable<KeyValuePair<Guid, OwnedBodyRetention>> Retention
    {
        get
        {
            foreach (var owner in _owners) yield return new(owner.EntityId, owner.Retention);
        }
    }

    public IReadOnlyList<OwnedNaturalProgress> Natural { get; }
    public IReadOnlyList<OwnedStorageCredit> StorageCredits { get; }
    public OwnedNativeDefinitionSet? NativeDefinitions { get; }
    public OwnedNativeCompatibilityCapability NativeCompatibility => NativeDefinitions?.HasInventoryDeclarations == true ?
        OwnedNativeCompatibilityCapability.Complete : OwnedNativeCompatibilityCapability.Unavailable;
    public TimberbornOwnedConsequenceSnapshot(IEnumerable<OwnedConsequenceOwner> owners,
        IEnumerable<OwnedNaturalProgress> natural, IEnumerable<OwnedStorageCredit> credits, OwnedNativeDefinitionSet? nativeDefinitions = null)
    {
        var all = NativeFieldOrder.ByIdentity(owners, static owner => owner.EntityId);
        var progress = NativeFieldOrder.ByIdentity(natural, static item => item.EntityId);
        RequireProgress(all, progress);
        var fractions = credits.OrderBy(item => item.EntityId).ThenBy(item => item.ResourceId, StringComparer.Ordinal).ToArray();
        RequireCredits(all, fractions, nativeDefinitions);
        _owners = all;
        _natural = progress;
        Owners = new PublishedRows<OwnedConsequenceOwner>(all);
        Natural = new PublishedRows<OwnedNaturalProgress>(progress);
        StorageCredits = new PublishedRows<OwnedStorageCredit>(fractions);
        nativeDefinitions?.ValidateOrdered(Owners);
        NativeDefinitions = nativeDefinitions;
    }

    // Only new owners need witnesses and initial progress. Retirement preserves
    // identity, family, credits and natural history, including for harvested crops.
    internal TimberbornOwnedConsequenceSnapshot(TimberbornOwnedConsequenceSnapshot previous,
        IReadOnlyList<OwnedConsequenceOwner> arrivals, IReadOnlyList<OwnedNativeDefinitionWitness> witnesses,
        IReadOnlyList<int> retirements)
    {
        if (previous.NativeDefinitions?.HasInventoryDeclarations != true || arrivals.Count != witnesses.Count)
            throw new ArgumentException("Membership changes need complete native definitions.");
        var progress = new List<OwnedNaturalProgress>();
        for (int i = 0; i < arrivals.Count; i++)
        {
            var arrival = arrivals[i];
            var witness = witnesses[i];
            if (arrival.Retention != OwnedBodyRetention.RetainedBody || arrival.EntityId != witness.EntityId ||
                arrival.Family != witness.Family || arrival.Profile!.SpecId != witness.SpecId)
                throw new ArgumentException("A new live owner must match its native definition.");
            if (arrival.TracksNaturalProgress)
                progress.Add(new(arrival.EntityId, 0, false, false, false, OwnedCharredPresentation.None));
        }

        _owners = NativeFieldOrder.InsertUnique(previous._owners, arrivals, static o => o.EntityId);
        // Retirement positions are from the prior snapshot. An arrival
        // before a retiring body moves its position forward by one.
        int inserted = 0, last = -1;
        foreach (int index in retirements)
        {
            if (index <= last || index >= previous._owners.Length ||
                previous._owners[index].Retention != OwnedBodyRetention.RetainedBody)
                throw new ArgumentException("Retirements must identify live prior owners in identity order.");
            var owner = previous._owners[index];
            while (inserted < arrivals.Count && arrivals[inserted].EntityId.CompareTo(owner.EntityId) < 0) inserted++;
            _owners[index + inserted] = new(owner.EntityId, owner.Family, OwnedBodyRetention.RetiredNativeOwner, null);
            last = index;
        }
        Owners = new PublishedRows<OwnedConsequenceOwner>(_owners);
        NativeDefinitions = arrivals.Count == 0 ? previous.NativeDefinitions : new(previous.NativeDefinitions, witnesses);
        _natural = progress.Count == 0 ? previous._natural :
            NativeFieldOrder.InsertUnique(previous._natural, progress, static p => p.EntityId);
        Natural = progress.Count == 0 ? previous.Natural : new PublishedRows<OwnedNaturalProgress>(_natural);
        StorageCredits = previous.StorageCredits;
    }

    // Both arrays are sorted by ID, but only trees and crops have progress.
    // Search the private arrays directly even for a single stump in a long history.
    private readonly record struct HistoryKey(Guid Id) : IComparable<OwnedConsequenceOwner>, IComparable<OwnedNaturalProgress>
    {
        public int CompareTo(OwnedConsequenceOwner owner) => Id.CompareTo(owner.EntityId);
        public int CompareTo(OwnedNaturalProgress progress) => Id.CompareTo(progress.EntityId);
    }

    // Each association publishes a distinct identity for the admission cache.
    // Keep only the immutable rows, without retaining the rest of the snapshot.
    internal sealed class OrderedIds : IReadOnlyList<Guid>
    {
        private readonly OwnedConsequenceOwner[] _rows;
        internal OrderedIds(TimberbornOwnedConsequenceSnapshot source) => _rows = source._owners;
        public int Count => _rows.Length;
        public Guid this[int index] => _rows[index].EntityId;
        internal bool Has(Guid id) => _rows.AsSpan().BinarySearch(new HistoryKey(id)) >= 0;
        public IEnumerator<Guid> GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return this[i];
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // Membership changes preserve credit identities but can shift every row.
    // Resolve only the owners that still have a fractional balance.
    internal OwnedConsequenceOwner CreditOwner(OwnedStorageCredit credit)
    {
        int index = _owners.AsSpan().BinarySearch(new HistoryKey(credit.EntityId));
        if (index < 0) throw new InvalidOperationException("Storage credit lost its original owner.");
        return _owners[index];
    }

    // Remnants arrive in Guid order. With many stumps a single pass is cheaper
    // than two binary searches per tree. Retired crops and trees still have
    // progress rows, so both cursors advance through the original history.
    internal ref struct RemnantReader
    {
        private readonly ReadOnlySpan<OwnedConsequenceOwner> _owners;
        private readonly ReadOnlySpan<OwnedNaturalProgress> _natural;
        private readonly bool _scan;
        private int _owner;
        private int _progress;

        internal RemnantReader(TimberbornOwnedConsequenceSnapshot history, int count)
        {
            _owners = history.OwnerRows;
            _natural = history.NaturalRows;
            _owner = _progress = 0;
            // On the farm replay a scan won at 50 owners per stump but lost
            // at 100 on Mono. Keep binary search for sparse observations.
            _scan = count > _owners.Length / 32;
        }

        internal (int OwnerIndex, OwnedBodyAccountingProfile Profile, OwnedNaturalProgress Progress) ReadNext(Guid id)
        {
            if (_scan)
            {
                while (_owner < _owners.Length && _owners[_owner].EntityId != id)
                {
                    if (_owners[_owner].TracksNaturalProgress) _progress++;
                    _owner++;
                }
            }
            else
            {
                var key = new HistoryKey(id);
                _owner = _owners.BinarySearch(key);
                _progress = _natural.BinarySearch(key);
            }

            if ((uint)_owner >= (uint)_owners.Length || (uint)_progress >= (uint)_natural.Length ||
                _natural[_progress].EntityId != id || _owners[_owner] is not
                { Family: NativeBurnTargetFamily.Tree, Retention: OwnedBodyRetention.RetainedBody, Profile: { } profile })
                throw new NotSupportedException("Native tree remnant requires its original retained tree accounting.");
            return (_owner, profile, _natural[_progress]);
        }
    }

    // These arrays are canonical by Guid. Walk them together, including retired
    // owners, so neither a duplicate nor a substitution can satisfy the count.
    private static void RequireProgress(OwnedConsequenceOwner[] owners, OwnedNaturalProgress[] natural)
    {
        int next = 0;
        for (int i = 0; i < owners.Length; i++)
        {
            var owner = owners[i];
            if (i > 0 && owner.EntityId == owners[i - 1].EntityId)
                throw new ArgumentException("Duplicate owned body identity.");
            if (!owner.TracksNaturalProgress) continue;
            if (next == natural.Length || natural[next++].EntityId != owner.EntityId)
                throw new ArgumentException("Natural history needs a unique canonical natural owner.");
        }
        if (next != natural.Length)
            throw new ArgumentException("Natural history needs a unique canonical natural owner.");
    }

    private static void RequireCredits(OwnedConsequenceOwner[] owners, OwnedStorageCredit[] credits,
        OwnedNativeDefinitionSet? definitions)
    {
        int index = 0;
        for (int i = 0; i < credits.Length; i++)
        {
            var credit = credits[i];
            while (index < owners.Length && owners[index].EntityId.CompareTo(credit.EntityId) < 0) index++;
            if (index == owners.Length || owners[index].EntityId != credit.EntityId ||
                owners[index].Family is not (NativeBurnTargetFamily.Stockpile or NativeBurnTargetFamily.Structure or
                    NativeBurnTargetFamily.RecoveredStock or NativeBurnTargetFamily.Tree) ||
                i > 0 && credits[i - 1].EntityId == credit.EntityId && credits[i - 1].ResourceId == credit.ResourceId)
                throw new ArgumentException("Storage history needs a unique canonical inventory owner.");
            if (owners[index].Family != NativeBurnTargetFamily.Tree) continue;
            if (definitions?.HasInventoryDeclarations != true ||
                definitions.Get(credit.EntityId).InventoryDeclarations is not { Count: 1 } declarations ||
                declarations[0].Role != TimberbornNativeInventoryRole.GoodStack)
                throw new ArgumentException("Tree storage credit requires its original ground-inventory witness.");
        }
    }

    internal void ValidateAssociation(FireSimSnapshot simulation, TimberbornMaterialBindingSnapshot bindings,
        TimberbornConsequencePersistenceSnapshot damage)
    {
        // Boundary callers may supply their own mutable collections. Never retain them.
        new OwnedHistoryAssociation(this, bindings).Validate(simulation, damage);
    }
}
