namespace Wildfire.Timberborn.Consequences;

internal readonly record struct TimberbornStoredGoodFuelSelection(TimberbornStoredGoodStack[] Stacks, int RemainingBudget);

internal readonly record struct TimberbornStoredGoodFuelStack(TimberbornStoredGoodStack Stack, byte FuelValue);

/// <summary>Existing per-owner/resource fractional fuel policy. Transient; not a saved goods/history ledger.</summary>
internal sealed class TimberbornStoredGoodFuelBudget
{
    private readonly Dictionary<(string Owner, string Resource), int> _partialFuel = new();
    internal bool HasCredit => _partialFuel.Count != 0;

    // Check the actual live balance and today's resource definition before
    // borrowing a previous planning read. Most histories have no credits.
    internal bool Matches(TimberbornOwnedConsequenceSnapshot history, TimberbornResourceFuelCatalog catalog)
    {
        var credits = history.StorageCredits;
        if (credits.Count != _partialFuel.Count) return false;
        for (int i = 0; i < credits.Count; i++)
        {
            var credit = credits[i];
            var key = (history.RequireOwner(credit.EntityId).TargetKey.StableId, credit.ResourceId);
            if (!_partialFuel.TryGetValue(key, out int amount) || amount != credit.FractionalBudget ||
                catalog.Lookup(credit.ResourceId).FuelValue != credit.FuelValue) return false;
        }
        return true;
    }

    internal OwnedStorageCredit[] Capture(IReadOnlyList<OwnedConsequenceOwner> owners, TimberbornResourceFuelCatalog catalog)
    {
        if (_partialFuel.Count == 0) return Array.Empty<OwnedStorageCredit>();
        // A fresh capture can arrive in registration order. Filter by the
        // full family key before building the reverse map for the save.
        var credited = _partialFuel.Keys.Select(key => new TimberbornBurnDamageTargetKey(key.Owner)).ToHashSet();
        var identities = owners.Where(owner => credited.Contains(owner.TargetKey))
            .ToDictionary(owner => owner.TargetKey.StableId);
        return _partialFuel.Select(pair => new OwnedStorageCredit(identities[pair.Key.Owner].EntityId,
            pair.Key.Resource, pair.Value, catalog.Lookup(pair.Key.Resource).FuelValue)).ToArray();
    }

    internal void Restore(TimberbornOwnedConsequenceSnapshot history, TimberbornResourceFuelCatalog catalog)
    {
        if (_partialFuel.Count != 0) throw new InvalidOperationException("Credit restore requires a new sink.");
        if (history.StorageCredits.Count == 0) return;
        // Validate the entire catalog before applying even the first credit.
        foreach (var credit in history.StorageCredits)
        {
            var profile = catalog.Lookup(credit.ResourceId);
            if (!profile.Known || profile.FuelValue != credit.FuelValue)
                throw new ArgumentException("Saved fractional credit has an incompatible resource definition.");
        }
        foreach (var credit in history.StorageCredits)
            _partialFuel.Add((history.RequireOwner(credit.EntityId).TargetKey.StableId, credit.ResourceId), credit.FractionalBudget);
    }

    internal TimberbornStoredGoodFuelSelection Select(string stableId, IEnumerable<TimberbornStoredGoodFuelStack> stacks, int burnBudget)
    {
        int remainingBudget = Math.Max(0, burnBudget);
        var selected = stacks.Select(stack =>
        {
            int fuelValue = Math.Max(1, (int)stack.FuelValue);
            var key = (Owner: stableId, Resource: stack.Stack.ResourceId);
            int partial = _partialFuel.GetValueOrDefault(key);
            int spendable = partial + remainingBudget;
            int amount = Math.Min(stack.Stack.Amount, spendable / fuelValue);
            int consumed = amount * fuelValue;
            remainingBudget = Math.Max(0, remainingBudget - Math.Max(0, consumed - partial));
            int nextPartial = spendable - consumed;
            if (amount >= stack.Stack.Amount)
            {
                _partialFuel.Remove(key);
                remainingBudget = nextPartial;
            }
            else if (nextPartial > 0)
            {
                _partialFuel[key] = nextPartial;
                remainingBudget = 0;
            }
            else _partialFuel.Remove(key);
            return new TimberbornStoredGoodStack(stack.Stack.ResourceId, amount);
        }).Where(stack => stack.Amount > 0).ToArray();
        return new TimberbornStoredGoodFuelSelection(selected, remainingBudget);
    }
}
