using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedConsequenceHistoryCodecTests
{
    [Fact]
    public void UnorderedRetiredOwnersRequireExactlyTheirOwnProgressAndCredits()
    {
        static OwnedConsequenceOwner Owner(int index, NativeBurnTargetFamily family) =>
            new(new Guid(index, 0, 0, new byte[8]), family, OwnedBodyRetention.RetiredNativeOwner, null);
        static OwnedNaturalProgress Progress(OwnedConsequenceOwner owner) =>
            new(owner.EntityId, 0, false, false, false, OwnedCharredPresentation.None);
        var crop = Owner(1, NativeBurnTargetFamily.Crop);
        var store = Owner(2, NativeBurnTargetFamily.Stockpile);
        var tree = Owner(3, NativeBurnTargetFamily.Tree);
        var factory = Owner(4, NativeBurnTargetFamily.Structure);
        OwnedConsequenceOwner[] owners = [factory, tree, crop, store];
        OwnedNaturalProgress[] progress = [Progress(tree), Progress(crop)];
        var log = new OwnedStorageCredit(store.EntityId, "Log", 1, 2);
        var plank = new OwnedStorageCredit(store.EntityId, "Plank", 1, 2);
        var used = new OwnedStorageCredit(factory.EntityId, "Log", 1, 2);
        var saved = new TimberbornOwnedConsequenceSnapshot(owners, progress, [used, plank, log]);
        Assert.Equal(new[] { crop, store, tree, factory }, saved.Owners);
        Assert.Equal(new[] { progress[1], progress[0] }, saved.Natural);
        Assert.Equal(new[] { log, plank, used }, saved.StorageCredits);
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot([.. owners, store], progress, []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(owners, [Progress(tree), Progress(tree)], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(owners, [Progress(crop), Progress(store)], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(owners, [.. progress, Progress(factory)], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(owners, progress, [log, used, log]));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(owners, progress, [new(crop.EntityId, "Log", 1, 2)]));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(owners, progress, [new(tree.EntityId, "Log", 1, 2)]));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot([crop, tree], progress, [used]));
    }

    [Fact]
    public void NonemptyHistoryRoundtripsInsideOwnedTwoWithoutDuplicatingBodyDamage()
    {
        var source = Fixture();
        var encoded = TimberbornWildfirePersistenceCodec.Encode(source);
        var restored = TimberbornWildfirePersistenceCodec.Decode(encoded);
        var history = restored.OwnedMaterial!.History!;
        Assert.Equal(OwnedConsequenceHistoryCapability.Complete, restored.OwnedMaterial.HistoryCapability);
        Assert.Equal(source.Consequences.BurnDamageStates, restored.Consequences.BurnDamageStates);
        Assert.Equal(2, BitConverter.ToInt32(Convert.FromBase64String(encoded.Split('\n')[1].Split('\t')[1])));
        Assert.Equal(1, history.StorageCredits.Single().FractionalBudget);
        Assert.Equal("Log", history.StorageCredits.Single().ResourceId);
        Assert.Equal(100, history.Owners.Single().Profile!.Capacity);
        Assert.Equal(encoded, TimberbornWildfirePersistenceCodec.Encode(restored));
    }

    [Fact]
    public void RepeatedEncodingKeepsSimulationPrivateAndRechecksMutableDamage()
    {
        var saved = Fixture();
        var original = saved.OwnedMaterial!;
        var input = original.CaptureSimulation();
        var rows = saved.Consequences.BurnDamageStates.ToArray();
        saved = saved with
        {
            OwnedMaterial = new(input, original.Bindings, original.History),
            Consequences = new(rows)
        };
        var encoded = TimberbornWildfirePersistenceCodec.Encode(saved);
        input.TransportFields[0] = uint.MaxValue;
        var exported = saved.OwnedMaterial.CaptureSimulation();
        exported.MaterialAuthority.KnownSlots[0] = default;
        exported.PendingChanges[0] = new(0, SetWater: 3);

        var ash = new TimberbornAshFieldService();
        TimberbornWildfirePersistenceCodec.RestoreAshState(ash, saved, 10);
        Assert.Equal(encoded, TimberbornWildfirePersistenceCodec.Encode(saved));
        var first = rows[0];
        rows[0] = first with { LastDamagedTick = uint.MaxValue };
        Assert.Throws<ArgumentException>(() => TimberbornWildfirePersistenceCodec.Encode(saved));
        rows[0] = first;
        Assert.Equal(encoded, TimberbornWildfirePersistenceCodec.Encode(saved));
    }

    [Fact]
    public void LegacyOwnedOneNeverPretendsEmptyCompleteHistory()
    {
        var original = OwnedMaterialPersistenceTests.Fixture();
        var restored = TimberbornWildfirePersistenceCodec.Decode(TimberbornWildfirePersistenceCodec.Encode(original));
        Assert.Null(restored.OwnedMaterial!.History);
        Assert.Equal(OwnedConsequenceHistoryCapability.Unavailable, restored.OwnedMaterial.HistoryCapability);
    }
    [Theory]
    [InlineData("missing")][InlineData("duplicate")][InlineData("extra")][InlineData("negative")][InlineData("over")][InlineData("future")]
    public void CompleteAssociationRejectsInvalidBodyRows(string mode)
    {
        var source = Fixture(); var row = source.Consequences.BurnDamageStates.Single();
        var rows = mode switch
        {
            "missing" => Array.Empty<TimberbornBurnDamagePersistenceEntry>(),
            "duplicate" => new[] {row,row},
            "extra" => new[] {row,row with { TargetKey = "structure:entity:" + Guid.NewGuid().ToString("D") }},
            "negative" => new[] { row with { DamageTaken = -1 } },
            "over" => new[] { row with { DamageTaken = 101 } },
            _ => new[] { row with { LastDamagedTick = 38 } },
        };
        Assert.Throws<ArgumentException>(() => TimberbornWildfirePersistenceCodec.Encode(source with { Consequences = new(rows) }));
    }
    [Fact]
    public void RetiredOriginKeepsItsFamilyWithoutInventingBody()
    {
        var source = Fixture(); var material = source.OwnedMaterial!; var owner = material.History!.Owners.Single();
        var retired = new OwnedConsequenceOwner(owner.EntityId, owner.Family, OwnedBodyRetention.RetiredNativeOwner, null);
        var snapshot = source with { OwnedMaterial = new(material.CaptureSimulation(), material.Bindings,
            new([retired], [], material.History.StorageCredits)), Consequences = new([]) };
        var restored = TimberbornWildfirePersistenceCodec.Decode(TimberbornWildfirePersistenceCodec.Encode(snapshot));
        Assert.Equal(owner.EntityId, restored.OwnedMaterial!.History!.Owners.Single().EntityId);
        Assert.Empty(restored.Consequences.BurnDamageStates);
        Assert.Null(restored.OwnedMaterial.History.Owners.Single().Profile);
        Assert.Throws<ArgumentException>(() => new OwnedConsequenceOwner(owner.EntityId, owner.Family, OwnedBodyRetention.RetainedBody, null));
        Assert.Throws<ArgumentException>(() => new OwnedConsequenceOwner(owner.EntityId, owner.Family, OwnedBodyRetention.RetiredNativeOwner, owner.Profile));
    }
    [Fact]
    public void NaturalProgressAndAllDefinitionFieldsRoundtripWithoutRendererAppliedState()
    {
        var source = Fixture(); var material=source.OwnedMaterial!; var id=material.History!.Owners.Single().EntityId;
        var profile = new OwnedBodyAccountingProfile("Pine",TimberbornBurnDamageTargetKind.Tree,TimberbornBurnMaterialKind.Wood,
            120,12,3,["Unknown"],["Log"],new("Pine","tree",12,120,3,true,true,true),[new("Log",10)],[new("Plank",2)]);
        var history=new TimberbornOwnedConsequenceSnapshot([new(id,NativeBurnTargetFamily.Tree,OwnedBodyRetention.RetainedBody,profile)],
            [new(id,2,true,true,true,OwnedCharredPresentation.BurnedLeftover)],[]);
        source=source with { OwnedMaterial=new(material.CaptureSimulation(),material.Bindings,history),
            Consequences=new([new(history.Owners.Single().TargetKey.StableId,36,35)]) };
        var restored=TimberbornWildfirePersistenceCodec.Decode(TimberbornWildfirePersistenceCodec.Encode(source)).OwnedMaterial!.History!;
        Assert.Equivalent(profile,restored.Owners.Single().Profile!,strict:true);
        var progress=restored.Natural.Single();
        Assert.Equal(2,progress.AppliedYieldLoss); Assert.True(progress.DryRequestSatisfied);
        Assert.True(progress.DeathRequestSatisfied); Assert.True(progress.LeftoverRequestSatisfied);
        Assert.Equal(OwnedCharredPresentation.BurnedLeftover,progress.DesiredPresentation);
    }
    [Theory]
    [InlineData("truncated")][InlineData("fraction")][InlineData("trailing")]
    public void MalformedNewHistoryPreservesOriginalEncoding(string mode)
    {
        var encoded=TimberbornWildfirePersistenceCodec.Encode(Fixture()); var lines=encoded.Split('\n');
        var bytes=Convert.FromBase64String(lines[1].Split('\t')[1]);
        if(mode=="truncated") bytes=bytes[..^1];
        else if(mode=="fraction") BitConverter.GetBytes(2).CopyTo(bytes,bytes.Length-5);
        else bytes=bytes.Concat(new byte[]{0}).ToArray();
        lines[1]="OWNED\t"+Convert.ToBase64String(bytes); var malformed=string.Join("\n",lines);
        Assert.Throws<FormatException>(()=>TimberbornWildfirePersistenceCodec.Decode(malformed));
        var runtime=new TimberbornRuntimePersistence(); runtime.Load(()=>malformed);
        Assert.Equal(malformed,runtime.EncodeForSave(TimberbornRuntimeInitializationState.Ready,()=>throw new Exception("not invoked")));
    }
    internal static TimberbornWildfirePersistenceSnapshot Fixture()
    {
        var source = OwnedMaterialPersistenceTests.Fixture(); var material = source.OwnedMaterial!;
        Guid id = material.Bindings.Entities.Single().EntityId;
        var profile = new OwnedBodyAccountingProfile("Warehouse", TimberbornBurnDamageTargetKind.Structure,
            TimberbornBurnMaterialKind.Constructed, 100, 2, 3, [], ["Log"], null, [], [new("Log", 50)]);
        var history = new TimberbornOwnedConsequenceSnapshot([new(id, NativeBurnTargetFamily.Stockpile, OwnedBodyRetention.RetainedBody, profile)], [], [new(id,"Log",1,2)]);
        return source with { OwnedMaterial = new(material.CaptureSimulation(), material.Bindings, history),
            Consequences = new([new(history.Owners.Single().TargetKey.StableId, 9, 35)]) };
    }
}
