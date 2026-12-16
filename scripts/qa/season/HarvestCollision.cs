using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Characters;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.GoodStackSystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.SimpleOutputBuildings;
using Timberborn.TimeSystem;
using Timberborn.Yielding;
using UnityEngine;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Visuals;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// Start with woodcutters or farmers already working in a saved settlement.
// Apply terminal plant consequences while the save is still paused.
// Never start, complete or cancel a native job from the observer.
public sealed class HarvestCollision(EntityRegistry entities, EntityService service, SpeedManager speed, FireSafetyField field,
    PlayerClock clock, CharacterPopulation population, TimberbornFireRuntime runtime)
{
    private static readonly Vector3Int Hit = new(82, 42, 5), Other = new(81, 43, 5);
    private readonly string mode = Mode();
    private Track hit, other, walking;
    private bool Farm => mode.StartsWith("farm-", StringComparison.Ordinal);
    private float deadline;
    private bool checkedClaim;
    private long observed = -1, claimed = -1;

    private static string Mode()
    {
        var path = Path.Combine(GroveDrill.Directory, "factory-day");
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    internal bool Active => mode is "harvest-burn" or "harvest-control" or "harvest-resume" or "farm-burn" or "farm-control" or "farm-resume" or "grain-spark" or "grain-dry";

    public void Observe(Action<string> save, Action quit)
    {
        if (mode.StartsWith("grain-", StringComparison.Ordinal))
        {
            ObserveWheat(save, quit);
            return;
        }
        if (hit == null)
        {
            save("opening");
            deadline = Time.realtimeSinceStartup + 60;
            bool resume = mode.EndsWith("-resume", StringComparison.Ordinal);
            hit = new Track(entities, Farm ? new(69, 74, 16) : Hit, "hit", resume);
            other = new Track(entities, Farm ? new(70, 68, 16) : Other, "other", false);
            if (Farm) walking = new Track(entities, new(68, 66, 16), "walking", resume);
            if (mode == "farm-burn")
            {
                var crops = new TimberbornTextureCropBurnConsequenceApi(entities, service);
                hit.BurnCrop(crops);
                walking.BurnCrop(crops);
                save("spent");
            }
            if (mode == "harvest-burn")
            {
                hit.BurnOak(entities, population);
                save("spent");
            }
            hit.Report("start");
            other.Report("start");
            walking?.Report("start");
            speed.ChangeSpeed(Farm ? 3 : 1);
            return;
        }
        if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Harvest did not advance");
        if (field.Revision < (Farm ? 48 : 12)) return;
        save("end");
        hit.Report("end");
        other.Report("end");
        walking?.Report("end");
        clock.Finish();
        Debug.Log("HARVEST finished");
        quit();
    }

    private void ObserveWheat(Action<string> save, Action quit)
    {
        if (observed == -1)
        {
            save("opening");
            deadline = Time.realtimeSinceStartup + 105;
            var farm = entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b =>
                b && b.Positioned && b.Coordinates == new Vector3Int(60, 45, 5) && b.GetComponent<SimpleOutputInventory>());
            var store = farm.GetComponent<SimpleOutputInventory>().Inventory;
            if (store.AmountInStock("Wheat") != 48) throw new InvalidDataException("Unexpected wheat stock");
            store.TakeConsumed(new GoodAmount("Wheat", 6));
            save("room");
            speed.ChangeSpeed(3);
        }
        if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("No wheat job");
        if (observed == field.Revision) return;
        observed = field.Revision;
        if (hit == null)
        {
            foreach (var person in population.Characters)
            {
                if (!person.TryGetComponent(out YielderRemover worker) || !worker.HasReservedYielder) continue;
                var yielder = worker.ReservedYielder;
                if (yielder.Yield.GoodId != "Wheat" || yielder.Yield.Amount <= 0) continue;
                var at = yielder.GetComponent<BlockObject>().Coordinates;
                hit = new Track(entities, at, "wheat", false);
                claimed = observed;
                save("claim");
                int cell = at.x + 128 * (at.y + 128 * at.z);
                Debug.Log($"HARVEST wheat cell={cell} step={claimed}");
                if (mode == "grain-dry") runtime.RegisterChange(new Wildfire.Core.FireSimChange(cell, SetWater: 0));
                runtime.RegisterChange(new Wildfire.Core.FireSimChange(cell, Ignite: true));
                speed.ChangeSpeed(3);
                break;
            }
            return;
        }
        if (!checkedClaim && hit.Empty)
        {
            checkedClaim = true;
            save("empty");
            speed.ChangeSpeed(3);
        }
        hit.Report($"step={observed}");
        if (observed - claimed < 48) return;
        save("end");
        clock.Finish();
        Debug.Log("HARVEST finished");
        quit();
    }

    private sealed class Track
    {
        private readonly string label;
        private readonly BlockObject plant;
        private readonly Yielder source;
        private readonly YielderRemover worker;
        private int cuts, completions, paid;
        internal Track(EntityRegistry entities, Vector3Int site, string label, bool spent)
        {
            this.label = label;
            plant = entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b =>
                b && b.Positioned && b.Coordinates == site && b.GetComponent<Cuttable>());
            var cut = plant.GetComponent<Cuttable>();
            source = cut.Yielder;
            cut.WasCut += (_, _) => ++cuts;
            if (spent) return;
            worker = entities.Entities.Select(e => e.GetComponent<YielderRemover>())
                .Single(w => w && ReferenceEquals(w.ReservedYielder, source));
            worker.YieldReservationCompleted += (_, notice) =>
            {
                if (!ReferenceEquals(notice.Yielder, source)) return;
                completions++;
                paid += notice.Yield.Amount;
                Debug.Log($"HARVEST completed={label} paid={paid} remaining={source.Yield.Amount}");
            };
        }

        internal void BurnCrop(TimberbornTextureCropBurnConsequenceApi api)
        {
            var id = plant.GetComponent<EntityComponent>().EntityId;
            var key = new TimberbornBurnDamageTargetKey(TimberbornBurnDamageIdentity.ForEntity(id, NativeBurnTargetFamily.Crop));
            var at = plant.Coordinates;
            var amount = source.Yield.Amount;
            var request = new TimberbornCropBurnConsequence(key, "Kohlrabi", TimberbornBurnDamageTargetKind.Crop,
                TimberbornCropBurnConsequenceKind.MarkBurnedLeftover, "Kohlrabi", amount, 0, 0,
                at.x + 128 * (at.y + 128 * at.z), amount, amount, amount, true,
                new[] { "Kohlrabi" }, Array.Empty<string>(), id);
            var result = api.ApplyConsequence(request);
            Debug.Log($"HARVEST crop={label} result={result.Status} loss={result.YieldLost}");
        }

        internal void BurnOak(EntityRegistry entities, CharacterPopulation population)
        {
            var id = plant.GetComponent<EntityComponent>().EntityId;
            var key = new TimberbornBurnDamageTargetKey(TimberbornBurnDamageIdentity.ForEntity(id, NativeBurnTargetFamily.Tree));
            var api = TimberbornTextureTreeBurnConsequenceApi.CreateForSettlement(entities, population);
            var amount = source.Yield.Amount;
            var target = new TimberbornTreeBurnConsequence(key, "Oak", TimberbornTreeBurnConsequenceKind.KillTree,
                "Log", amount, 0, 0, Hit.x + 128 * (Hit.y + 128 * Hit.z), amount, amount, amount, id);
            var death = api.ApplyConsequence(target);
            var stump = api.ApplyConsequence(target with { Kind = TimberbornTreeBurnConsequenceKind.MarkBurnedLeftover });
            Debug.Log($"HARVEST death={death.Status} stump={stump.Status}");
        }

        internal bool Empty => !source || source.IsYieldRemoved;

        internal void Report(string phase)
        {
            int stock = plant ? plant.GetComponent<GoodStack>().Inventory.TotalAmountInStock : 0;
            int remaining = source ? source.Yield.Amount : 0;
            bool reserved = source && source.Reservable.Reserved;
            bool owes = worker && worker.HasReservedYielder && ReferenceEquals(worker.ReservedYielder, source);
            Debug.Log($"HARVEST {phase} plant={label} owes={owes} cuts={cuts} offered={remaining} empty={Empty} loose={stock} reserved={reserved} completions={completions} paid={paid}");
        }
    }
}
