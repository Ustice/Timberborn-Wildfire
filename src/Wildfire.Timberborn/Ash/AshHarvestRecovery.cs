using Bindito.Core;
using Timberborn.BlockSystem;
using Wildfire.Timberborn.FireSafety;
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
    private NativeRecoveryPile? _pile;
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
                try { _pile = new NativeRecoveryPile(_container, _blocks); }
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
