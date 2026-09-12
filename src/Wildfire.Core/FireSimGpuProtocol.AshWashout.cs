namespace Wildfire.Core;

public static partial class FireSimGpuProtocol
{
    public const uint WashOutAshMask = 1u << 14;

    private static void ValidateWashout(FireSimChange change)
    {
        if (!change.WashOutAsh.HasValue) return;
        if (change.WashOutAsh.Value > 3)
            throw new ArgumentOutOfRangeException(nameof(change), "Ash washout request must be between zero and three.");
        if (change with { WashOutAsh = null } != new FireSimChange(change.CellIndex))
            throw new ArgumentException("Ash washout cannot share a command with another mutation.", nameof(change));
    }

    public static FireSimAshWashoutReceipt DecodeWashoutReceipt(FireSimGpuChange applied, FireSimAshWashoutInput input)
    {
        var expected = EncodeChange(new FireSimChange(input.CellIndex, WashOutAsh: input.Requested));
        byte removed = (byte)((applied.AddFields >> CollectionRemovedShift) & 3u);
        if ((applied.AddFields & CollectionReceiptValidMask) == 0 || applied.CellIndex != expected.CellIndex ||
            applied.SetMask != expected.SetMask || applied.SetValues > 7 ||
            (applied.AddFields & ~CollectionReceiptMask) != expected.AddFields || removed > input.Requested)
            throw new InvalidOperationException("Missing or invalid GPU ash washout receipt.");
        return new(input.CellIndex, input.Requested, removed, (byte)applied.SetValues);
    }
}
