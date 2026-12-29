using System;
using System.IO;
using System.Linq;
using Wildfire.Timberborn.Soap;
using Timberborn.CameraSystem;
using Timberborn.SelectionSystem;
using Timberborn.BlockSystem;
using Timberborn.Gathering;
using Timberborn.TemplateSystem;
using Wildfire.Timberborn.Runtime;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using Timberborn.Workshops;
using Timberborn.PrioritySystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Research;

public sealed class ShowerTrial(EntityRegistry entities, CameraService camera, RecipeSpecService recipes,
    TemplateNameMapper templates, TimberbornFireRuntime runtime, EntitySelectionService selection)
{
    private Manufactory workshop;
    private SoapDish dish;
    private ShowerVisit visit;
#if WILDFIRE_SOAP_TRACE
    private int visits, pictures;
#endif
    private ShowerSequence sequence;
    private bool batch, paid, photographed, chain, film;
    private float nextFrame;
    private int frame;
    private Manufactory mill;
    private bool milled, gathered;
    private FertileAshOutput flag;
    private const string Ash = "ContaminatedAsh";
    private enum Stage { Ingredients, Produced, Carried, Delivered, Gathering, Stocked }
    private Stage stage;

    public void Start(DistrictWatch district, Action<string> checkpoint, SpeedManager speed)
    {
        var mode = File.ReadAllText(Path.Combine(GroveDrill.Directory, "soap"));
        if (mode == "visitors")
        {
            sequence = new ShowerSequence(camera);
            mode = "visit";
        }
        film = mode == "suds";
        if (film) mode = "paid";
        chain = mode == "chain";
        batch = chain || mode is "batch" or "paid" or "mill" or "supply";
        paid = mode == "paid";
        if (chain)
        {
            district.ThinPineStand();
            district.Prepare("prepared");
        }
        bool setup = mode is "chain" or "batch" or "mill" or "workshop" or "field";
        if (setup || mode == "visit") district.AddShower();
        if (setup) district.AddHerbalist();
        dish = entities.Entities.Select(e => e.GetComponent<SoapDish>()).Single(d => d);
        visit = dish.GetComponent<ShowerVisit>();
        if (!film && mode is "paid" or "resume") ShowerSequence.CheckRestored(visit, paid);
        int expected = mode switch { "resume" => 1, "paid" => 3, _ => 0 };
        if (!dish.Inventory.Enabled || dish.Inventory.AmountInStock(SoapDish.Id) != expected)
            throw new InvalidDataException("Unexpected dish state");
        if (mode == "visit") dish.Inventory.GiveExisting(new GoodAmount(SoapDish.Id, 1));
        else PrepareWorkshop(district, mode);
        camera.RestoreState(new CameraState(new Vector3(20.5f, 3.68f, 22.5f), -6.4f, -58, 18));
        if (batch && !film) selection.Select(dish.GetComponent<BlockObject>());
        checkpoint("supplied");
        if (chain)
        {
            // Ten units on the path below the flag. Neither inventory receives any ash here.
            var grid = new Wildfire.Core.FireGrid(50, 50, 33);
            for (int y = 29; y <= 32; y++)
                runtime.RegisterChange(new Wildfire.Core.FireSimChange(grid.ToIndex(28, y, 3),
                    SetAsh: (byte)(y == 29 ? 1 : 3), SetAshContamination: 5));
        }
        if (mode == "field")
            runtime.RegisterChange(new Wildfire.Core.FireSimChange(new Wildfire.Core.FireGrid(50, 50, 33)
                .ToIndex(28, 31, 3), SetAsh: 1, SetAshContamination: 5));
        speed.ChangeSpeed(film ? 1 : 3);
    }

    private void PrepareWorkshop(DistrictWatch district, string mode)
    {
        workshop = entities.Entities.Select(e => e.GetComponent<Manufactory>())
            .Single(m => m && m.GetComponent<ManufactorySpec>().ProductionRecipeIds.Contains(SoapDish.Id));
        if (paid) return;
        if (mode is "gathered" or "supply") { stage = Stage.Stocked; return; }
        if (mode == "resume") { stage = Stage.Delivered; return; }
        if (mode == "transit") { stage = Stage.Carried; return; }
        if (!batch && mode is not ("workshop" or "field")) throw new InvalidDataException(mode);
        workshop.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        workshop.SetRecipe(recipes.GetRecipe(SoapDish.Id));
        if (mode == "mill" || chain)
        {
            district.AddOilMill();
            var wheel = entities.Entities.Select(e => e.GetComponent<BlockObject>())
                .Single(b => b && b.Positioned && !b.IsPreview &&
                    b.GetComponent<TemplateSpec>().TemplateName == "PowerWheel.Folktails");
            wheel.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
            mill = entities.Entities.Select(e => e.GetComponent<Manufactory>())
                .Single(m => m && m.GetComponent<ManufactorySpec>().ProductionRecipeIds.Contains("WildfireSunflowerOil"));
            mill.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
            mill.SetRecipe(recipes.GetRecipe("WildfireSunflowerOil"));
            mill.Inventory.GiveExisting(new GoodAmount("SunflowerSeeds", 1));
        }
        else workshop.Inventory.GiveExisting(new GoodAmount("WildfireSunflowerOil", 1));
        if (mode == "workshop")
        {
            workshop.Inventory.GiveExisting(new GoodAmount("WildfireAsh", 1));
            return;
        }

        flag = entities.Entities.Select(e => e.GetComponent<FertileAshOutput>())
            .Single(f => f && f.GetComponent<BlockObject>().Coordinates == new Vector3Int(29, 32, 3));
        if (batch && !chain)
        {
            flag.Inventory.GiveExisting(new GoodAmount(Ash, 10));
            stage = Stage.Stocked;
            return;
        }
        var ash = templates.GetTemplate("ContaminatedAshField").Blueprint.Specs.OfType<GatherableSpec>().Single();
        flag.GetComponent<GatherablePrioritizer>().PrioritizeGatherable(ash);
        stage = chain ? Stage.Stocked : Stage.Gathering;
    }

    private bool ObserveBatch(Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (!paid)
        {
            if (mill && !milled && mill.Inventory.AmountInStock("WildfireSunflowerOil") > 0)
            { checkpoint("milled"); milled = true; }
            if (chain && flag.Inventory.AmountInStock(Ash) > 0 && !gathered)
            { checkpoint("gathered"); gathered = true; }
            int stock = workshop.Inventory.AmountInStock(SoapDish.Id);
            if (stage == Stage.Stocked && workshop.Inventory.AmountInStock(Ash) == 10)
            { checkpoint("received"); stage = Stage.Ingredients; }
            else if (stage == Stage.Ingredients && stock > 0)
            { checkpoint("made"); stage = Stage.Produced; }
            else if (stage == Stage.Produced && dish.Inventory.AmountInStock(SoapDish.Id) > 0)
            { checkpoint("delivered"); stage = Stage.Delivered; }
            else if (visit.Soapy)
            { checkpoint("paid"); paid = true; }
        }
        // A visitor who enters nearly wet may finish in two ticks. Capture the
        // first paid frame so a later visitor cannot be mistaken for this one.
        if (visit.Soapy && !photographed)
        {
            photographed = true;
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "suds.png"));
        }
        else if (film && photographed && frame < 44 && Time.unscaledTime >= nextFrame)
        {
            // Preserve the opening sequence, then inspect the selected
            // Shower's actual stock and washing indicator during the visit.
            if (frame == 6) selection.Select(dish.GetComponent<BlockObject>());
            nextFrame = Time.unscaledTime + .06f;
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"rise-{frame++:D2}.png"));
            Debug.Log($"SUDS frame={frame} time={Time.unscaledTime:R} wet={visit.Progress:R}");
        }
        if (photographed && !visit.Soapy)
        {
            checkpoint("after");
            Debug.Log("SHOWER batch complete");
            quit();
            return true;
        }
        if (speed.CurrentSpeed == 0) speed.ChangeSpeed(film ? 1 : 3);
        return false;
    }

    public bool Observe(Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (!dish) return false;
        if (sequence != null) return sequence.Observe(visit, checkpoint, speed, quit);
        if (batch) return ObserveBatch(checkpoint, speed, quit);
#if WILDFIRE_SOAP_TRACE
        return ObserveLegacy(checkpoint, speed, quit);
#else
        throw new InvalidDataException("Legacy shower trials require a traced observer");
#endif
    }

#if WILDFIRE_SOAP_TRACE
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
            case Stage.Gathering when flag.Inventory.AmountInStock(Ash) == 1:
                checkpoint("gathered");
                stage = Stage.Stocked;
                break;
            case Stage.Stocked when workshop.Inventory.AmountInStock(Ash) == 1:
                checkpoint("received");
                stage = Stage.Ingredients;
                break;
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

    // The original single-bar trials depend on counters compiled only for the observer build.
    private bool ObserveLegacy(Action<string> checkpoint, SpeedManager speed, Action quit)
    {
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
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"wash-{visits}.png"));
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
#endif
}
