using Timberborn.BlockSystem;
using Timberborn.CoreUI;
using Timberborn.EntitySystem;
using Timberborn.Fields;
using Timberborn.Forestry;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Persistence;
using Timberborn.QuickNotificationSystem;
using Timberborn.SingletonSystem;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Tools;

public sealed class PlannedBurnService : ILoadableSingleton, IUnloadableSingleton, ISaveableSingleton, IBurnPreviewSource
{
    private static readonly SingletonKey Key = new("WildfirePlannedBurn");
    private static readonly PropertyKey<string> Pending = new("Sites");
    private readonly BurnPreviewTracer _tracer = new();
    private readonly BurnOrders _orders = new();
    private KindlingCue[] _submittedSmoke = Array.Empty<KindlingCue>();

    private readonly TimberbornFireRuntime _runtime;
    private readonly EntityRegistry _entities;
    private readonly FireResponseCoverage _coverage;
    private readonly WorkingHoursManager _hours;
    private readonly IDayNightCycle _clock;
    private readonly ITimberbornWindProvider _wind;
    private readonly DialogBoxShower _dialogs;
    private readonly ILoc _loc;
    private readonly QuickNotificationService _notices;
    private readonly ISingletonLoader _loader;

    public PlannedBurnService(TimberbornFireRuntime runtime, EntityRegistry entities,
        ITimberbornWindProvider wind, DialogBoxShower dialogs, ILoc loc, QuickNotificationService notices,
        ISingletonLoader loader, FireResponseCoverage coverage, WorkingHoursManager hours, IDayNightCycle clock)
    {
        _runtime = runtime;
        _entities = entities;
        _coverage = coverage;
        _hours = hours;
        _clock = clock;
        _wind = wind;
        _dialogs = dialogs;
        _loc = loc;
        _notices = notices;
        _loader = loader;
    }

    public void Load()
    {
        if (_loader.TryGetSingleton(Key, out var data) && data.Has(Pending) && !_orders.Restore(data.Get(Pending)))
            _notices.SendWarningNotification(_loc.T("Wildfire.Burn.Invalid"));
        _runtime.PreparingFireTick += Prepare;
        _runtime.CompletedFireTick += Complete;
    }

    public void Save(ISingletonSaver saver)
    {
        if (_orders.Count > 0) saver.GetSingleton(Key).Set(Pending, _orders.Encode());
    }

    public void Unload()
    {
        _runtime.Kindling.Clear();
        _submittedSmoke = Array.Empty<KindlingCue>();
        _runtime.PreparingFireTick -= Prepare;
        _runtime.CompletedFireTick -= Complete;
    }

    FireSimWind IBurnPreviewSource.Wind => _wind.CurrentWind;
    long? IBurnPreviewSource.FieldRevision => _runtime.FireResponseEnabled ? _runtime.FireObservationRevision : null;

    BurnPreview? IBurnPreviewSource.Preview(IEnumerable<Guid> owners) =>
        _runtime.TryPeekBurnField(out var grid, out var field)
            ? _tracer.Trace(grid, field, Footprints(owners, grid)) : null;

    BlockObject? IBurnPreviewSource.LinkedBlock(int cell) =>
        _runtime.SettledMaterialAt(cell)?.Owner?.EntityId is { } owner ? LiveBlock(owner) : null;

    BlockObject? IBurnPreviewSource.LiveBlock(Guid owner) => LiveBlock(owner);

    private BlockObject? LiveBlock(Guid owner)
    {
        var entity = _entities.GetEntity(owner);
        return entity && !entity.Deleted && entity.TryGetComponent(out BlockObject block) &&
            block.Positioned && !block.IsPreview && block.AddedToService ? block : null;
    }

    private IEnumerable<IgnitionFootprint> Footprints(IEnumerable<Guid> owners, FireGrid grid)
    {
        foreach (var owner in owners)
            yield return LiveBlock(owner) is { } block
                ? _runtime.ReadIgnitionFootprint(owner, block, grid)
                : new(owner, 0, Array.Empty<int>());
    }

    internal void Review(IEnumerable<BlockObject> selection)
    {
        var owners = selection.Where(b => b && b.Positioned).Select(b => b.GetComponent<EntityComponent>().EntityId)
            .Distinct().ToArray();
        if (Inspect(owners) is not { } plan)
        {
            _notices.SendWarningNotification(_loc.T("Wildfire.Burn.Unavailable"));
            return;
        }

        var skipped = new BurnSkips(plan.Wet, plan.Hot, plan.Empty);
        if (plan.Sites.Length == 0)
        {
            _notices.SendWarningNotification(skipped.NoSites(_loc, " "));
            return;
        }
        var lines = BurnWatch.Describe(plan, _loc, _hours, _clock);
        if (skipped.Any) lines.Add(skipped.Counts(_loc));
        lines.Add(_loc.T("Wildfire.Burn.Border", plan.BorderTiles, plan.DownwindTiles));
        if (plan.OverheadTiles > 0) lines.Add(_loc.T("Wildfire.Burn.Above", plan.OverheadTiles));
        if (plan.ConnectedTiles > plan.BorderTiles)
            lines.Add(_loc.T(plan.ConnectedTiles == PlannedBurn.ConnectedTileLimit
                ? "Wildfire.Burn.ConnectedLimit" : "Wildfire.Burn.Connected", plan.ConnectedTiles));
        lines.Add(BurnWind.InView(plan.Wind).Describe(_loc));
        if (plan.ExplosiveStock) lines.Add(_loc.T("Wildfire.Burn.Explosive"));
        if (plan.OilTank) lines.Add(_loc.T("Wildfire.Burn.OilTank"));
        if (plan.TaintedFuel) lines.Add(_loc.T("Wildfire.Burn.Tainted"));
        if (plan.Plants != default)
        {
            var (crops, trees) = plan.Plants;
            lines.Add(_loc.T("Wildfire.Burn.Nearby", BurnPlantExposure.Radius));
            lines.Add(plan.Wind.Strength == 0
                ? _loc.T("Wildfire.Burn.Calm", crops.Nearby, trees.Nearby)
                : _loc.T("Wildfire.Burn.Crops", crops.Downwind, crops.Nearby) + "   " +
                  _loc.T("Wildfire.Burn.Trees", trees.Downwind, trees.Nearby));
            if (crops.Downwind + trees.Downwind > 0) lines.Add(_loc.T("Wildfire.Burn.Wait"));
        }
        lines.Add(plan.AcrossGapTiles is > 0
            ? _loc.T("Wildfire.Burn.Gap", plan.AcrossGapTiles.Value)
            : _loc.T("Wildfire.Burn.Escape"));
        _dialogs.Create().SetMessage(string.Join("\n", lines))
            .SetConfirmButton(() => Confirm(owners, plan), _loc.T("Wildfire.Burn.Light"))
            .SetDefaultCancelButton(_loc.T("Wildfire.Burn.Cancel")).Show();
    }

    private void Confirm(Guid[] owners, PlannedBurn reviewed)
    {
        if (Inspect(owners) is not { } current || !current.Sites.SequenceEqual(reviewed.Sites) ||
            current with { Sites = reviewed.Sites } != reviewed)
        {
            _notices.SendWarningNotification(_loc.T("Wildfire.Burn.Changed"));
            return;
        }
        _orders.Add(reviewed.Sites, reviewed.Wind);
        _notices.SendNotification(_loc.T("Wildfire.Burn.Queued", _orders.Count));
    }

    private PlannedBurn? Inspect(IEnumerable<Guid> owners)
    {
        if (!_runtime.FireResponseEnabled || !_runtime.TryObserveFireField(out var field)) return null;
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        if (_runtime.CreateBurnMaterialReader() is not { } materialAt) return null;
        var plan = PlannedBurn.Inspect(grid, field.Cells, _wind.CurrentWind,
            Footprints(owners, grid), materialAt, LivePlants(grid));
        return _coverage.Review(grid, plan, static (bell, targets) =>
            bell.Mobilization.WaterAccess(bell, bell.Access.Accesses[0], targets).Any());
    }

    // Evaluated only during review and confirmation of a contaminated burn.
    private IEnumerable<BurnPlant> LivePlants(FireGrid grid)
    {
        foreach (var entity in _entities.Entities)
        {
            if (entity.Deleted || !entity.TryGetComponent(out LivingNaturalResource plant) || plant.IsDead ||
                !entity.TryGetComponent(out BlockObject block) || block.IsPreview || !block.Positioned ||
                !block.AddedToService) continue;
            var p = block.Coordinates;
            if (!TimberbornEntityComponentCells.IsInsideGrid(p, grid)) continue;
            int root = grid.ToIndex(p.x, p.y, p.z);
            if (entity.TryGetComponent<TreeComponent>(out _)) yield return new(root, BurnPlantKind.Tree);
            else if (entity.TryGetComponent<Crop>(out _)) yield return new(root, BurnPlantKind.Crop);
        }
    }

    private void Prepare(TimberbornFireSystem system)
    {
        if (_orders.Count == 0 || !_runtime.FireResponseEnabled || !_runtime.TryObserveFireField(out var field)) return;
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        var sites = PlannedBurn.RecheckSites(grid, field.Cells, Footprints(_orders.Owners, grid));
        if (_runtime.CreateBurnMaterialReader() is not { } materialAt) return;
        var (smoke, sparks, windCancelled) = _orders.Prepare(sites, _wind.CurrentWind.Normalized());
        // A retried dispatch retains its original inputs until completion.
        if (smoke.Length != 0) _submittedSmoke = smoke;
        for (int i = 0; i < smoke.Length; i++)
        {
            int cell = smoke[i].Cell;
            var air = WildfireTransportFieldState.Unpack(field.TransportFields[cell]);
            var fuel = WildfireMaterialFieldState.Unpack(materialAt(cell).PackedState);
            smoke[i] = smoke[i] with { Tainted = fuel.SmokeContamination > 0 };
            if (PlannedBurn.Kindling(cell, air, fuel) is { } change)
                system.RegisterChange(change, "planned_burn_smoke", shouldLog: false);
        }
        foreach (int cell in sparks)
            system.RegisterChange(new FireSimChange(cell, Ignite: true), "planned_burn", shouldLog: false);
        if (windCancelled > 0)
            _notices.SendWarningNotification(_loc.T("Wildfire.Burn.WindChanged", windCancelled));
        else if (smoke.Length == 0 && sparks.Length == 0 && _orders.Count == 0)
            _notices.SendWarningNotification(_loc.T("Wildfire.Burn.Changed"));
    }

    private void Complete(GpuFireStepResult step)
    {
        var submitted = _orders.Complete();
        _runtime.Kindling.Commit(_submittedSmoke, submitted, step.Deltas);
        _submittedSmoke = Array.Empty<KindlingCue>();
        if (submitted.Length == 0) return;
        // Timberborn reuses one notification label. Sending a count here
        // would replace the fire warning and remove its click target.
        if (_runtime.SentWarningAt(step.Tick)) return;
        int started = step.Deltas.Count(delta => PackedCell.BurningLevel(delta.OldCell) == 0 &&
            PackedCell.BurningLevel(delta.NewCell) > 0 && Array.BinarySearch(submitted, delta.CellIndex) >= 0);
        _notices.SendNotification(_loc.T("Wildfire.Burn.Started", started));
    }
}
