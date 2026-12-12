using System;
using System.IO;
using System.Reflection;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

internal static class PondPayment
{
    // Resolve the installed conversion before taking any stock. The common
    // one-unit dispatch does not repeat assembly lookup during the fire.
    private static readonly float Bucket = ConvertWater(1);
    private static float ConvertWater(int amount)
    {
        var converter = Assembly.Load("Timberborn.WaterWorkshops")
            .GetType("Timberborn.WaterWorkshops.WaterGoodToWaterAmountConverter", true);
        var convert = converter.GetMethod("GetWaterAmount", BindingFlags.Public | BindingFlags.Static);
        var goods = new[] { new GoodAmountSpec { Id = "Water", Amount = amount } };
        return (float)convert.Invoke(null, new object[] { goods });
    }

    internal static bool TryPour(Inventory tank, WaterReserve reserve, IWaterService water, Vector3Int cell)
    {
        if (!TrySpend(tank, reserve, 1, .2f)) return false;
        water.AddCleanWater(cell, .2f);
        return true;
    }

    internal static bool TrySpend(Inventory tank, WaterReserve reserve, int cost, float expected)
    {
        float volume = cost == 1 ? Bucket : ConvertWater(cost);
        if (volume != expected) throw new InvalidDataException("Unexpected native water conversion");
        int stock = tank.AmountInStock("Water"), free = tank.UnreservedAmountInStock("Water");
        bool release = reserve.CanRelease(free, cost);
        if (release) tank.TakeConsumed(new GoodAmount("Water", cost));
        int after = tank.AmountInStock("Water");
        if (after != stock - (release ? cost : 0))
            throw new InvalidOperationException("Unexpected stock change");
        Debug.Log(FormattableString.Invariant($"GROVE tank stock={stock} free={free} floor={reserve.Protected} after={after} volume={(release ? volume : 0):R}"));
        return release;
    }
}
