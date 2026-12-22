using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    // The debit and the pending simulator input share the same guarded dispatch.
    private void FlareOil(OilFlare flare)
    {
        var system = RequireFireSystem();
        foreach (var change in flare.Heat(system.RequireInitializedGrid()))
            system.RegisterChange(change, "tank_flare", shouldLog: false);
        _gpuIndirectRenderer?.FlashFlame(flare.Cell, fromTank: true);
    }

    internal void FlashCore(int cell)
    {
        if (!TryAllowExternalChange("unstable_core", 1)) return;
        RequireFireSystem().RegisterChange(ExplosionSmoke.UnstableCore(cell), "unstable_core");
        _gpuIndirectRenderer?.FlashFlame(cell, fromTank: false);
    }

    public void RegisterChange(FireSimChange change) => RegisterChange(change, "external");

    internal void RegisterChange(FireSimChange change, string source)
    {
        if (TryAllowExternalChange(source, 1)) RequireFireSystem().RegisterChange(change, source);
    }

    public int RegisterSustainedIgnitionChanges(IEnumerable<FireSimChange> changes, string source)
    {
        FireSimChange[] ignitionChanges = (changes ?? throw new ArgumentNullException(nameof(changes))).ToArray();
        if (!TryAllowExternalChange(source, ignitionChanges.Length))
        {
            return 0;
        }

        return RequireFireSystem().RegisterSustainedIgnitionChanges(ignitionChanges, source);
    }

    public void RegisterMappedCellChanges(IEnumerable<TimberbornCellSource> sources)
    {
        if (!TryAllowExternalChange("mapped_cell", null))
        {
            return;
        }

        RequireFireSystem().RegisterMappedCellChanges(sources);
    }

    internal bool TryAllowExternalChange(string source, int? count)
    {
        if (IsWildfireEnabled())
        {
            return true;
        }

        _logSink.Info(
            "wildfire_timberborn_external_change_skipped_disabled " +
            $"source={source} " +
            $"count={count?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"}");
        return false;
    }
}
