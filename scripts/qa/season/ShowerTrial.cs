using System;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.CameraSystem;
using Timberborn.Effects;
using Timberborn.Emptying;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.NeedSystem;
using Timberborn.TemplateInstantiation;
using Timberborn.TimeSystem;
using Timberborn.TickSystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Research;

public sealed record WildfireSoapDishSpec : ComponentSpec;

public sealed class SoapDishModule(SoapDishInitializer initializer) : IProvider<TemplateModule>
{
    public TemplateModule Get()
    {
        TemplateModule.Builder b = new();
        b.AddDecorator<WildfireSoapDishSpec, SoapDish>();
        b.AddDedicatedDecorator<SoapDish, Inventory>(initializer);
        b.AddDecorator<SoapDish, Emptiable>();
        b.AddDecorator<SoapDish, ShowerVisit>();
        return b.Build();
    }
}

public sealed class ShowerVisit : BaseComponent, IAwakableComponent
{
    private Inventory Inventory => GetComponent<SoapDish>().Inventory;
    private const string Id = SoapDish.Id;
    public int Showers { get; private set; }
    public int Washes { get; private set; }
    private NeedManager visitor;
    public bool Soapy { get; private set; }
    public Vector3 Position => visitor.Transform.position;
    public float Progress => visitor ? visitor.GetNeedPoints("WetFur") - wet : 0;
    private float wet;
    private bool observed;

    public void Awake()
    {
        var door = GetComponent<Enterable>();
        door.EntererAdded += (_, e) =>
        {
            visitor = e.Enterer.GetComponent<NeedManager>();
            if (!visitor || !visitor.HasNeed("WetFur")) { visitor = null; return; }
            wet = visitor.GetNeedPoints("WetFur");
            observed = false;
            Debug.Log($"SHOWER enter wet={wet:R}");
        };
        door.EntererRemoved += (_, e) =>
        {
            Soapy = false;
            Debug.Log("SHOWER exit");
            visitor = null;
        };
    }

    public void Check()
    {
        if (!visitor || observed || visitor.GetNeedPoints("WetFur") <= wet) return;
        observed = true;
        Showers++;
        var bar = new GoodAmount(Id, 1);
        if (Inventory.Enabled && Inventory.HasUnreservedStock(bar) && visitor.HasNeed("WildfireCleanFur") &&
            !visitor.NeedIsFavorable("WildfireCleanFur"))
        {
            Inventory.TakeExisting(bar);
            visitor.ApplyEffect(new InstantEffect("WildfireCleanFur", 1f, 1));
            Soapy = true;
            Washes++;
        }
        Debug.Log($"SHOWER wet={visitor.GetNeedPoints("WetFur"):R} clean={visitor.GetNeedPoints("WildfireCleanFur"):R} stock={Inventory.AmountInStock(Id)} visits={Showers} washes={Washes}");
    }
}

public sealed class ShowerTrial(EntityRegistry entities, CameraService camera)
    : ITickableSingleton, ILateTickable, IUnloadableSingleton
{
    private ShowerBubbles bubbles;
    private int pictures;
    public void Unload() => bubbles?.Destroy();
    public void Tick()
    {
        if (visit) visit.Check();
    }

    private SoapDish dish;
    private ShowerVisit visit;
    private int visits;
    public void Start(DistrictWatch district, Action<string> checkpoint, SpeedManager speed)
    {
        district.AddShower();
        dish = entities.Entities.Select(e => e.GetComponent<SoapDish>()).Single(d => d);
        visit = dish.GetComponent<ShowerVisit>();
        if (!dish.Inventory.Enabled || !dish.Inventory.IsEmpty) throw new InvalidDataException("Unexpected dish state");
        dish.Inventory.GiveExisting(new GoodAmount(SoapDish.Id, 1));
        camera.RestoreState(new CameraState(new Vector3(20.5f, 3.68f, 22.5f), -6.4f, -58, 18));
        checkpoint("supplied");
        speed.ChangeSpeed(3);
    }
    public bool Observe(Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (!dish) return false;
        if (visit.Soapy) (bubbles ??= new()).Show(visit.Position, visit.Progress);
        else bubbles?.Hide();
        if (visits != visit.Showers)
        {
            visits = visit.Showers;
            checkpoint("shower-" + visits);
            speed.ChangeSpeed(1);
        }
        if (pictures < visits && visit.Progress >= .43f)
        {
            pictures = visits;
            ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, $"wash-{visits}.png"));
            Debug.Log($"SHOWER picture={visits} bubbles={visit.Soapy}");
        }
        if (visits == 2 && pictures == 2 && visit.Progress >= .8f)
        {
            Debug.Log("SHOWER complete");
            quit();
            return true;
        }
        if (visits == 1 && visit.Progress == 0 && speed.CurrentSpeed == 1) speed.ChangeSpeed(3);
        return false;
    }
}
