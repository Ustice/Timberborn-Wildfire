using Timberborn.Common;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeBodyAlignmentTests
{
    private sealed record Owner(int Id);

    [Fact]
    public void OnlyTheSameReferencesJoinBothReadersAfterMembershipChanges()
    {
        Owner[] bodies = [new(1), new(2), new(3), new(4), new(5)];
        int[] order = [2, 0, 1, 4, 3];
        int[] Slots(params Owner[] entities) => NativeBodyAlignment.SharedSlots(
            entities.ToList().AsReadOnlyList(), order, bodies, static body => body).ToArray();

        Assert.Empty(Slots());
        Assert.Equal(order, Slots(new(7), bodies[2], new(2), bodies[0], bodies[1], bodies[4], bodies[3]));
        // A missing first owner, new non-block and equal-ID replacement
        // must not exclude later owners or accidentally select the old one.
        Assert.Equal(new[] { 0, 4, 3 }, Slots(bodies[0], new(7), new(2), bodies[4], bodies[3]));
        Assert.Equal(new[] { 2, 1, 3 }, Slots(bodies[2], bodies[2], bodies[1], bodies[0], bodies[3]));
        Assert.Empty(Slots(new(3), new(1), new(2), new(5), new(4)));
        Assert.Equal(new[] { 2, 0, 1, 4, 3 }, order);
    }

    [Fact]
    public void ReorderedListsNeverPutASlotInBothWorkerRanges()
    {
        var random = new Random(97);
        var rows = Enumerable.Range(0, 64).Select(i => new Owner(i)).ToArray();
        for (int attempt = 0; attempt < 100; attempt++)
        {
            var order = Enumerable.Range(0, rows.Length).OrderBy(_ => random.Next()).ToArray();
            var original = order.ToArray();
            var current = order.Select(i => rows[i]).ToList();
            for (int n = 0; n < 24; n++)
            {
                int i = random.Next(current.Count);
                var entity = current[i];
                current.RemoveAt(i);
                if (n % 3 == 0) continue;
                current.Insert(random.Next(current.Count), n % 3 == 1 ? entity : entity with { });
            }
            var shared = NativeBodyAlignment.SharedSlots(current.AsReadOnlyList(), order, rows, static row => row);
            int prior = -1, live = -1;
            foreach (int slot in shared.Span)
            {
                int nextPrior = Array.IndexOf(original, slot);
                int nextLive = current.FindIndex(row => ReferenceEquals(row, rows[slot]));
                Assert.True(nextPrior > prior && nextLive > live);
                (prior, live) = (nextPrior, nextLive);
            }
            Assert.Equal(original, order);
        }
    }

    [Fact]
    public void EarlyHarvestLeavesTheRestOfALargeColonyAvailableForChecks()
    {
        var bodies = Enumerable.Range(0, 4100).Select(i => new Owner(i)).ToArray();
        var order = Enumerable.Range(0, bodies.Length).Reverse().ToArray();
        var members = order.Select(i => bodies[i]).ToList();
        members.RemoveAt(1);
        members.Insert(37, new Owner(10000));
        members[1800] = members[1800] with { };
        var slots = NativeBodyAlignment.SharedSlots(members.AsReadOnlyList(), order, bodies, static row => row);
        Assert.Equal(order.Where((_, i) => i != 1 && i != 1800), slots.ToArray());

        // The bounded lookahead can miss a long run of departures.
        // Those owners must stay on the serial admission path.
        Assert.Empty(NativeBodyAlignment.SharedSlots(members.Skip(10).ToList().AsReadOnlyList(),
            order, bodies, static row => row).ToArray());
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
