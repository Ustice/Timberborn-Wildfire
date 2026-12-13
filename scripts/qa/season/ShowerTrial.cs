using System;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.BlueprintSystem;
using Timberborn.CameraSystem;
using Timberborn.Emptying;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using Timberborn.Workshops;
using Timberborn.PrioritySystem;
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

public sealed class ShowerTrial(EntityRegistry entities, CameraService camera, RecipeSpecService recipes)
    : ITickableSingleton, ILateTickable, IUnloadableSingleton
{
    private ShowerBubbles bubbles;
    private Manufactory workshop;
    private SoapDish dish;
    private ShowerVisit visit;
    private int visits, pictures;
    private enum Stage { Ingredients, Produced, Carried, Delivered }
    private Stage stage;

    public void Unload() => bubbles?.Destroy();

    public void Tick()
    {
        if (visit) visit.Check();
    }

    public void Start(DistrictWatch district, Action<string> checkpoint, SpeedManager speed)
    {
        var mode = File.ReadAllText(Path.Combine(GroveDrill.Directory, "soap"));
        if (mode is "visit" or "workshop") district.AddShower();
        dish = entities.Entities.Select(e => e.GetComponent<SoapDish>()).Single(d => d);
        visit = dish.GetComponent<ShowerVisit>();
        int expected = mode == "resume" ? 1 : 0;
        if (!dish.Inventory.Enabled || dish.Inventory.AmountInStock(SoapDish.Id) != expected)
            throw new InvalidDataException("Unexpected dish state");
        if (mode == "visit") dish.Inventory.GiveExisting(new GoodAmount(SoapDish.Id, 1));
        else PrepareWorkshop(district, mode);
        camera.RestoreState(new CameraState(new Vector3(20.5f, 3.68f, 22.5f), -6.4f, -58, 18));
        checkpoint("supplied");
        speed.ChangeSpeed(3);
    }

    private void PrepareWorkshop(DistrictWatch district, string mode)
    {
        if (mode == "workshop") district.AddHerbalist();
        workshop = entities.Entities.Select(e => e.GetComponent<Manufactory>())
            .Single(m => m && m.GetComponent<ManufactorySpec>().ProductionRecipeIds.Contains(SoapDish.Id));
        if (mode == "resume") { stage = Stage.Delivered; return; }
        if (mode == "transit") { stage = Stage.Carried; return; }
        if (mode != "workshop") throw new InvalidDataException(mode);
        workshop.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        workshop.SetRecipe(recipes.GetRecipe(SoapDish.Id));
        workshop.Inventory.GiveExisting(new GoodAmount("WildfireSunflowerOil", 1));
        workshop.Inventory.GiveExisting(new GoodAmount("WildfireAsh", 1));
    }

    private bool WatchSupply(Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (visit.Washes > 0)
        {
            checkpoint("used");
            Debug.Log("SHOWER workshop complete");
            quit();
            return true;
        }
        switch (stage)
        {
            case Stage.Ingredients when workshop.Inventory.AmountInStock(SoapDish.Id) == 1:
                checkpoint("made");
                stage = Stage.Produced;
                break;
            case Stage.Produced when workshop.Inventory.IsEmpty && dish.Inventory.IsEmpty:
                checkpoint("carried");
                stage = Stage.Carried;
                break;
            case Stage.Carried when dish.Inventory.AmountInStock(SoapDish.Id) == 1:
                checkpoint("delivered");
                stage = Stage.Delivered;
                break;
            default: return false;
        }
        speed.ChangeSpeed(3);
        return false;
    }

    public bool Observe(Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (!dish) return false;
        if (visit.Soapy) (bubbles ??= new()).Show(visit.Position, visit.Progress);
        else bubbles?.Hide();
        if (workshop) return WatchSupply(checkpoint, speed, quit);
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
