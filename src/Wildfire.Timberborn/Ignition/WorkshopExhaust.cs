using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Persistence;
using Timberborn.TemplateAttachmentSystem;
using Timberborn.Workshops;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Ignition;

// Production events run on Timberborn's clock. One saved fraction belongs to the
// workshop, including the final increment immediately before a recipe resets.
public sealed class WorkshopExhaust : BaseComponent, IPostInitializableEntity, IDeletableEntity, IPersistentEntity
{
    private static readonly ComponentKey Key = new("Wildfire.WorkshopExhaust");
    private static readonly PropertyKey<float> Work = new("Work");
    private readonly TimberbornFireRuntime _runtime;
    private Manufactory? _factory;
    private BlockObject _block = null!;
    private Guid _id;
    private Vector3Int _vent;
    private float _work;

    public WorkshopExhaust(TimberbornFireRuntime runtime) => _runtime = runtime;

    public void PostInitializeEntity()
    {
        _block = GetComponent<BlockObject>();
        var factory = GetComponent<Manufactory>();
        if (_block.IsPreview || !factory.ProductionRecipes.Any(r => r.ConsumesFuel)) return;
        var attachments = GetComponent<TemplateAttachments>();
        if (!attachments || !attachments.HasAttachment("Smoke")) return;

        var lip = attachments.GetOrCreateAttachment("Smoke").Transform.position;
        _vent = ChimneyOutlet.Above(lip, _block.Blocks.GetOccupiedCoordinates().Select(p => _block.TransformCoordinates(p)));
        _id = GetComponent<EntityComponent>().EntityId;
        _factory = factory;
        factory.ProductionProgressed += OnProgress;
        _runtime.SmokeControls.Chimneys.Register(_id, this);
    }

    public void DeleteEntity()
    {
        if (_factory is null) return;
        _factory.ProductionProgressed -= OnProgress;
        _runtime.SmokeControls.Chimneys.Remove(_id, this);
    }

    private void OnProgress(object sender, ProductionProgressedEventArgs e)
    {
        if (e.ProductionProgressChange > 0 && _factory?.CurrentRecipe is { ConsumesFuel: true, CyclesFuelLasts: > 0 } recipe)
            _work = Exhaust.Accumulate(_work, e.ProductionProgressChange, recipe.CyclesFuelLasts);
    }

    internal bool Ready => _work >= 1;

    internal int? Outlet(FireGrid grid)
    {
        if (!_block.IsFinished || !_block.Positioned || !TimberbornEntityComponentCells.IsInsideGrid(_vent, grid))
            return null;
        return grid.ToIndex(_vent.x, _vent.y, _vent.z);
    }

    // Only consume the interval once the native world step has committed.
    internal void Complete() => _work -= MathF.Floor(_work);

    public void Save(IEntitySaver saver)
    {
        if (_work > 0) saver.GetComponent(Key).Set(Work, _work);
    }

    public void Load(IEntityLoader loader)
    {
        if (loader.TryGetComponent(Key, out var data)) _work = data.Get(Work);
    }
}

internal static class ChimneyOutlet
{
    // A Bakery's smoke attachment sits a layer deeper in its roof than a
    // Smelter's. Skip only contiguous cells of this workshop, once at setup.
    // Exhaust.Emit still rejects a blocked outlet, including another building.
    internal static Vector3Int Above(Vector3 lip, IEnumerable<Vector3Int> workshop)
    {
        var point = Vector3Int.FloorToInt(lip);
        var vent = new Vector3Int(point.x, point.z, point.y + 1);
        while (workshop.Contains(vent)) vent.z++;
        return vent;
    }
}
