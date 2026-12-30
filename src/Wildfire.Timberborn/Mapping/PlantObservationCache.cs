namespace Wildfire.Timberborn.Mapping;

// One per native plant binding. Both readers must still validate the binding
// in this walk. Only the game thread samples growth and death.
internal struct PlantObservationCache
{
    private TimberbornInitialMaterialBody? _standing;
    private TimberbornBodyInventoryDeclarations? _roles;
    private TimberbornRetainedBodyObservation? _last;

    internal TimberbornRetainedBodyObservation Observe(NativePlantState state, TimberbornBodyInventoryDeclarations roles)
    {
        _standing = null;
        _roles = null;
        return _last = state.Observe(roles, _last);
    }

    // A changed tree layer needs fresh material facts. Return no reading
    // for that body, even if a previous observation is still cached.
    internal TimberbornRetainedBodyObservation? ObserveStanding(TimberbornInitialMaterialBody body,
        TimberbornBodyInventoryDeclarations roles, float? growth, bool dead)
    {
        if (ReferenceEquals(_standing, body) && ReferenceEquals(_roles, roles) &&
            _last is { } prior && prior.InitialGrowthProgress == growth && prior.IsDead == dead)
            return prior;

        if (body.Shape is not (TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop)) return null;
        bool tree = body.Shape == TimberbornInitialBodyShape.Tree;
        if (tree && !body.MatchesFuelHeight(growth)) return null;
        var state = new NativePlantState(null, dead, tree, growth, FieldPlant: !tree, Empty: false, Harvested: false);
        _last = state.Observe(roles, _last);
        _standing = body;
        _roles = roles;
        return _last;
    }
}
