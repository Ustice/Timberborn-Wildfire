namespace Wildfire.Core.Tests;

public sealed class FireSimSnapshotValidationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackedEnumDomainMatchesDeclaredSchemaForActiveAndArchivedMaterial(bool archived)
    {
        var source = Valid();
        for (int material = 0; material <= byte.MaxValue; material++)
        for (int contamination = 0; contamination < 8; contamination++)
        {
            uint companion = (uint)material | (uint)contamination << 22;
            var candidate = archived
                ? source with { MaterialAuthority = source.MaterialAuthority with
                    { Archives = [source.MaterialAuthority.Archives[0] with { Companion = companion }] } }
                : source with { CompanionFields = [companion, 0] };
            bool declared = Enum.IsDefined(typeof(WildfireMaterialClass), (byte)material) &&
                Enum.IsDefined(typeof(WildfireContaminationBehavior), (byte)contamination);
            if (declared) FireSimSnapshotValidation.ValidateAndClone(candidate);
            else Assert.Throws<ArgumentException>(() => FireSimSnapshotValidation.ValidateAndClone(candidate));
        }
    }

    [Fact]
    public void CompleteSnapshotCloneSeparatesAllMutableArraysAndKeepsOrderedPendingInputs()
    {
        var input = Valid();
        var copy = FireSimSnapshotValidation.ValidateAndClone(input);
        input.Cells[0] = 15; input.TargetIds[0] = 88; input.MaterialAuthority.KnownSlots[0] = new(99, 99);
        input.MaterialAuthority.Archives[0] = input.MaterialAuthority.Archives[0] with { PackedCell = 15 };
        input.PendingChanges[0] = new(0, AddHeat: 9);
        Assert.Equal((ushort)0, copy.Cells[0]);
        Assert.Equal(2u, copy.TargetIds[0]);
        Assert.Equal(new FireSimMaterialIdentity(1, 11), copy.MaterialAuthority.KnownSlots[0]);
        Assert.Equal(0u, copy.MaterialAuthority.Archives[0].PackedCell);
        Assert.Equal(new FireSimChange[] { new(0, AddWater: 1), new(0, SetWater: 0) }, copy.PendingChanges);
    }

    [Fact]
    public void ReorderedAuthorityStillChecksEveryArchivedWord()
    {
        var snapshot = Valid();
        var authority = snapshot.MaterialAuthority;
        var second = authority.Archives[0] with { Identity = new(3, 31), SourceCellIndex = 1 };
        var original = snapshot with { MaterialAuthority = authority with
        {
            KnownSlots = [.. authority.KnownSlots, second.Identity], Archives = [.. authority.Archives, second]
        } };
        var reordered = FireSimSnapshotValidation.ValidateAndClone(original);
        Array.Reverse(reordered.MaterialAuthority.KnownSlots);
        Array.Reverse(reordered.MaterialAuthority.Archives);
        FireSimSnapshotInspection.RequireUnchanged(original, reordered);
        reordered.MaterialAuthority.Archives[0] = second with { PackedCell = 7 };
        Assert.Throws<ArgumentException>(() => FireSimSnapshotInspection.RequireUnchanged(original, reordered));
    }

    [Fact]
    public void UniformMaterialStillChecksEachOwnerTransportAndCompanionWord()
    {
        const int n = 513;
        var snapshot = Valid() with
        {
            Grid = new(n, 1, 1), Cells = new ushort[n], TransportFields = new uint[n],
            CompanionFields = Enumerable.Repeat(1u, n).ToArray(), TargetIds = new uint[n], SlotIds = new uint[n]
        };
        snapshot.TargetIds[0] = 2;
        snapshot.SlotIds[0] = 21;
        FireSimSnapshotValidation.ValidateAndClone(snapshot);
        foreach (var (plane, bit) in new[] { (snapshot.CompanionFields, 1u << 31), (snapshot.TransportFields, 1u << 16),
            (snapshot.TargetIds, 1u), (snapshot.SlotIds, 1u) })
        foreach (int index in new[] { 1, 256, n - 1 })
        {
            plane[index] ^= bit;
            Assert.Throws<ArgumentException>(() => FireSimSnapshotValidation.ValidateAndClone(snapshot));
            plane[index] ^= bit;
        }
    }

    [Fact]
    public void MalformedGraphsRejectBeforeAnyRestoreCanConstructBuffers()
    {
        var value = Valid();
        var a = value.MaterialAuthority;
        var malformed = new[]
        {
            value with { Version = 99 }, value with { Grid = new(int.MaxValue, 2, 1) },
            value with { SlotIds = [] }, value with { SlotIds = [0, 0] },
            value with { TargetIds = [2, 2], SlotIds = [21, 21] },
            value with { CompanionFields = [0xf0000000u, 0] }, value with { CompanionFields = [255, 0] },
            value with { TransportFields = [0x10000, 0] },
            value with { MaterialAuthority = a with { KnownSlots = [new(2, 21)] } },
            value with { MaterialAuthority = a with { KnownSlots = [new(1, 11), new(2, 21), new(3, 31)] } },
            value with { MaterialAuthority = a with { Archives = [a.Archives[0] with { Identity = new(2, 21) }] } },
            value with { MaterialAuthority = a with { Archives = [a.Archives[0] with { CaptureToken = 2 }] } },
            value with { MaterialAuthority = a with { Archives = [a.Archives[0] with { SourceCellIndex = 2 }] } },
            value with { PendingChanges = [new(0, CollectAsh: new(1))] },
            value with { PendingChanges = [new(0, ApplyCleanAshLimit: 2)] },
            value with { Parameters = value.Parameters with { VisualFireBaseIntensity = float.NaN } },
        };
        foreach (var snapshot in malformed) Assert.Throws<ArgumentException>(() => FireSimSnapshotValidation.ValidateAndClone(snapshot));
    }

    internal static FireSimSnapshot Valid() => new(1, new(2, 1, 1), 4, FireSimParameters.Default, 89,
        [0, 0], [0, 0], [0, 0], [2, 0], [21, 0],
        new(1, [new(1, 11), new(2, 21)], [new(new(1, 11), 1, 0, 0, 0)]),
        [new(0, AddWater: 1), new(0, SetWater: 0)]);
}
