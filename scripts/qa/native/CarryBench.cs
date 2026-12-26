using System.Reflection;
using System.Runtime.Serialization;
using Timberborn.TimeSystem;
using Timberborn.TickSystem;
using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.Characters;
using Timberborn.CharacterControlSystem;
using Timberborn.EnterableSystem;
using Timberborn.NeedSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.WalkingSystem;
using Timberborn.TemplateSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using UnityEngine;
using Wildfire.Timberborn.Beavers.Emergency;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// An already loaded walker yields movement ownership. Native hands and
// reservations stay on their original components throughout the interruption.
internal sealed class CarryBench : IDisposable
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly GoodAmount Load = new("Water", 1);
    private readonly GameObject actor = new("Carrier");
    private readonly GameObject depot = new("Depot");
    private readonly EntityComponent beaver = Empty<EntityComponent>();
    private readonly EntityComponent building = Empty<EntityComponent>();
    private readonly Inventory tank = Empty<Inventory>();
    private readonly GoodCarrier hands = Empty<GoodCarrier>();
    private readonly GoodReserver reserver = Empty<GoodReserver>();
    private readonly CarryRootBehavior carry = Empty<CarryRootBehavior>();
    private readonly WalkToAccessibleExecutor walk = Empty<WalkToAccessibleExecutor>();
    private readonly BehaviorManager manager = Empty<BehaviorManager>();
    private readonly global::Wildfire.Timberborn.Resources.NativeResourceCoordinator resources = new();
    private readonly CarryEmergencySession session = new();
    private readonly WildfireCarryEmergencyExecutor emergency;
    private readonly CarryEmergencyState state;

    private CarryBench(Guid worker, Guid destination, bool admissions = false)
    {
        var registry = new EntityRegistry();
        var references = new ReferenceSerializer(registry);
        var goods = Goods("Water");
        var serializer = new GoodAmountSerializer(new SerializedGoodValueSerializer(goods));
        Set(building, "<EntityId>k__BackingField", destination);
        SetState(building, "_entityState", "Initialized");
        Bind(depot, building, new TemplateSpec { TemplateName = "Depot" }, tank, new Inventories());
        ConfigureStorage(tank, goods, "Water", "Depot");
        registry.AddEntity(building);

        Set(beaver, "<EntityId>k__BackingField", worker);
        SetState(beaver, "_entityState", "Initialized");
        var cargoType = typeof(GoodCarrier).Assembly.GetType("Timberborn.Carrying.CarriedGoodSerializer", true);
        Set(hands, "_carriedGoodSerializer", Activator.CreateInstance(cargoType, serializer));
        Set(reserver, "_goodReservationValueSerializer", new GoodReservationValueSerializer(serializer, references));
        Set(carry, "_goodCarrier", hands);
        Set(carry, "_goodReserver", reserver);
        Set(manager, "_referenceSerializer", references);
        Set(manager, "_timestampedBehaviorLog", new global::Timberborn.Common.CyclicBuffer<string>(10));
        var ticks = FormatterServices.GetUninitializedObject(typeof(ITickService).Assembly.GetType("Timberborn.TickSystem.TickService", true));
        Set(ticks, "<TickIntervalInSeconds>k__BackingField", .6f);
        var clock = FormatterServices.GetUninitializedObject(typeof(IDayNightCycle).Assembly.GetType("Timberborn.TimeSystem.DayNightCycle", true));
        Set(clock, "<FixedDeltaTimeInHours>k__BackingField", .25f);
        Set(manager, "_tickService", ticks);
        Set(manager, "_dayNightCycle", clock);
        emergency = new WildfireCarryEmergencyExecutor(session, null, null, resources);
        Set(session, "<AdmissionsEnabled>k__BackingField", admissions);
        state = (CarryEmergencyState)emergency.GetType().GetField("_state", Fields).GetValue(emergency);
        Bind(actor, beaver, new TemplateSpec { TemplateName = "Carrier" }, hands, reserver, carry, walk, manager, emergency,
            Empty<Character>(), Empty<ControllableCharacter>(), Empty<Enterer>(), Empty<NeedManager>(),
            Empty<Walker>(), Empty<WalkerMover>(), Empty<WalkToPositionExecutor>());
        Set(beaver.GetComponent<Character>(), "<Alive>k__BackingField", true);
        emergency.Awake();
        registry.AddEntity(beaver);
    }

    private void Pause()
    {
        hands.PutGoodsInHands(new CarriedGood(Load, CarriedGoodType.Available));
        reserver.ReserveCapacity(tank, Load);
        Set(manager, "_runningBehavior", carry);
        Set(manager, "_runningExecutor", walk);
        Set(manager, "_returnToBehavior", true);
        Require(session.Access.IsNativeDelivery(manager, carry, walk), "Missing delivery owner");
        state.Begin();
        session.Access.Replace(manager, carry, walk, emergency, false);
        manager.Tick();
        CheckHeld();
    }

    private void CheckHeld()
    {
        Require(hands.IsCarrying && hands.IsMovementSlowed && hands.CarriedGood.GoodAmount.Equals(Load) &&
                hands.CarriedGood.Type == CarriedGoodType.Available && tank.IsEmpty, "Carried water changed");
        Require(reserver.HasReservedCapacity && ReferenceEquals(tank, reserver.CapacityReservation.Inventory) &&
                tank.ReservedCapacity("Water") == 1 && !reserver.HasReservedStock, "Reservation changed");
        Require(session.Access.Owns(manager, carry, emergency) && state.Active && state.Hours == .25f && manager.RunningExecutor.ElapsedTime == .6f,
                "Lost movement ownership");
    }

    private void Save(string path)
    {
        var actorSave = new SerializedEntity(beaver.EntityId, "Carrier");
        var depotSave = new SerializedEntity(building.EntityId, "Depot");
        var saver = new EntitySaver(actorSave);
        hands.Save(saver);
        reserver.Save(saver);
        manager.Save(saver);
        tank.Save(new EntitySaver(depotSave));
        WriteWorld(path, actorSave, depotSave);
    }

    private void Restore(SerializedEntity carrier, SerializedEntity storage)
    {
        if (storage != null) tank.Load(new EntityLoader(storage));
        var loader = new EntityLoader(carrier);
        hands.Load(loader);
        reserver.Load(loader);
        manager.Load(loader);
        reserver.PostLoadEntity();
        // Supply the no-room result of GoodCarrierCapacityReserver.PostLoadEntity.
        // The settlement replay exercises native district selection itself.
        if (storage == null)
        {
            Require(hands.IsCarrying && !reserver.HasReservedCapacity, "Expected an unreserved load");
            hands.EmptyHands();
        }
        session.UpdateSingleton();
    }

    private void Deliver()
    {
        CheckHeld();
        session.Access.Replace(manager, carry, emergency, walk, true);
        state.Release();
        Require(session.Access.IsNativeDelivery(manager, carry, walk), "Native walk did not regain control");
        // Supply completed travel. The original carrying method must settle
        // the existing reservation and transfer one unit out of hands.
        session.Access.Replace(manager, carry, walk, null, true);
        typeof(CarryRootBehavior).GetMethod("CompleteDelivery", Fields).Invoke(carry, null);
        CheckDelivered();
    }

    private void CheckDelivered()
    {
        Require(!hands.IsCarrying && !hands.IsMovementSlowed && !reserver.HasReservedCapacity &&
                tank.ReservedCapacity("Water") == 0 && tank.AmountInStock("Water") == 1 &&
                !state.Active && string.IsNullOrEmpty(manager.RunningExecutor.Name), "Delivery did not balance");
    }

    private bool TryReplacement(Func<GoodAmount, Inventory> pick, Func<Inventory, bool> eligible)
    {
        bool admitted = false;
        session.Safety.Transition(() => admitted = CarryDeliveryReservation.TryRecover(resources, hands, reserver, pick, eligible), () => { });
        return admitted;
    }

    private void ReserveReplacement()
    {
        Require(!TryReplacement(_ => null, _ => true), "No route unexpectedly supplied a reservation");
        Require(!TryReplacement(_ => tank, _ => false), "Ineligible replacement accepted");
        Require(!reserver.HasReservedCapacity && tank.ReservedCapacity("Water") == 0 && hands.IsCarrying,
            "A refusal changed capacity or hands");
        Require(TryReplacement(amount => amount.Equals(Load) ? tank : null, site => ReferenceEquals(site, tank)),
            "Could not reserve replacement");
        Require(!TryReplacement(_ => throw new InvalidOperationException("Existing target was reconsidered"), _ => true),
            "Duplicate reservation");
        CheckHeld();
    }

    private void CheckDemolition(Inventory alternative)
    {
        Pause();
        tank.Disable();
        Require(!reserver.HasReservedCapacity && tank, "Expected a disabled, live destination");
        Require(!TryReplacement(_ => throw new InvalidOperationException("Stole a disabled claim"), _ => true),
            "Replaced a disabled destination");

        UnityEngine.Object.DestroyImmediate(depot);
        Require(!tank && ReferenceEquals(reserver.CapacityReservation.Inventory, tank), "Missing destroyed reference");
        Require(TryReplacement(_ => alternative, _ => true), "Destroyed destination blocked recovery");
        Require(ReferenceEquals(reserver.CapacityReservation.Inventory, alternative) &&
            alternative.ReservedCapacity("Water") == 1 && alternative.IsEmpty && hands.IsCarrying,
            "Replacement changed cargo or reserved the wrong amount");
    }

    private void CheckFault()
    {
        try
        {
            TryReplacement(_ => tank, site => site.ReservedCapacity("Water") == 0);
        }
        catch (InvalidOperationException)
        {
            Require(resources.IsIndeterminate && session.Safety.IsPoisoned && hands.IsCarrying &&
                tank.IsEmpty && tank.ReservedCapacity("Water") == 1, "Mutation failure missing from guard");
            try { resources.ThrowIfSaveUnsafe(); }
            catch (InvalidOperationException) { return; }
        }
        throw new InvalidOperationException("An ambiguous reservation permitted saving");
    }

    internal static void Run(string phase, string directory)
    {
        string held = Path.Combine(directory, "carrier.json"), delivered = Path.Combine(directory, "delivered.json");
        string alternative = Path.Combine(directory, "replacement.json");
        if (phase == "save")
        {
            using var first = new CarryBench(Guid.NewGuid(), Guid.NewGuid(), admissions: true);
            first.Pause();
            first.Save(held);
            Debug.Log("BENCH native water delivery paused with one reservation");
            return;
        }
        var world = ReadWorld(phase == "load" ? held : delivered);
        var carrier = world.Entities().Single(e => e.TemplateName == "Carrier");
        var storage = world.Entities().Single(e => e.TemplateName == "Depot");
        using var next = new CarryBench(carrier.Id, storage.Id);
        next.Restore(carrier, storage);
        if (phase == "load")
        {
            using var missing = new CarryBench(carrier.Id, Guid.NewGuid());
            missing.Restore(carrier, null);
            Require(missing.state.Active && missing.hands.IsCarrying && !missing.reserver.HasReservedCapacity &&
                missing.tank.IsEmpty && missing.tank.ReservedCapacity("Water") == 0, "Missing depot rebound to an unrelated inventory");
            missing.ReserveReplacement();
            missing.Save(alternative);
            using var removed = new CarryBench(Guid.NewGuid(), Guid.NewGuid(), admissions: true);
            using var spare = new CarryBench(Guid.NewGuid(), Guid.NewGuid());
            removed.CheckDemolition(spare.tank);
            using var fault = new CarryBench(carrier.Id, Guid.NewGuid());
            fault.Restore(carrier, null);
            fault.CheckFault();
            Debug.Log("BENCH missing depot left goods in hands, one replacement reserved, ambiguous mutation blocked");
            next.Deliver();
            next.Save(delivered);
            Debug.Log("BENCH native reservation restored and delivery settled");
        }
        else
        {
            next.CheckDelivered();
            var replacement = ReadWorld(alternative);
            var newTank = replacement.Entities().Single(e => e.TemplateName == "Depot");
            var originalWorker = replacement.Entities().Single(e => e.TemplateName == "Carrier");
            Require(originalWorker.Id == carrier.Id && newTank.Id != storage.Id, "Replacement identity mismatch");
            using var rescued = new CarryBench(originalWorker.Id, newTank.Id);
            rescued.Restore(originalWorker, newTank);
            rescued.Deliver();
            rescued.Save(Path.Combine(directory, "rerouted.json"));
            Debug.Log("BENCH saved replacement survived reload and accepted exactly one water");
            Debug.Log("BENCH restored one water at depot, no reservation or cargo");
        }
    }

    public void Dispose()
    {
        emergency.DeleteEntity();
        UnityEngine.Object.DestroyImmediate(actor);
        UnityEngine.Object.DestroyImmediate(depot);
    }
}
