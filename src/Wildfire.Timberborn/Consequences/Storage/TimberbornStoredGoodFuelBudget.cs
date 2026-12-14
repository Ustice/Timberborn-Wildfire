namespace Wildfire.Timberborn.Consequences;

internal readonly record struct TimberbornStoredGoodFuelSelection(TimberbornStoredGoodStack[] Stacks, int RemainingBudget);

internal readonly record struct TimberbornStoredGoodFuelStack(TimberbornStoredGoodStack Stack, byte FuelValue);

/// <summary>Existing per-owner/resource fractional fuel policy. Transient; not a saved goods/history ledger.</summary>
internal sealed class TimberbornStoredGoodFuelBudget
{
    private readonly Dictionary<(string Owner, string Resource), int> _partialFuel = new();
    internal bool HasCredit => _partialFuel.Count != 0;

    // Both snapshot lists are sorted by identity. Check the actual live balance
    // and today's resource definition before borrowing a previous planning read.
    internal bool Matches(TimberbornOwnedConsequenceSnapshot history, TimberbornResourceFuelCatalog catalog)
    {
        if (history.StorageCredits.Count != _partialFuel.Count) return false;
        int index = 0;
        foreach (var credit in history.StorageCredits)
        {
            while (index < history.Owners.Count && history.Owners[index].EntityId.CompareTo(credit.EntityId) < 0)
                index++;
            if (index == history.Owners.Count || history.Owners[index].EntityId != credit.EntityId) return false;
            var key = (history.Owners[index].TargetKey.StableId, credit.ResourceId);
            if (!_partialFuel.TryGetValue(key, out int amount) || amount != credit.FractionalBudget ||
                catalog.Lookup(credit.ResourceId).FuelValue != credit.FuelValue) return false;
        }
        return true;
    }

    internal OwnedStorageCredit[] Capture(IReadOnlyList<OwnedConsequenceOwner> owners, TimberbornResourceFuelCatalog catalog)
    {
        if (_partialFuel.Count == 0) return Array.Empty<OwnedStorageCredit>();
        var identities = owners.ToDictionary(owner => owner.TargetKey.StableId);
        return _partialFuel.Select(pair => new OwnedStorageCredit(identities[pair.Key.Owner].EntityId,
            pair.Key.Resource, pair.Value, catalog.Lookup(pair.Key.Resource).FuelValue)).ToArray();
    }
    internal void Restore(TimberbornOwnedConsequenceSnapshot history, TimberbornResourceFuelCatalog catalog)
    {
        if (_partialFuel.Count != 0) throw new InvalidOperationException("Credit restore requires a new sink.");
        if (history.StorageCredits.Count == 0) return;
        var owners = history.Owners.ToDictionary(owner => owner.EntityId);
        foreach (var credit in history.StorageCredits)
        {
            var profile = catalog.Lookup(credit.ResourceId);
            if (!profile.Known || profile.FuelValue != credit.FuelValue)
                throw new ArgumentException("Saved fractional credit has an incompatible resource definition.");
        }
        foreach (var credit in history.StorageCredits)
            _partialFuel.Add((owners[credit.EntityId].TargetKey.StableId, credit.ResourceId), credit.FractionalBudget);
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
