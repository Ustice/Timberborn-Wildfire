using System;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.Effects;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.NeedSystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Research;

// The native Shower has a single place. Decide once when Wet Fur first
// increases. A bar delivered later belongs to the next visitor, even on reload.
public sealed class ShowerVisit(NativeResourceCoordinator resources) : BaseComponent, IAwakableComponent, IPersistentEntity
{
    private static readonly ComponentKey Key = new("Wildfire.ShowerVisit");
    private static readonly PropertyKey<string> Resident = new("Resident");
    private static readonly PropertyKey<float> InitialWet = new("InitialWet");
    private static readonly PropertyKey<bool> Decided = new("Decided");
    private static readonly PropertyKey<bool> Paid = new("Paid");
    private const string Clean = "WildfireCleanFur";
    private const string Wet = "WetFur";
    private NeedManager visitor;
    private float wet;
    private bool observed;
    private record Visit(Guid Resident, float Wet, bool Decided, bool Paid);
    private Visit pending;

    public int Showers { get; private set; }
    public int Washes { get; private set; }
    public bool Soapy { get; private set; }
    public Vector3 Position => visitor.Transform.position;
    public float Progress => visitor ? visitor.GetNeedPoints(Wet) - wet : 0;

    public void Awake()
    {
        var door = GetComponent<Enterable>();
        door.EntererAdded += (_, e) =>
        {
            visitor = e.Enterer.GetComponent<NeedManager>();
            if (!visitor || !visitor.HasNeed(Wet)) { visitor = null; return; }
            wet = visitor.GetNeedPoints(Wet);
            observed = Soapy = false;
            Debug.Log($"SHOWER enter wet={wet:R}");
        };
        door.EntererRemoved += (_, e) =>
        {
            Soapy = false;
            Debug.Log("SHOWER exit");
            visitor = null;
        };
    }

    public void Save(IEntitySaver saver)
    {
        var current = pending;
        if (current == null && visitor)
            current = new Visit(visitor.GetComponent<EntityComponent>().EntityId, wet, observed, Soapy);
        if (current == null) return;
        var state = saver.GetComponent(Key);
        state.Set(Resident, current.Resident.ToString());
        state.Set(InitialWet, current.Wet);
        state.Set(Decided, current.Decided);
        state.Set(Paid, current.Paid);
    }

    public void Load(IEntityLoader loader)
    {
        if (loader.TryGetComponent(Key, out var state))
            pending = new Visit(Guid.Parse(state.Get(Resident)), state.Get(InitialWet), state.Get(Decided), state.Get(Paid));
    }

    // Wait for Timberborn to restore occupancy, regardless of entity load order.
    private void Resume()
    {
        var saved = pending;
        pending = null;
        var occupant = GetComponent<Enterable>().EnterersInside
            .SingleOrDefault(e => e.GetComponent<EntityComponent>().EntityId == saved.Resident);
        if (!occupant) return;
        visitor = occupant.GetComponent<NeedManager>();
        wet = saved.Wet;
        observed = saved.Decided;
        Soapy = saved.Paid;
        Debug.Log($"SHOWER restored decided={observed} paid={Soapy}");
    }

    public void Check()
    {
        if (pending != null) Resume();
        if (!visitor || observed || Progress <= 0) return;
        observed = true;
        Showers++;
        var bar = new GoodAmount(SoapDish.Id, 1);
        var inventory = GetComponent<SoapDish>().Inventory;
        if (inventory.Enabled && inventory.HasUnreservedStock(bar) && visitor.HasNeed(Clean) &&
            !visitor.NeedIsFavorable(Clean))
        {
            resources.TransferInventory(() =>
            {
                inventory.TakeExisting(bar);
                visitor.ApplyEffect(new InstantEffect(Clean, 1f, 1));
            });
            Soapy = true;
            Washes++;
        }
        Debug.Log($"SHOWER wet={visitor.GetNeedPoints(Wet):R} clean={visitor.GetNeedPoints(Clean):R} stock={inventory.AmountInStock(SoapDish.Id)} visits={Showers} washes={Washes}");
    }
}
