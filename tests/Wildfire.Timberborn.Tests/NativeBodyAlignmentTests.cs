using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeBodyAlignmentTests
{
    private sealed record Owner(int Id);

    [Fact]
    public void OnlyConfirmedReferencesSurviveHarvestInsertionAndAnInterleavedNonBlock()
    {
        Owner[] rows = [new(3), new(4), new(1), new(2)];
        var alignment = new NativeBodyAlignment([2, 3, 0, 1]);
        int Find(int position, Owner entity) => alignment.Find(position, rows, entity, static x => x);

        Assert.Equal(-1, Find(0, new(1))); // Same ID, different entity.
        Assert.Equal(-1, Find(0, new(5))); // A passing beaver occupies no body slot.
        Assert.Equal(3, Find(0, rows[3])); // The first owner retired.
        Assert.Equal(-1, alignment.ConfirmedSlot(0));
        alignment.Confirm(0, 3);
        Assert.Equal(-1, Find(1, new(6))); // New crop goes through admission.
        Assert.Equal(0, Find(2, rows[0]));
        alignment.Confirm(2, 0);
        Assert.Equal(1, Find(3, rows[1])); // Live recheck rejects this owner.
        Assert.Equal(new[] { 3, -1, 0, -1, -1 }, Enumerable.Range(0, 5).Select(alignment.ConfirmedSlot));
    }

    [Fact]
    public void LargeChangesCanMissButNeverSubstituteAnotherOwner()
    {
        var rows = Enumerable.Range(0, 20).Select(i => new Owner(i)).ToArray();
        var order = Enumerable.Range(0, rows.Length).Reverse().ToArray();
        var alignment = new NativeBodyAlignment(order);
        int Find(int position, Owner entity) => alignment.Find(position, rows, entity, static x => x);
        Assert.Equal(-1, Find(0, rows[0]));
        Assert.Equal(2, Find(17, rows[2]));
        Assert.Equal(0, Find(18, rows[0]));
        Assert.Equal(-1, Find(20, rows[1]));
        Assert.Equal(-1, alignment.ConfirmedSlot(18));
    }
}
