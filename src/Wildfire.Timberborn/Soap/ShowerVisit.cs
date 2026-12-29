using System;
using Timberborn.BaseComponentSystem;
using Timberborn.Effects;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.NeedSystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Soap;

// The native Shower has a single place. Decide once when Wet Fur first
// increases. A bar delivered later belongs to the next visitor, even on reload.
public sealed class ShowerVisit : BaseComponent, IAwakableComponent, IPersistentEntity
{
    private readonly NativeResourceCoordinator _resources;
    private readonly ShowerService _showers;
    private readonly WildfireReleaseSettings _settings;

    public ShowerVisit(NativeResourceCoordinator resources, ShowerService showers, WildfireReleaseSettings settings) =>
        (_resources, _showers, _settings) = (resources, showers, settings);

    private static readonly ComponentKey Key = new("Wildfire.ShowerVisit");
    private static readonly PropertyKey<string> Resident = new("Resident");
    private static readonly PropertyKey<float> InitialWet = new("InitialWet");
    private static readonly PropertyKey<bool> Decided = new("Decided");
    private static readonly PropertyKey<bool> Paid = new("Paid");
    private const string Clean = "WildfireCleanFur";
    private const string Wet = "WetFur";
    private NeedManager? visitor;
    private float wet;
    private bool observed;
    private record Visit(Guid Resident, float Wet, bool Decided, bool Paid);
    private Visit? pending;

#if WILDFIRE_SOAP_TRACE
    public int Showers { get; private set; }
    public int Washes { get; private set; }
#endif
    public bool Soapy { get; private set; }
    // Lather can start on entry, before the first Wet fur tick. The real
    // purchase still rechecks unreserved stock at the original payment point.
    internal bool Lathering => Soapy || (!observed && visitor && wet < 1f &&
        CanWash(visitor!, GetComponent<SoapDish>().Inventory));

    internal Vector3 Position => visitor!.Transform.position;
    public float Progress => visitor ? visitor!.GetNeedPoints(Wet) - wet : 0;
    internal bool Active => pending != null || visitor;
    internal bool Tracked { get; set; }

    public void Awake()
    {
        var door = GetComponent<Enterable>();
        door.EntererAdded += (_, e) =>
        {
            visitor = e.Enterer.GetComponent<NeedManager>();
            if (!visitor || !visitor.HasNeed(Wet)) { visitor = null; return; }
            _showers.Track(this);
            wet = visitor.GetNeedPoints(Wet);
            observed = Soapy = false;
            Resume(visitor);
#if WILDFIRE_SOAP_TRACE
            Debug.Log($"SHOWER enter wet={wet:R}");
#endif
        };
        door.EntererRemoved += (_, e) =>
        {
            Soapy = false;
#if WILDFIRE_SOAP_TRACE
            Debug.Log("SHOWER exit");
#endif
            visitor = null;
        };
    }

    public void Save(IEntitySaver saver)
    {
        _resources.ThrowIfSaveUnsafe();
        var current = pending;
        if (current == null && visitor)
            current = new Visit(visitor!.GetComponent<EntityComponent>().EntityId, wet, observed, Soapy);
        if (current == null) return;
        var state = saver.GetComponent(Key);
        state.Set(Resident, current.Resident.ToString());
        state.Set(InitialWet, current.Wet);
        state.Set(Decided, current.Decided);
        state.Set(Paid, current.Paid);
    }

    public void Load(IEntityLoader loader)
    {
        if (!loader.TryGetComponent(Key, out var state)) return;
        _showers.Track(this);
        pending = new Visit(Guid.Parse(state.Get(Resident)), state.Get(InitialWet), state.Get(Decided), state.Get(Paid));
        Resume(visitor);
    }

    // Occupancy and visit data can load in either order. Join them as soon
    // as both arrive so a paused Shower shows the saved wash before any tick.
    private void Resume(NeedManager? resident)
    {
        if (pending is not { } saved || !resident ||
            resident!.GetComponent<EntityComponent>().EntityId != saved.Resident) return;
        pending = null;
        visitor = resident;
        wet = saved.Wet;
        observed = saved.Decided;
        Soapy = saved.Paid;
#if WILDFIRE_SOAP_TRACE
        Debug.Log($"SHOWER restored decided={observed} paid={Soapy}");
#endif
    }

    private bool CanWash(NeedManager resident, Inventory inventory) =>
        !_resources.IsIndeterminate && _settings.IsWildfireEnabled &&
        inventory.Enabled && inventory.HasUnreservedStock(new GoodAmount(SoapDish.Id, 1)) &&
        resident.HasNeed(Clean) && !resident.NeedIsFavorable(Clean);

    internal void Check()
    {
        if (pending != null)
        {
            // An occupant already inside at Awake can miss the entry event.
            // A later visit must never inherit an unmatched payment.
            foreach (var occupant in GetComponent<Enterable>().EnterersInside)
                Resume(occupant.GetComponent<NeedManager>());
            pending = null;
        }
        if (visitor is null || !visitor || observed || Progress <= 0) return;
        observed = true;
#if WILDFIRE_SOAP_TRACE
        Showers++;
#endif
        var resident = visitor;
        var inventory = GetComponent<SoapDish>().Inventory;
        if (CanWash(resident, inventory))
        {
            _resources.TransferInventory(() =>
            {
                inventory.TakeExisting(new GoodAmount(SoapDish.Id, 1));
                resident.ApplyEffect(new InstantEffect(Clean, 1f, 1));
            });
            Soapy = true;
#if WILDFIRE_SOAP_TRACE
            Washes++;
#endif
        }
#if WILDFIRE_SOAP_TRACE
        Debug.Log($"SHOWER wet={visitor.GetNeedPoints(Wet):R} clean={visitor.GetNeedPoints(Clean):R} stock={inventory.AmountInStock(SoapDish.Id)} visits={Showers} washes={Washes}");
#endif
    }
}
