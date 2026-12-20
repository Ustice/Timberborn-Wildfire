#if MIST_TRIAL
using System;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.Emptying;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.Goods;
using Timberborn.TemplateInstantiation;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Mist;

namespace Wildfire.Research;

public sealed class MistModule(MistTankInitializer supply) : IProvider<TemplateModule>
{
    public TemplateModule Get()
    {
        var builder = new TemplateModule.Builder();
        builder.AddDecorator<WildfireMistTowerSpec, MistTower>();
        builder.AddDedicatedDecorator<MistTower, Inventory>(supply);
        builder.AddDecorator<MistTower, Emptiable>();
        builder.AddDecorator<MistTower, EmptyInventoriesWorkplaceBehavior>();
        builder.AddDecorator<MistTower, RemoveUnwantedStockWorkplaceBehavior>();
        builder.AddDecorator<MistTower, WaitInsideIdlyWorkplaceBehavior>();
        return builder.Build();
    }
}

public sealed class MistWatch(DistrictWatch district, EntityRegistry entities, FireSafetyField field,
    TimberbornFireRuntime runtime, SpeedManager speed)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    public bool Active { get; } = File.Exists(FileAt("mist"));
    private MistTower tower;
    private bool loaded, emitted, paid;
    private long revision = -1;
    private int step, pulses;
    private float deadline;
    private readonly FireGrid grid = new(50, 50, 33);
    private int before;
    private bool repeat;
    private int budget, exposure;
    private GoodAmount reserved;

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (!tower)
        {
            var mode = File.ReadAllText(FileAt("mist"));
            loaded = mode == "reload";
            repeat = mode == "reserved" || mode == "limited";
            budget = mode == "limited" ? 1 : 0;
            tower = loaded || repeat ? entities.Entities.Select(e => e.GetComponent<MistTower>()).Single(t => t) :
                district.AddMistTower().GetComponent<MistTower>();
            if (!tower) throw new InvalidDataException("No tower");
            before = tower.Tank.AmountInStock("Water");
            if (loaded != tower.Cloud.Active || (!loaded && !repeat && before != 0)) throw new InvalidDataException("Unexpected starting charge");
            if (repeat)
            {
                if (before != 3 || !tower.Staffed) throw new InvalidDataException("Expected a staffed tower with three water");
                reserved = new GoodAmount("Water", before - budget);
                tower.Tank.ReserveStock(reserved);
                emitted = true;
            }
            Debug.Log($"MIST start loaded={loaded} water={before} state={tower.Cloud.Packed}");
            deadline = Time.realtimeSinceStartup + 100;
            speed.ChangeSpeed(loaded || repeat ? 1 : 3);
        }
        if (Time.realtimeSinceStartup > deadline) throw new InvalidDataException("Mist timeout");
        if (revision == field.Revision) return;
        revision = field.Revision;
        step++;
        int stock = tower.Tank.AmountInStock("Water");
        if (!tower.TryLine(out var start, out var across))
        {
            if (step > 10) throw new InvalidDataException("Missing tower frontage");
            return;
        }
        if (step == 1) Debug.Log($"MIST line={start} along={across}");
        if (!emitted && !loaded)
        {
            if (step % 25 == 1) Debug.Log($"MIST step={step} water={stock} present={tower.Staffed}");
            if (tower.Cloud.Active) throw new InvalidDataException("Idle spray");
            if (stock == 0 || !tower.Staffed) return;
            speed.ChangeSpeed(1);
            before = stock;
            emitted = true;
        }
        var data = IncidentWatch.ReadField(field);
        int mass = 0, fallout = 0, wet = 0, foot = 0, source = 0;
        for (int i = 0; i < MistCurtain.Width; i++)
        {
            var p = start + across * i;
            int lower = grid.ToIndex(p.x, p.y, p.z);
            int upper = lower + grid.Width * grid.Height;
            var floor = WildfireTransportFieldState.Unpack(data.TransportFields[lower]);
            var gas = WildfireTransportFieldState.Unpack(data.TransportFields[upper]);
            mass += gas.Smoke;
            foot += floor.Smoke;
            if (floor.Source) source++;
            if (floor.Ash > 0 && floor.AshContamination != 5) throw new InvalidDataException("Changed grade");
            fallout += floor.Ash;
            wet += PackedCell.Water(data.Cells[lower]) + PackedCell.Water(data.Cells[upper]);
            // A shallow plume over and around the street. Three units stay
            // below the natural fallout threshold, isolating tower fallout.
            if (repeat ? pulses < 12 && pulses % 2 == 0 : !loaded && !paid && pulses % 4 == 0)
                for (int dy = -2; dy <= 2; dy++)
                {
                    int at = upper + dy * grid.Width;
                    if (PackedCell.Terrain(data.Cells[at]) == 0)
                        runtime.RegisterChange(new FireSimChange(at, SetSmoke: 3, SetSmokeContamination: 5));
                }
        }
        Debug.Log($"MIST sample={pulses} present={tower.Staffed} water={stock} state={tower.Cloud.Packed} smoke={mass} foot={foot} sources={source} ash={fallout} wet={wet}");
        if (++pulses > 20) throw new InvalidDataException("Missing spray");
        if (repeat)
        {
            if (stock < before - budget) throw new InvalidDataException("Spent reserved stock");
            exposure += mass;
            if (pulses < 16) return;
            tower.Tank.UnreserveStock(reserved);
            if (tower.Cloud.Active || stock != before - budget || (budget == 0 ? fallout != 6 : fallout <= 6))
                throw new InvalidDataException("Unexpected fallout or debit");
            Debug.Log($"MIST repeated budget={budget} massSteps={exposure} ash={fallout} remaining={stock}");
            checkpoint("final");
            quit();
            return;
        }
        if (loaded)
        {
            if (stock != before) throw new InvalidDataException("Recharged on reload");
            if (!tower.Cloud.Active) { checkpoint("after"); quit(); }
            return;
        }
        if (paid || !tower.Cloud.Active) return;
        if (stock != before - 1 || fallout < 1) throw new InvalidDataException("Missing paid fallout");
        paid = true;
        checkpoint("paid");
        quit();
    }
}
#endif
