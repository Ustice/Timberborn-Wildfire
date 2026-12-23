using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.InventorySystem;
using Timberborn.Planting;
using UnityEngine;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Research;

// Planting and applying a dose can both happen between field samples.
// Observe each satchel change while the job still owns its target.
internal sealed class SowingReceipts
{
    private static readonly FieldInfo Target = typeof(FertilizerExecutor)
        .GetField("_target", BindingFlags.Instance | BindingFlags.NonPublic);
    private readonly Dictionary<Inventory, (int Worker, FertilizerExecutor Job)> owners = new();
    private readonly IBlockService blocks;
    private Exception failure;

    internal SowingReceipts(FertilizerSatchel[] satchels, IBlockService blocks)
    {
        this.blocks = blocks;
        var first = satchels.Single(s => s.Loaded);
        int next = 1;
        foreach (var satchel in satchels)
        {
            int worker = ReferenceEquals(satchel, first) ? 0 : next++;
            owners.Add(satchel.Inventory, (worker, satchel.GetComponent<FertilizerExecutor>()));
        }
        foreach (var inventory in owners.Keys) inventory.InventoryStockChanged += Changed;
    }

    private void Changed(object sender, InventoryStockChangedEventArgs change)
    {
        if (failure != null || change.GoodAmount.GoodId != "FertileAsh") return;
        // Fail the audit outside the native inventory operation.
        try
        {
            var inventory = (Inventory)sender;
            var (worker, job) = owners[inventory];
            var target = Target.GetValue(job);
            var type = Target.FieldType;
            int cell = (int)type.GetProperty("CellIndex").GetValue(target);
            var ground = (Vector3Int)type.GetProperty("Ground").GetValue(target);
            bool seedbed = type.GetProperty("Sowing").GetValue(target) != null;
            bool planted = blocks.GetBottomObjectComponentAt<Plantable>(ground);
            Debug.Log($"DOSE worker={worker} held={inventory.AmountInStock("FertileAsh")} cell={cell} seedbed={seedbed} planted={planted}");
        }
        catch (Exception error) { failure = error; }
    }

    internal void Finish()
    {
        foreach (var inventory in owners.Keys) inventory.InventoryStockChanged -= Changed;
        if (failure != null) throw new InvalidDataException("Could not track planting doses", failure);
    }
}
