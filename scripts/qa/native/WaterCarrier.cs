using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using Timberborn.Characters;
using Timberborn.Carrying;
using Timberborn.WalkingSystem;
using Timberborn.BonusSystem;
using System.Collections.Immutable;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.MortalSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed class WaterCarrier : IDisposable
{
    private readonly GameObject host = new("Water carrier");
    internal readonly Inventory Bucket = Empty<Inventory>();
    internal readonly WardenEquipment Equipment;
    internal readonly GoodReserver Reserver = Empty<GoodReserver>();
    internal readonly GoodCarrier Hands = Empty<GoodCarrier>();
    private readonly WalkerSpeedManager speed;
    private readonly WalkRig rig;
    internal WalkRig Movement => rig;
    internal bool At(float x) => rig.At(x);
    internal float Position => host.transform.position.x;
    internal int Stock => Bucket.AmountInStock("Water");
    internal int Loads { get; private set; }

    private readonly EntityComponent owner = Empty<EntityComponent>();

    internal WaterCarrier(NativeResourceCoordinator resources, SerializedEntity saved = null)
    {
        SetState(owner, "_entityState", "Initialized");
        Set(owner, "<EntityId>k__BackingField", saved?.Id ?? Guid.NewGuid());
        var goods = Goods("Water");
        Equipment = new WardenEquipment(resources);
        var character = Empty<Character>();
        Set(character, "<Alive>k__BackingField", true);
        var mortal = Empty<Mortal>();
        Set(mortal, "_character", character);
        var perks = Empty<BonusTypeSpecService>();
        Set(perks, "_specs", ImmutableArray.Create(new BonusTypeSpec { Id = "MovementSpeed", MinimumValue = .1f, MaximumValue = 2 }));
        var bonus = new BonusManager(perks);
        speed = new WalkerSpeedManager(BenchColumn.DryLane(), perks);
        var spec = Activator.CreateInstance(typeof(WalkerSpeedManager).Assembly.GetType("Timberborn.WalkingSystem.WalkerSpeedManagerSpec", true));
        Set(spec, "<BaseWalkingSpeed>k__BackingField", 2.7f);
        Set(spec, "<BaseSlowedSpeed>k__BackingField", 1.35f);
        rig = new WalkRig(host, owner, Bucket, new Inventories(), mortal, character, Equipment,
            Reserver, Hands, bonus, speed, spec);
        bonus.Awake();
        speed.Awake();
        ConfigureStorage(Bucket, goods, "Water", "Wildfire.WardenEquipment");
        Equipment.InitializeInventory(Bucket);
        Equipment.Awake();
        if (saved != null) Bucket.Load(new EntityLoader(saved));
    }

    internal void Wait()
    {
        speed.Tick();
        rig.Walker.Tick();
        Require(rig.Walker.Stopped(), "Exchanged while still moving");
        rig.Mover.Tick();
    }

    internal void WalkTo(float goal)
    {
        speed.Tick();
        rig.Advance(goal);
    }

    internal float Speed()
    {
        speed.Tick();
        return speed.GetWalkerBaseSpeed();
    }

    internal void Pass(Inventory target)
    {
        Require(Stock == 1 && !Reserver.HasReservedCapacity && target.HasUnreservedCapacity(WardenEquipment.Bucket),
            "Not ready for handoff");
        int commits = 0;
        Reserver.ReserveCapacity(target, WardenEquipment.Bucket);
        Require(Equipment.TryReturn(target, Reserver, () => commits++), "Pass rejected");
        Require(commits == 1 && Stock == 0 && !Reserver.HasReservedCapacity && target.ReservedCapacity("Water") == 0,
            "Handoff incomplete");
    }

    internal SerializedEntity Save()
    {
        var saved = new SerializedEntity(owner.EntityId, "Warden");
        Bucket.Save(new EntitySaver(saved));
        return saved;
    }

    internal NaturalWaterFillResult Fill(TimberbornNaturalWaterSource source) =>
        Equipment.TryFillFromNaturalSource(source, () => { }, () => Loads++);

    public void Dispose() => UnityEngine.Object.DestroyImmediate(host);
}
