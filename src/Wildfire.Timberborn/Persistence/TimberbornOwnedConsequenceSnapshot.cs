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
        return Array.AsReadOnly(items);
    }
    private static IReadOnlyList<TimberbornBurnDamageResourceStack> Stacks(IEnumerable<TimberbornBurnDamageResourceStack> values)
    {
        var items = values.OrderBy(value => value.ResourceId, StringComparer.Ordinal).ThenBy(value => value.Amount).ToArray();
        if (items.Any(value => string.IsNullOrWhiteSpace(value.ResourceId) || value.Amount < 0)) throw new ArgumentException("Invalid accounting stack.");
        return Array.AsReadOnly(items);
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
    public OwnedConsequenceOwner(Guid entityId, NativeBurnTargetFamily family, OwnedBodyRetention retention, OwnedBodyAccountingProfile? profile)
    {
        if (entityId == Guid.Empty || family is not (NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop or
            NativeBurnTargetFamily.Stockpile or NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Passive or NativeBurnTargetFamily.RecoveredStock) ||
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
    public IReadOnlyList<OwnedConsequenceOwner> Owners { get; }
    internal IEnumerable<KeyValuePair<Guid, OwnedBodyRetention>> Retention =>
        Owners.Select(static owner => new KeyValuePair<Guid, OwnedBodyRetention>(owner.EntityId, owner.Retention));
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
        Owners = Array.AsReadOnly(all);
        Natural = Array.AsReadOnly(progress);
        StorageCredits = Array.AsReadOnly(fractions);
        nativeDefinitions?.ValidateOrdered(Owners);
        NativeDefinitions = nativeDefinitions;
    }

    // The immutable prior snapshot already accounts for every historical identity,
    // including retired owners. A single new owner cannot alter any prior credit.
    internal TimberbornOwnedConsequenceSnapshot(TimberbornOwnedConsequenceSnapshot previous,
        OwnedConsequenceOwner arrival, OwnedNativeDefinitionWitness witness)
    {
        if (previous.NativeDefinitions is null || arrival.Retention != OwnedBodyRetention.RetainedBody ||
            arrival.EntityId != witness.EntityId || arrival.Family != witness.Family || arrival.Profile!.SpecId != witness.SpecId)
            throw new ArgumentException("A new live owner must match its native definition.");
        Owners = NativeFieldOrder.InsertUnique(previous.Owners, arrival, static o => o.EntityId);
        NativeDefinitions = new(previous.NativeDefinitions, witness);
        Natural = arrival.Family is NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop
            ? NativeFieldOrder.InsertUnique(previous.Natural,
                new OwnedNaturalProgress(arrival.EntityId, 0, false, false, false, OwnedCharredPresentation.None),
                static p => p.EntityId)
            : previous.Natural;
        StorageCredits = previous.StorageCredits;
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
            if (owner.Family is not (NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop)) continue;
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
