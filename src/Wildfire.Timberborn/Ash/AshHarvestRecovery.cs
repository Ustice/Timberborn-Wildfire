using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.Goods;
using Timberborn.RecoveredGoodSystem;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Ash;

// Native capacity cleanup can run after the carrier and the executor have
// both loaded. Finish that handoff before the first tick or paused save.
public sealed class AshHarvestRecovery : IUpdatableSingleton
{
    private readonly List<AshHarvestExecutor> _loading = new();
    private readonly HashSet<AshHarvestExecutor> _waiting = new();
    private readonly IContainer _container;
    private readonly IBlockService _blocks;
    private NativeAshPile? _pile;
    private bool _unavailable;

    public AshHarvestRecovery(IContainer container, IBlockService blocks) =>
        (_container, _blocks) = (container, blocks);

    internal void ObserveLoad(AshHarvestExecutor worker) => _loading.Add(worker);

    // Do not create a block in a worker tick or enqueue goods in the
    // unsaved demolition queue. The native hands stay authoritative until
    // a placement succeeds, including when the game is saved in between.
    internal void Request(AshHarvestExecutor worker)
    {
        if (!_unavailable) _waiting.Add(worker);
    }

    public void UpdateSingleton()
    {
        if (_loading.Count > 0)
        {
            foreach (var worker in _loading)
                if (worker) worker.CompleteCargoLoad();
            _loading.Clear();
        }
        if (_waiting.Count == 0) return;
        foreach (var worker in _waiting)
        {
            if (!worker || !worker.CanSetDownAsh) continue;
            if (_pile is null)
            {
                try { _pile = new NativeAshPile(_container, _blocks); }
                catch (Exception error)
                {
                    // A missing game API cannot consume the carrier's goods.
                    _unavailable = true;
                    Debug.LogWarning($"Wildfire cannot place loose ash on this build. {error.Message}");
                    break;
                }
            }
            worker.TrySetDownAsh(_pile);
        }
        _waiting.Clear();
    }
}

internal sealed class NativeAshPile
{
    private delegate bool Find(Vector3Int origin, out Vector3Int location);
    private readonly Find _find;
    private readonly Action<Vector3Int, IEnumerable<GoodAmount>> _create;
    private readonly IBlockService _blocks;

    internal NativeAshPile(IContainer container, IBlockService blocks)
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
