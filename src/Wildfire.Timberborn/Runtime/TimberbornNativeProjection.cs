using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private NativeProjection? _lastProjection;
    private object? DispatchCapture => (_guard as NativeResourceCoordinator)?.DispatchCapture;

    internal void BeginWorld() => _environment.TrackTerrain(true);

    internal void ReleaseWorld()
    {
        _lastProjection = null;
        _availableChecks = null;
        _environment.ReleaseWorld();
#if WILDFIRE_OBSERVE_CHANGES
        _changes.Dispose();
#endif
#if WILDFIRE_STREAM_PLANTS
        _stream.Dispose();
#endif
    }

    // Only FinishRead can return this projection to the cache. A change
    // before planning is a normal miss. One during planning must abort.
    private NativeProjection? TakeProjection(FireGrid grid)
    {
        var previous = _lastProjection;
        _lastProjection = null;
        return previous?.World.Grid == grid ? previous : null;
    }

    private NativeWorldRead ReadWorldDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds,
        PlantReadings? livePlants = null, TimberbornFloodContact? preview = null)
    {
        bool liveStep = livePlants is not null;
#if WILDFIRE_STEP_MESSAGES
        var trace = new NativeCaptureTrace(this, liveStep);
#else
        const NativeCaptureTrace? trace = null;
#endif
        var previous = TakeProjection(grid);
        var scope = liveStep ? DispatchCapture : null;
        var prefix = scope is not null && previous is not null && livePlants is not null
            ? new CheckedBodies(this, previous, livePlants) : null;
#if WILDFIRE_STREAM_PLANTS
        _stream.Begin();
#endif
        int refreshed = 0;
        BodyRead ReadBodies()
        {
            trace?.BeginBodyCheck();
            BodyRead? result = previous is null ? null
                : RefreshProjection(previous, historicalIds, prefix, out refreshed);
            result ??= CaptureBodies(grid, historicalIds, prefix);
            trace?.EndBodyCheck();
            return result;
        }

        BodyRead? bodies = null;
        var environment = liveStep
            ? _environment.CaptureAlongside(grid, prefix is null ? null : () => bodies = ReadBodies(), preview)
            : _environment.CaptureFullTerrain(grid);
        bodies ??= ReadBodies();
        trace?.EndEnvironment();

        // Only admitted owners can authorize the short final check. Reading
        // an excluded remnant (even twice) says nothing about those owners.
        var match = bodies switch
        {
            NativeProjection => ProjectionMatch.Reused,
            CapturedBodies { Reusable: true, MatchedCount: > 0 } when previous is not null => ProjectionMatch.Mixed,
            _ => ProjectionMatch.None
        };
        var current = bodies is CapturedBodies rebuilt && match == ProjectionMatch.Mixed && prefix is not null
            ? prefix.ProjectRebuild(rebuilt, environment)
            : bodies.Project(environment);
        trace?.EndCapture(current, prefix, bodies, refreshed);
#if WILDFIRE_VERIFY_PROJECTION
        if ((match != ProjectionMatch.None || prefix?.Retained > 0) &&
            !current.World.SameReadings(CaptureBodies(grid, historicalIds.ToArray()).Project(environment).World))
            throw new InvalidOperationException("Reused native projection differs from a full capture.");
#endif
        return new(current, match, prefix, trace, scope);
    }

    // Both paths finish with this tick's environment, after the field worker joins.
    private abstract record BodyRead
    {
        internal abstract NativeProjection Project(TimberbornInitialEnvironmentCapture environment);
    }

    private enum ProjectionMatch { None, Mixed, Reused }

    private readonly record struct NativeWorldRead(NativeProjection Projection, ProjectionMatch Match,
        CheckedBodies? Walk, NativeCaptureTrace? Trace, object? Scope)
    {
        internal TimberbornInitialWorldCapture World => Projection.World;
        internal bool CanFinishPurePlan => Scope is not null && Match != ProjectionMatch.None;
        internal bool Mixed => Match == ProjectionMatch.Mixed;
    }

    // A read is reusable only after every check succeeds. Historical owners
    // can change even when the current member list and all bodies still match.
    private void FinishRead(NativeWorldRead read, TimberbornOwnedLifecycleObservation? lifecycle, bool pure)
    {
        // A full reread can publish a projection too. Check the original
        // dispatch before touching its field buffers or the reuse cache.
        if (read.Scope is { } scope && !ReferenceEquals(scope, DispatchCapture))
            throw new InvalidOperationException("Native dispatch capture ended.");

        bool audit = !pure;
#if WILDFIRE_VERIFY_PROJECTION
        audit = true;
#endif
        var environment = read.World.Environment;
        var current = read.Projection;
        read.Trace?.BeginVerification();
        if (pure) _environment.VerifyCachedTerrain(environment);
        if (audit) _environment.RequireUnchanged(environment);
        _environment.ReleaseRead(environment);
        read.Trace?.EndTerrainCheck();

        int confirmed = pure ? VerifyPlanOwners(read) : 0;
        if (audit && !AuditProjection(current))
            throw new InvalidOperationException("Full native audit failed after material planning.");
        read.Trace?.Publish(pure, read.Mixed, audit, confirmed);

        if (lifecycle is not null)
        {
            if (audit)
            {
                var liveness = new TimberbornOwnedBodyLiveness(_entities);
                lifecycle.RequireLifecycleUnchanged(ReadRetainedState, liveness.ObservePresence);
            }
            _environment.RequireSettled(read.World.Grid);
        }

        PublishProjection(current, read.Scope);
    }

    private int VerifyPlanOwners(NativeWorldRead read)
    {
        int confirmed = 0;
        bool unchanged = read.Match switch
        {
            ProjectionMatch.Reused => read.Walk?.HarvestsUnchanged() == true && SameMembers(read.Projection),
            ProjectionMatch.Mixed => VerifyMixedCapture(read.Projection, read.Walk, out confirmed),
            _ => false
        };
        if (!unchanged) throw new InvalidOperationException("Native membership or body facts changed during material planning.");
        return confirmed;
    }

    private void PublishProjection(NativeProjection current, object? scope)
    {
#if WILDFIRE_STREAM_PLANTS
        if (current.Reusable && scope is not null)
            _stream.Accept(current.Bodies);
        else _stream.Dispose();
#endif
        if (!current.Reusable) return;
        // The stream and membership probe have both finished with the old checks.
        current.CheckBuffer.Publish(current.Bodies, scope);
        _lastProjection = current;
    }

    private sealed record NativeProjection(TimberbornInitialWorldCapture World, NativeListSnapshot<EntityComponent> Entities,
        NativeAdmissionHistory History, OtherEntityChecks OtherEntities, BodyCheck[] Bodies, NativeBodyOrder Order, bool Reusable) : BodyRead
    {
        internal override NativeProjection Project(TimberbornInitialEnvironmentCapture environment) =>
            this with { World = World.WithEnvironment(environment) };

        internal int[] ReadOrder => Order.ReadOrder;
        // Facts-only refreshes keep the owner order. A new membership or
        // world release retires its presence plan and verified history together.
        internal TimberbornOwnedLifecycleObservation.VerifiedPresence Presence { get; } = new();
        internal NativeCheckBuffer<BodyCheck> CheckBuffer { get; } = new();
        internal NativeRegistryRevision CheckedRegistry { get; set; }
        private (bool[] Managed, BindingMatch[] Live)? _bindingRows;

        // The guarded capture takes this projection out of circulation until
        // both readers have joined and the plan is validated. A facts-only
        // refresh keeps the same slots. A membership rebuild gets new rows.
        internal BindingChecks BeginBindings(NativeRegistryRevision registry,
            TimberbornInventoryDeclarationCapture? retainedDeclarations)
        {
            var (managed, live) = _bindingRows ??= (new bool[Bodies.Length], new BindingMatch[Bodies.Length]);
            // A native prefix can leave holes anywhere in Guid order.
            Array.Clear(managed, 0, managed.Length);
            Array.Clear(live, 0, live.Length);
            return new(managed, live, registry, retainedDeclarations);
        }
    }

    // Keep the identity proof inline on each material owner. Only the exceptional
    // entries outside Bodies need a separate validation callback.
    private readonly record struct BlockIdentity(EntityComponent Entity, BlockObject Block, Guid Id,
        TimberbornInitialCaptureExclusion? Reason, NaturalWaterIntakeSpec? Intake)
    {
        // No admission history is consulted for an ordinary finished body. Reuse
        // its classification only within the same synchronous native read.
        internal bool Ordinary => Reason is null && Intake is null;
        internal bool Finished => Entity.Initialized && !Entity.Deleted && Entity &&
            Block.Positioned && !Block.IsPreview && Block.IsFinished;

        internal bool StillBound(EntityComponent entity) =>
            Ordinary && ReferenceEquals(entity, Entity) && Finished && SameOwner() &&
            entity.GetComponent<NaturalWaterIntakeSpec>() is null;

        internal bool Registered(EntityRegistry registry) =>
            ReferenceEquals(registry.GetEntity(Id), Entity) && SameOwner();

        internal bool SameOwner() => Entity.EntityId == Id &&
            Entity.TryGetComponent<BlockObject>(out var current) && ReferenceEquals(current, Block) &&
            ReferenceEquals(Block.GetComponent<EntityComponent>(), Entity);

        internal bool Matches(EntityRegistry registry) => Matches(registry, out _);

        internal bool Matches(EntityRegistry registry, out string? specId,
            CheckedBodies? prefix = null, string? savedName = null)
        {
            specId = null;
            return Registered(registry) &&
                Exclusion(Entity, Block, out specId, prefix?.ConfirmName(this, savedName)) == Reason &&
                ReferenceEquals(Entity.GetComponent<NaturalWaterIntakeSpec>(), Intake);
        }
    }

    private sealed record BodyCheck(BlockIdentity Identity, CapturedNativeBody Facts, bool UnownedRemnant, bool MatchedAtCapture)
    {
        internal static int CompareId(BodyCheck a, BodyCheck b) => a.Identity.Id.CompareTo(b.Identity.Id);

        // Read this large struct in place during both binding walks.
        public readonly BlockIdentity Identity = Identity;
        public CapturedNativeBody Facts { get; } = Facts;

        // Replacing facts after a serial read must also capture the newly verified owner.
        internal BodyCheck WithVerifiedFacts(CapturedNativeBody facts) =>
            new(Identity, facts, UnownedRemnant, MatchedAtCapture);

        internal NativeComponentOwner OwnerCache { get; } = Identity.Intake is null && Facts.Candidate != BindingMatch.None
            ? NativeComponentOwner.AtAdmission(Identity.Entity, Identity.Block) : default;

        // Both captured IDs are immutable. Workers still check the live ID on every visit.
        internal BindingMatch Candidate { get; } =
            Identity.Intake is null && Identity.Id == Facts.Body.EntityId
                ? AdmittedBinding(Facts.Candidate, Identity.Reason, UnownedRemnant) : BindingMatch.None;

        internal EntityComponent Entity => Identity.Entity;
        internal BlockObject Block => Identity.Block;
        internal TimberbornInitialCaptureExclusion? Reason => Identity.Reason;
    }

    // A final audit must read every identity and body again. Even a valid
    // stock or growth refresh would change the inputs of the staged plan.
    private bool AuditProjection(NativeProjection current)
    {
        if (!SameMembers(current) || !current.OtherEntities.Matches()) return false;
        foreach (int index in current.ReadOrder)
            if (!MatchesLiveBody(current.Bodies[index])) return false;
        return SameMembers(current);
    }

    private bool MatchesLiveBody(BodyCheck body) =>
        body.Identity.Matches(_entities, out var specId) &&
        MatchesBody(body.Entity, body.Block, body.Facts, specId);

    private bool VerifyMixedCapture(NativeProjection current, CheckedBodies? walk, out int confirmed)
    {
        confirmed = 0;
        if (!SameMembers(current) || !current.OtherEntities.Matches()) return false;
        // The sealed planner only reads the captured facts. As on a wholly
        // matched walk, an unchanged member list preserves the bindings resolved
        // in this scope. A facts-only cache hit still needs the registry check.
        foreach (int index in current.ReadOrder)
        {
            var body = current.Bodies[index];
            var identity = body.Identity;
            if (body.MatchedAtCapture && identity.Ordinary)
            {
                if (walk?.Resolved(current, index) != true && !identity.StillBound(_entities.GetEntity(identity.Id))) return false;
                confirmed++;
                continue;
            }
            // Only alignment confirmed by CheckForRebuild proves this old stump
            // passed admission against the current history. New cuts and misses
            // still go through the complete serial reader.
            if (body.MatchedAtCapture && body.Candidate == BindingMatch.HarvestedTree &&
                walk?.Resolved(current, index) == true && MatchesReadmittedStump(body))
            {
                confirmed++;
                continue;
            }
            if (!MatchesLiveBody(body)) return false;
        }
        return SameMembers(current);
    }

    // Only guarded walks can use a subscription. Independent captures and
    // verification still call MatchesBody directly. Growth remains live.
    private bool MatchesRetainedBody(BodyCheck check, int index, string? specId, bool rechecking)
    {
#if WILDFIRE_STREAM_PLANTS
        if (_stream.TryReuse(check, index, specId, rechecking) && MatchesTreeHeight(check.Entity, check.Facts))
        {
#if WILDFIRE_VERIFY_PROJECTION
            if (!MatchesBody(check.Entity, check.Block, check.Facts, specId))
                throw new InvalidOperationException("Streamed plant differs from live yield, inventory or component readings.");
#endif
            return true;
        }
#endif
        return MatchesBody(check.Entity, check.Block, check.Facts, specId);
    }

    // Only the initial walk can replace readings. A missed check leaves
    // the verified prefix available for a full capture in this same scope.
    private NativeProjection? RefreshProjection(NativeProjection projection, IReadOnlyList<Guid> historicalIds,
        CheckedBodies? prefix, out int refreshed)
    {
        refreshed = 0;
        // A change in ownership or an excluded entity can force admission even
        // when the list is unchanged. Recheck surviving bindings on every such
        // rebuild. CaptureBodies still decides membership against fresh history.
        if (!projection.History.Matches(historicalIds) || !SameMembers(projection) || !projection.OtherEntities.Matches())
        {
            prefix?.CheckBeforeRebuild();
            return null;
        }

        var bindings = prefix?.CheckCurrent();
        var bodies = projection.Bodies;
        List<TimberbornInitialWorldCapture.BodyRefresh>? changes = null;
        // The walk counts native positions. Facts and declarations use Guid slots.
        int position = 0;
        for (; position < projection.ReadOrder.Length; position++)
        {
            int slot = projection.ReadOrder[position];
            var match = bindings?.Accepted(slot) ?? BindingMatch.None;
            if (prefix?.TryRetain(slot, match) == true) continue;

            var prior = bodies[slot];
            var current = ReadCurrentBody(prior, slot, projection.World.Grid, prefix);
            if (current is null) break;
            if (!ReferenceEquals(current, prior))
            {
                if (changes is null)
                {
                    bodies = projection.CheckBuffer.CopyForRefresh(bodies);
                    changes = new();
                }
                bodies[slot] = current;
                changes.Add(new(slot, current.Facts.Body, current.Facts.Declarations));
            }
            prefix?.ReadPlant(slot, current, BindingMatch.None);
        }
        if (!SameMembers(projection))
        {
            // Fresh facts remain candidates, but recheck every owner.
            prefix?.RetainForRebuild(bodies, 0, null);
            return null;
        }
        if (position == bodies.Length)
        {
            // A refresh replaces facts only, never identities.
            if (bindings is not null) projection.CheckedRegistry = bindings.Registry;
            if (changes is null) return projection;
            if (changes.Count > 1) changes.Sort(static (a, b) => a.Index.CompareTo(b.Index));
            if (projection.World.RefreshBodies(changes) is { } world)
            {
                refreshed = changes.Count;
                return projection with { World = world, Bodies = bodies };
            }
        }

        // Either a body failed mid-walk or the complete set changed layout.
        prefix?.RetainForRebuild(bodies, position, bindings);
        return null;
    }

    private BodyCheck? ReadCurrentBody(BodyCheck check, int slot, FireGrid grid, CheckedBodies? prefix)
    {
        if (!check.Identity.Matches(_entities, out var specId, prefix, check.Facts.Body.SpecId))
            return prefix?.ReadHarvest(check);
        if (prefix is null ? MatchesBody(check.Entity, check.Block, check.Facts, specId)
            : MatchesRetainedBody(check, slot, specId, rechecking: false)) return check;

        // A changed unowned remnant must repeat stock admission. Its last
        // pickup can remove the body from the admitted set.
        var block = check.Block;
        if (check.UnownedRemnant || !check.Facts.Geometry.Matches(block.Blocks, block.Placement, grid)) return null;
        var facts = CaptureBodyFacts(check.Entity, block, grid, out _, specId);
        if (!check.Identity.Matches(_entities) || !MatchesBody(check.Entity, block, facts)) return null;
        return check.WithVerifiedFacts(facts);
    }

    private bool SameMembers(NativeProjection projection) => projection.Entities.Matches(_entities.Entities);
}
