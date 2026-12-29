namespace Wildfire.Timberborn.Mapping;

// One per native plant binding. Only the settled game thread can stage a
// reading. The caller still needs a successful check of all the other plant
// facts and a matching reading from this walk before publishing this observation.
internal struct PlantObservationCache
{
    private TimberbornInitialMaterialBody? _standingTree;
    private TimberbornBodyInventoryDeclarations? _roles;
    internal TimberbornRetainedBodyObservation? Current { get; private set; }

    internal TimberbornRetainedBodyObservation Observe(NativePlantState state, TimberbornBodyInventoryDeclarations roles)
    {
        _standingTree = null;
        _roles = null;
        return Current = state.Observe(roles, Current);
    }

    internal void ObserveStandingCrop(TimberbornBodyInventoryDeclarations roles, float? growth, bool dead) =>
        Observe(new(null, dead, Tree: false, growth, FieldPlant: true, Empty: false, Harvested: false), roles);

    internal bool TryObserveStandingTree(TimberbornInitialMaterialBody tree, TimberbornBodyInventoryDeclarations roles,
        float? growth, bool dead)
    {
        // Identical growth on the very same immutable body already passed
        // the layer check. Even a change within one layer needs new progress.
        if (ReferenceEquals(_standingTree, tree) && ReferenceEquals(_roles, roles) &&
            Current is { } prior && prior.InitialGrowthProgress == growth && prior.IsDead == dead)
            return true;

        if (!tree.MatchesFuelHeight(growth)) return false;
        var state = new NativePlantState(null, dead, Tree: true, growth,
            FieldPlant: false, Empty: false, Harvested: false);
        Current = state.Observe(roles, Current);
        _standingTree = tree;
        _roles = roles;
        return true;
    }
}
