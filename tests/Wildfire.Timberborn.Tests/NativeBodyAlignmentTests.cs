using Timberborn.Common;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeBodyAlignmentTests
{
    private sealed record Owner(int Id);

    [Fact]
    public void SharedMembersCountOnlyConsecutiveOwnersInNativeOrder()
    {
        Owner[] bodies = [new(1), new(2), new(3)];
        int[] order = [2, 0, 1];
        Owner[] members = [new(3), bodies[2], new(1), bodies[0], bodies[1], new(4)];
        int Count(int length) => NativeBodyAlignment.CountLeadingBodies(
            members.AsSpan(0, length), order, bodies, static body => body);

        Assert.Equal(new[] { 0, 0, 1, 1, 2, 3, 3 }, Enumerable.Range(0, 7).Select(Count));
        // A replacement in a non-body slot ends the shared registry prefix too.
        var snapshot = new NativeListSnapshot<Owner>(members.ToList().AsReadOnlyList());
        var current = members.ToList();
        current[2] = new Owner(1);
        Assert.Equal(1, Count(snapshot.CommonPrefixLength(current.AsReadOnlyList())));

        // A different entity with the same ID cannot resume the sequence.
        members[3] = new Owner(1);
        Assert.Equal(1, Count(members.Length));
        Assert.Equal(0, NativeBodyAlignment.CountLeadingBodies(
            members.AsSpan(), [], Array.Empty<Owner>(), static body => body));
    }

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
