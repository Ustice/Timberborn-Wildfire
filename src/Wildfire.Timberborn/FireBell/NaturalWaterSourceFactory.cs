using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.TickSystem;
using Wildfire.Timberborn.Qa;
using Wildfire.Timberborn.Resources;
using UnityEngine;

namespace Wildfire.Timberborn.FireBell;

internal sealed class NaturalWaterSourceFactory
{
    internal const string TemplateName = "Wildfire.NaturalWaterSource.QA";
    private readonly ISpecService _specs;
    private readonly BlockObjectFactory _factory;
    private readonly EntityRegistry _entities;
    private readonly EntityService _entityService;
    private readonly NaturalWaterSourceShore _shore;
    private readonly NativeResourceCoordinator _resources;
    private readonly Ticker _ticker;
    private readonly BlockValidator _validator;
    private readonly IBlockService _blocks;

    internal NaturalWaterSourceFactory(ISpecService specs, BlockObjectFactory factory, EntityRegistry entities,
        EntityService entityService, NaturalWaterSourceShore shore, NativeResourceCoordinator resources,
        Ticker ticker, TimberbornWaterCreditBoundary boundary, BlockValidator validator, IBlockService blocks)
    {
        _specs = specs; _factory = factory; _entities = entities; _entityService = entityService;
        _shore = shore; _resources = resources; _ticker = ticker; _validator = validator; _blocks = blocks;
        // This dependency provisions the same boundary before singleton collection, including restore PostLoad.
        _ = boundary ?? throw new ArgumentNullException(nameof(boundary));
    }

    internal TimberbornNaturalWaterSource Create(Vector3Int inputCoordinate, Vector3 shorelinePoint)
    {
        if (TimberbornQaCommandPolicy.FromProcessArguments(Environment.GetCommandLineArgs()) != TimberbornQaCommandAccess.Development)
            throw new InvalidOperationException("qa_mutations_disabled");
        return CreateOwnedIntake(_specs.GetSingleSpec<NaturalWaterSourceQaSpec>().Blueprint, inputCoordinate, shorelinePoint);
    }

    // Player response shares a native intake per column; ordinary construction can override its footprint.
    internal bool TryGetOrCreate(Vector3Int inputCoordinate, Vector3 shorelinePoint, out TimberbornNaturalWaterSource source)
    {
        source = null!;
        foreach (var entity in _entities.Entities)
            if (entity.GetComponent<TimberbornNaturalWaterSource>() is { } existing && existing.Coordinate == inputCoordinate)
            {
                if (!IsUsable(existing, shorelinePoint)) return false;
                source = existing;
                return true;
            }
        var blueprint = _specs.GetSingleSpec<NaturalWaterIntakeSpec>().Blueprint;
        if (!_shore.IsUsable(inputCoordinate, shorelinePoint) || _blocks.AnyObjectAt(inputCoordinate) ||
            !_validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), new Placement(inputCoordinate))) return false;
        source = CreateOwnedIntake(blueprint, inputCoordinate, shorelinePoint);
        return true;
    }

    private TimberbornNaturalWaterSource CreateOwnedIntake(Blueprint blueprint, Vector3Int inputCoordinate, Vector3 shorelinePoint)
    {
        _resources.ThrowIfSaveUnsafe();
        _ticker.FinishFullTick();
        _resources.ThrowIfSaveUnsafe();
        if (!_shore.IsUsable(inputCoordinate, shorelinePoint))
            throw new InvalidOperationException("No clean fixed water input beside the exact dry native shore.");
        var placement = new Placement(inputCoordinate);
        if (_blocks.AnyObjectAt(inputCoordinate) || !_validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), placement))
            throw new InvalidOperationException("Native intake placement is occupied or unsupported.");
        var setup = new EntitySetup.Builder(blueprint);
        Guid id = setup.Build().Id; // Native Build creates and retains this ID across its later factory call.
        if (_entities.GetEntity(id) is not null) throw new InvalidOperationException("Native source ID already exists.");
        try
        {
            var block = _factory.CreateFinished(setup, placement);
            var source = block.GetComponent<TimberbornNaturalWaterSource>();
            if (source.TryArmNewSource() && IsUsable(source, shorelinePoint)) return source;
            throw new InvalidOperationException("Native fixed source failed post-creation ownership/shore admission.");
        }
        catch (Exception failure)
        {
            // Native Instantiate registers before all initialization callbacks finish and has no rollback.
            // Only this new ID is eligible for native cleanup; preserve any cleanup failure as well.
            try
            {
                var partial = _entities.GetEntity(id);
                if (partial is not null && partial && !partial.Deleted) _entityService.Delete(partial);
            }
            catch (Exception cleanup) { throw new AggregateException("Native source creation and cleanup failed.", failure, cleanup); }
            throw;
        }
    }

    internal bool IsUsable(TimberbornNaturalWaterSource source, Vector3 shorelinePoint) =>
        IsAccessible(source, shorelinePoint) && (source.HasCleanBucketCredit || _shore.IsUsable(source.Coordinate, shorelinePoint));

    internal bool CanFill(TimberbornNaturalWaterSource source) => _shore.CanFill(source);

    internal bool IsAccessible(TimberbornNaturalWaterSource source, Vector3 shorelinePoint) =>
        source && source.Entity && source.Entity.Initialized && !source.Entity.Deleted &&
        ReferenceEquals(_entities.GetEntity(source.Entity.EntityId), source.Entity) &&
        ReferenceEquals(source.Entity.GetComponent<TimberbornNaturalWaterSource>(), source) &&
        (source.GetComponent<NaturalWaterSourceQaSpec>() is not null || source.GetComponent<NaturalWaterIntakeSpec>() is not null) && source.Ready &&
        source.Input.Coordinates == source.Coordinate && _shore.IsSafeAccess(source.Coordinate, shorelinePoint);
}
