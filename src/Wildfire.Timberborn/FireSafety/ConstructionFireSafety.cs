using Timberborn.BlockSystem;
using Timberborn.SingletonSystem;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.FireSafety;

public sealed class ConstructionFireSafety : ILoadableSingleton, IUpdatableSingleton, IUnloadableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly WildfireReleaseSettings _settings;
    private readonly NativeResourceCoordinator _resources;
    private readonly HashSet<FireConstructionSite> _sites = new();
    private long _revision = -1;
    private bool _dirty = true, _enabled, _observed;

    public ConstructionFireSafety(TimberbornFireRuntime runtime, WildfireReleaseSettings settings,
        NativeResourceCoordinator resources) { _runtime = runtime; _settings = settings; _resources = resources; }

    public void Load() => _runtime.CompletedFireTick += Complete;
    public void Unload() { _runtime.CompletedFireTick -= Complete; _sites.Clear(); }
    internal void Add(FireConstructionSite site, BlockObject block)
    {
        if (!_sites.Add(site)) return;
        _dirty = true;
        _runtime.CheckSiteForAsh(block);
    }
    internal void Remove(FireConstructionSite site) => _sites.Remove(site);
    internal void Dirty() => _dirty = true;
    private void Complete(GpuFireStepResult _) { _dirty = true; UpdateSingleton(); }

    internal bool ConstructionAllowed(FireConstructionSite site) => !_resources.IsIndeterminate &&
        !site.NeedsBlock(RequiresFireSafety,
            _runtime.TryObserveFireField(out var field) ? field : null);

    private bool RequiresFireSafety => _settings.IsWildfireEnabled && !_runtime.CanBuildBeforeInitialFireField;

    public void UpdateSingleton()
    {
        if (_sites.Count == 0 || _resources.IsIndeterminate) return;
        bool enabled = RequiresFireSafety;
        bool observed = _runtime.TryObserveFireField(out var field);
        long revision = _runtime.FireObservationRevision;
        if (!_dirty && enabled == _enabled && observed == _observed && revision == _revision) return;
        _dirty = false; // Callbacks can register another site; preserve that new dirty state.
        _resources.TransferInventory(() =>
        {
            foreach (var site in _sites.ToArray())
                if (site) site.Apply(site.NeedsBlock(enabled, observed ? field : null), observed);
        });
        _enabled = enabled; _observed = observed; _revision = revision;
    }
}
