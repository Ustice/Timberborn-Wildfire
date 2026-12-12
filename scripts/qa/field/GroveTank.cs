using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.TemplateSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// A single designated tank in the disposable trial. The full release is
// immediate. Crew replay checks and pays for each measured arrival.
internal sealed class GroveTank
{
    private readonly Guid id;
    internal Guid Id => id;
    internal const int Cost=30;
    internal WaterReserve Reserve { get; set; }
    internal int Available => Stockpile().UnreservedAmountInStock("Water");
    internal string Receipt { get; private set; }
    private readonly EntityRegistry entities;
    private static readonly Vector3Int Position=new(25,18,4);

    public GroveTank(EntityRegistry entities, string path)
    {
        this.entities=entities;
        if (!int.TryParse(File.ReadAllText(path),out int floor) || floor<0)
            throw new InvalidDataException("Expected nonnegative water reserve");
        Reserve=new WaterReserve(floor);
        id=entities.Entities.Single(e=>e.TryGetComponent(out BlockObject block) &&
            block.Positioned && !block.IsPreview && block.Coordinates==Position &&
            e.GetComponent<TemplateSpec>().TemplateName=="MediumTank.Folktails").EntityId;
    }

    private Inventory Stockpile()
    {
        var owner=entities.GetEntity(id);
        if (!owner || owner.Deleted || !owner.Initialized || owner.EntityId!=id ||
            owner.GetComponent<BlockObject>().Coordinates!=Position)
            throw new InvalidOperationException("Designated tank missing");
        var inventories=new List<Inventory>();
        owner.GetComponents<Inventory>(inventories);
        var tank=inventories.Single(i=>i.ComponentName=="Stockpile");
        if (!tank.Enabled) throw new InvalidOperationException("Disabled trial tank");
        return tank;
    }

    public bool TrySupply(int tiles)
    {
        var tank=Stockpile();
        bool release=PondPayment.TrySpend(tank,Reserve,Cost,tiles);
        Receipt=release ? $"Spent {Cost} water     {tank.AmountInStock("Water")} left in tank" : $"Protected {Reserve.Protected}     No water spent";
        return release;
    }

    internal bool TryBucket(IWaterService water,Vector3Int cell)=>PondPayment.TryPour(Stockpile(),Reserve,water,cell);
}
