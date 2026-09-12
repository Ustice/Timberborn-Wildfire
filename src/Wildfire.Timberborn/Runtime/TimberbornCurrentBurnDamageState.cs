namespace Wildfire.Timberborn.Runtime;

/// <summary>Infrastructure observes the session's current canonical service after membership publication.</summary>
internal sealed class TimberbornCurrentBurnDamageState : ITimberbornBurnDamageTargetStateProvider
{
    private readonly Func<TimberbornBurnDamageService> _current;
    internal TimberbornCurrentBurnDamageState(Func<TimberbornBurnDamageService> current) => _current = current;
    public bool TryGetStateForCell(int cellIndex, out TimberbornBurnDamageTargetState state)
        => _current().TryGetStateForCell(cellIndex, out state);
    public bool TryGetState(TimberbornBurnDamageTargetKey targetKey, out TimberbornBurnDamageTargetState state)
        => _current().TryGetState(targetKey, out state);
    public bool TryGetAppliedEvent(TimberbornBurnDamageTargetKey targetKey, out TimberbornBurnDamageAppliedEvent appliedEvent)
        => _current().TryGetAppliedEvent(targetKey, out appliedEvent);
}
