using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;

namespace Wildfire.Timberborn.Compatibility;

// Legacy native reconstruction only: capture after burn consumption and worker interruption,
// restore after deletion with recovery disabled. This does not authorize owned-material rebinding.
internal sealed class TimberbornRebuildInventorySnapshot
{
    private readonly string _name;
    private readonly int _capacity;
    private readonly bool _publicInput, _publicOutput, _ignorableCapacity;
    private readonly StorableGoodAmount[] _allowed;
    private readonly GoodAmount[] _stock;
    private bool _applied;

    private TimberbornRebuildInventorySnapshot(Inventory inventory)
    {
        _name = inventory.ComponentName;
        if (string.IsNullOrWhiteSpace(_name)) throw new InvalidOperationException("Rebuild inventory has no component name.");
        _capacity = inventory.Capacity;
        _publicInput = inventory.PublicInput;
        _publicOutput = inventory.PublicOutput;
        _ignorableCapacity = ReadField<bool>(inventory, "_ignorableCapacity");
        _allowed = inventory.AllowedGoods.ToArray();
        // Building material is restored separately from the actual construction cost and damage.
        // Copying the old construction inventory as well would count that material twice.
        _stock = _name == "ConstructionSite" ? Array.Empty<GoodAmount>() : inventory.Stock.ToArray();
    }

    public static TimberbornRebuildInventorySnapshot Capture(Inventory inventory) => new(inventory);

    public static TimberbornRebuildInventorySnapshot[] CaptureAll(IEnumerable<Inventory> inventories)
    {
        var snapshots = inventories.Select(Capture).ToArray();
        if (snapshots.Select(snapshot => snapshot._name).Distinct(StringComparer.Ordinal).Count() != snapshots.Length)
            throw new InvalidOperationException("Rebuild inventory names must be unique.");
        return snapshots;
    }

    public static void ApplyAll(TimberbornRebuildInventorySnapshot[] snapshots, BlockObject blockObject)
    {
        var inventories = blockObject.AllComponents.OfType<Inventory>()
            .ToDictionary(inventory => inventory.ComponentName, StringComparer.Ordinal);
        var destinations = snapshots.Select(snapshot => inventories.TryGetValue(snapshot._name, out var inventory)
            ? inventory : throw new InvalidOperationException($"Rebuilt inventory {snapshot._name} is missing.")).ToArray();
        if (snapshots.Select(snapshot => snapshot._name).Distinct(StringComparer.Ordinal).Count() != snapshots.Length)
            throw new InvalidOperationException("Rebuild inventory names must be unique.");
        for (int i = 0; i < snapshots.Length; i++) snapshots[i].ValidateDestination(destinations[i]);
        for (int i = 0; i < snapshots.Length; i++) snapshots[i].ApplyTo(destinations[i]);
    }

    internal void ApplyTo(Inventory inventory)
    {
        ValidateDestination(inventory);
        // Never retry after a native callback failure, even if the outer dispatch fails to stop.
        _applied = true;
        inventory.Initialize(_name, _capacity, _allowed, _publicInput, _publicOutput,
            _ignorableCapacity, ReadField<IGoodDisallower>(inventory, "_goodDisallower"));
        // Retain the new entity's policy owner; the original disallower can reference a deleted workshop.
        foreach (var goods in _stock) TimberbornInventoryMutations.RestoreExisting(inventory, goods);
    }

    private void ValidateDestination(Inventory inventory)
    {
        if (_applied) throw new InvalidOperationException("Rebuild inventory stock was already restored or attempted.");
        if (!string.Equals(inventory.ComponentName, _name, StringComparison.Ordinal) || inventory.Stock.Count != 0)
            throw new InvalidOperationException($"Rebuilt inventory {_name} is not the expected empty destination.");
    }

    private static T ReadField<T>(Inventory inventory, string name) =>
        typeof(Inventory).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(inventory) is T value
            ? value : throw new InvalidOperationException($"Native inventory field {name} is unavailable.");
}
