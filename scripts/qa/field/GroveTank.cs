using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// A single designated tank in the disposable trial. Distribution is still
// instantaneous. The inventory and the clean water both belong to the host.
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
        int cost=Cost;
        // Fail before debiting if this game version changes the unit conversion.
        var converter=Assembly.Load("Timberborn.WaterWorkshops")
            .GetType("Timberborn.WaterWorkshops.WaterGoodToWaterAmountConverter",true);
        var convert=converter.GetMethod("GetWaterAmount",BindingFlags.Public|BindingFlags.Static);
        var goods=new[]{new GoodAmountSpec { Id="Water",Amount=cost }};
        float volume=(float)convert.Invoke(null,new object[]{goods});
        if (volume!=tiles) throw new InvalidDataException("Unexpected native water conversion");
        int stock=tank.AmountInStock("Water"), free=tank.UnreservedAmountInStock("Water");
        bool release=Reserve.CanRelease(free,cost);
        if (release) tank.TakeConsumed(new GoodAmount("Water",cost));
        int after=tank.AmountInStock("Water");
        if (after!=stock-(release ? cost : 0))
            throw new InvalidOperationException("Unexpected stock change");
        Debug.Log($"GROVE tank stock={stock} free={free} floor={Reserve.Protected} after={after} volume={(release ? tiles : 0)}");
        Receipt=release ? $"Spent {cost} water     {after} left in tank" : $"Protected {Reserve.Protected}     No water spent";
        return release;
    }
}
