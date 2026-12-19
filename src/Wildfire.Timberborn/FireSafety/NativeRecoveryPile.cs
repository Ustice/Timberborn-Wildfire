using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.RecoveredGoodSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireSafety;

// Place goods synchronously so a paused save never depends on Timberborn's
// transient queue for demolition piles.
internal sealed class NativeRecoveryPile
{
    private delegate bool Find(Vector3Int origin, out Vector3Int location);
    private readonly Find _find;
    private readonly Action<Vector3Int, IEnumerable<GoodAmount>> _create;
    private readonly IBlockService _blocks;

    internal NativeRecoveryPile(IContainer container, IBlockService blocks)
    {
        _blocks = blocks;
        // These two game singletons are internal. Bind only their public
        // placement operations, once per settlement that needs a fallback.
        _find = Bind<Find>(container, "RecoveredGoodStackCoordinatesFinder", "FindValidCoordinates");
        _create = Bind<Action<Vector3Int, IEnumerable<GoodAmount>>>(container, "RecoveredGoodStackFactory", "Create");
    }

    private static T Bind<T>(IContainer container, string name, string method) where T : Delegate
    {
        var type = typeof(RecoveredGoodStack).Assembly.GetType("Timberborn.RecoveredGoodSystem." + name, true)!;
        return (T)Delegate.CreateDelegate(typeof(T), container.GetInstance(type), method);
    }

    internal Action PrepareSalvage(BlockObject source, Inventory inventory)
    {
        var items = inventory.Stock.ToArray();
        var footprint = source.PositionedBlocks.GetFoundationBlocks()
            .Select(block => (block.Coordinates.x, block.Coordinates.y)).ToHashSet();
        // The native search can return the roof of the very building we are
        // replacing. Search from the edge, and require an independent site.
        var origin = source.Coordinates;
        foreach (var offset in new[] { Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down })
        {
            var edge = origin;
            while (footprint.Contains((edge.x, edge.y))) edge += offset;
            if (!_find(edge, out var cell) || footprint.Contains((cell.x, cell.y)) || StackAt(cell)) continue;
            return () =>
            {
                if (!inventory.Stock.SequenceEqual(items) || items.Any(item => !inventory.HasUnreservedStock(item)))
                    throw new InvalidOperationException("Goods changed during reconstruction.");
                _create(cell, items);
                var pile = StackAt(cell);
                if (!pile || pile!.Inventory.TotalAmountInStock != inventory.TotalAmountInStock ||
                    items.Any(item => pile.Inventory.AmountInStock(item.GoodId) != item.Amount))
                    throw new InvalidOperationException("Recovered goods do not match the surviving stock.");
                foreach (var item in items) inventory.TakeExisting(item);
            };
        }
        throw new TimberbornStructureRebuildRefusal("NoPile", "No separate space for the surviving stock.");
    }

    internal Action<GoodAmount>? At(Vector3 position)
    {
        var origin = new Vector3Int(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.z), Mathf.FloorToInt(position.y));
        var stack = StackAt(origin);
        if (stack) return unit => Place(origin, stack, unit);
        if (!_find(origin, out var location)) return null;
        return unit => Place(location, null, unit);
    }

    private RecoveredGoodStack? StackAt(Vector3Int cell) =>
        _blocks.GetObjectsWithComponentAt<RecoveredGoodStack>(cell).FirstOrDefault();

    private void Place(Vector3Int cell, RecoveredGoodStack? stack, GoodAmount unit)
    {
        int before = stack ? stack!.Inventory.AmountInStock(unit.GoodId) : 0;
        if (stack) stack!.GiveGoodAmounts(new[] { unit });
        else _create(cell, new[] { unit });
        var result = StackAt(cell);
        if (!result || result!.Inventory.AmountInStock(unit.GoodId) != before + 1)
            throw new InvalidOperationException("Loose ash did not reach the recovered goods pile.");
    }
}
