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
    private readonly TimberbornWaterCreditBoundary _boundary;
    private readonly BlockValidator _validator;
    private readonly IBlockService _blocks;

    internal NaturalWaterSourceFactory(ISpecService specs, BlockObjectFactory factory, EntityRegistry entities,
        EntityService entityService, NaturalWaterSourceShore shore, NativeResourceCoordinator resources,
        Ticker ticker, TimberbornWaterCreditBoundary boundary, BlockValidator validator, IBlockService blocks)
    {
        _specs = specs; _factory = factory; _entities = entities; _entityService = entityService;
        _shore = shore; _resources = resources; _ticker = ticker; _validator = validator; _blocks = blocks;
        _boundary = boundary ?? throw new ArgumentNullException(nameof(boundary));
    }

    internal TimberbornNaturalWaterSource Create(Vector3Int inputCoordinate, Vector3 shorelinePoint)
    {
        if (TimberbornQaCommandPolicy.FromProcessArguments(Environment.GetCommandLineArgs()) != TimberbornQaCommandAccess.Development)
            throw new InvalidOperationException("qa_mutations_disabled");
        return CreateOwnedIntake(_specs.GetSingleSpec<NaturalWaterSourceQaSpec>().Blueprint, inputCoordinate, shorelinePoint);
    }

    private Blueprint IntakeBlueprint => _specs.GetSingleSpec<NaturalWaterIntakeSpec>().Blueprint;

    internal bool CanUseBank(Vector3Int input, Vector3 bank) => CheckSite(input, bank, out _);

    // An existing intake occupies its own tile. A refused owner still
    // blocks replacement until the game removes it.
    private bool CheckSite(Vector3Int input, Vector3 bank, out TimberbornNaturalWaterSource? existing)
    {
        existing = _boundary.IntakeAt(input);
        if (existing is not null) return IsUsable(existing, bank);
        return !_blocks.AnyObjectAt(input) && _shore.IsUsable(input, bank) &&
            _validator.BlocksValid(IntakeBlueprint.Specs.OfType<BlockObjectSpec>().Single(), new Placement(input));
    }

    internal bool TryGetOrCreate(Vector3Int inputCoordinate, Vector3 shorelinePoint, out TimberbornNaturalWaterSource source)
    {
        source = null!;
        if (!CheckSite(inputCoordinate, shorelinePoint, out var existing)) return false;
        source = existing ?? CreateOwnedIntake(IntakeBlueprint, inputCoordinate, shorelinePoint);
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
