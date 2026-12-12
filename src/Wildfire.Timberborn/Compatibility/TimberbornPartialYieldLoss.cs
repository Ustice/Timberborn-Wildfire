using Timberborn.Goods;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Compatibility;

internal enum TimberbornPartialYieldLossStatus
{
    Applied, NotLive, DeferredReserved, DeferredInactive, NoYield, DepletionRequired, Unavailable,
}
internal readonly record struct TimberbornPartialYieldLossResult(TimberbornPartialYieldLossStatus Status, int Removed = 0);

/// <summary>
/// Reviewed positive-partial loss of authoritative native yield. Caller owns exact entity/family validation
/// and the existing outer resource guard. Never raises the native harvest event or changes future yield.
/// </summary>
internal static class TimberbornPartialYieldLoss
{
    internal static void Verify() => _ = TimberbornYieldContract.Instance;

    internal static Yielder SelectNamed(IEnumerable<Yielder> yielders, string componentName)
    {
        var matches = yielders.Where(value => value.ComponentName == componentName).ToArray();
        if (matches.Length != 1)
            throw new InvalidOperationException("Native resource must resolve one exact named yielder.");
        return matches[0];
    }

    internal static TimberbornPartialYieldLossResult Apply(Yielder yielder, string expectedComponentName,
        string expectedGoodId, int requested)
    {
        if (yielder is null) throw new ArgumentNullException(nameof(yielder));
        if (requested <= 0) throw new ArgumentOutOfRangeException(nameof(requested));
        var contract = TimberbornYieldContract.Instance;
        if (string.IsNullOrEmpty(expectedComponentName) || yielder.ComponentName != expectedComponentName)
            throw new InvalidOperationException("Native yield component name does not match the selected resource.");
        var before = contract.Current(yielder);
        if (string.IsNullOrEmpty(expectedGoodId) || before.GoodId != expectedGoodId || before.Amount < 0)
            throw new InvalidOperationException("Native yield quantity does not match the selected resource.");
        if (yielder.Reservable is null) return new(TimberbornPartialYieldLossStatus.Unavailable);
        if (yielder.Reservable.Reserved) return new(TimberbornPartialYieldLossStatus.DeferredReserved);
        if (!yielder.Enabled) return new(TimberbornPartialYieldLossStatus.DeferredInactive);
        if (before.Amount == 0) return new(TimberbornPartialYieldLossStatus.NoYield);
        if (requested >= before.Amount) return new(TimberbornPartialYieldLossStatus.DepletionRequired);

        // There are no callbacks between admission and this one native field assignment. _initialYield,
        // growth, native stacks and reservations retain their own state. Zero needs a separate lifecycle.
        var after = new GoodAmount(before.GoodId, before.Amount - requested);
        contract.Quantity.SetValue(yielder, after);
        var observed = contract.Current(yielder);
        if (observed.GoodId != after.GoodId || observed.Amount != after.Amount)
            throw new InvalidOperationException("Native partial yield write did not produce its exact receipt.");
        return new(TimberbornPartialYieldLossStatus.Applied, requested);
    }

    internal static void RequireFingerprint(string assembly, string expected, string actual)
    {
        if (actual != expected)
            throw new InvalidOperationException($"Native partial yield loss is not reviewed for {assembly} ({actual}).");
    }
}
