using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

// Ordinary drinking, hauling and refilling continue during an alarm. Observe
// stock events from the two inventories in each transfer, even in frames
// where a whole pickup passes between observations of the worker.
internal sealed class BellWaterLedger : IDisposable
{
    private const string Water = WardenEquipment.WaterId;
    private static readonly PropertyInfo PendingTank = typeof(BorrowedDutyExecutor)
        .GetProperty("PendingTank", BindingFlags.Instance | BindingFlags.NonPublic);
    private readonly Dictionary<Inventory, (Guid Id, BorrowedDutyExecutor Actor, int Stock)> owners = new();
    private readonly List<string> entries = new();
    private Exception failure;
    private BorrowedDutyExecutor previousDebit;
    internal event Action<BorrowedDutyExecutor, BorrowedDutyExecutor> BucketMoved;
    internal event Action<BorrowedDutyExecutor, Inventory, int, int> BucketReturned;

    internal void Checkpoint(string filename) => entries.Add($"checkpoint {filename}");

    internal void Tank(Inventory tank) => Watch(tank, tank.GetComponent<EntityComponent>().EntityId, null);

    internal void Volunteer(BorrowedDutyExecutor actor, bool resume = false) =>
        Watch(actor.GetComponent<WardenEquipment>().Inventory, actor.EntityId, actor, resume);

    private void Watch(Inventory inventory, Guid id, BorrowedDutyExecutor actor, bool resume = false)
    {
        owners.Add(inventory, (id, actor, 0));
        if (actor == null || (resume && inventory.AmountInStock(Water) != 0)) Record(inventory, "Open");
        else if (inventory.AmountInStock(Water) != 0) throw new InvalidDataException("Expected empty buckets at ignition.");
        inventory.InventoryStockChanged += Changed;
    }

    private void Changed(object sender, InventoryStockChangedEventArgs change)
    {
        if (failure != null || change.GoodAmount.GoodId != Water) return;
        // Never throw through a native transfer. Fail the trial after the save.
        try { Record((Inventory)sender, change.StockChangeType.ToString()); }
        catch (Exception error) { failure = error; }
    }

    private void Record(Inventory inventory, string change)
    {
        var (id, actor, before) = owners[inventory];
        int stock = inventory.AmountInStock(Water);
        int free = inventory.UnreservedAmountInStock(Water);
        string source = "-";
        if (actor != null && stock == 1 && PendingTank.GetValue(actor) is Inventory tank)
            source = owners[tank].Id.ToString("N");
        // A direct exchange is the only adjacent bucket debit and credit
        // without production, consumption or an intervening tank callback.
        if (previousDebit != null && actor != null && change == "None" && stock == 1)
            BucketMoved?.Invoke(previousDebit, actor);
        if (actor == null)
        {
            owners[inventory] = (id, actor, stock);
            if (previousDebit != null && change == "None")
                BucketReturned?.Invoke(previousDebit, inventory, before, stock);
        }
        previousDebit = actor != null && change == "None" && stock == 0 ? actor : null;
        entries.Add($"{(actor == null ? "tank" : "bucket")} {id:N} {change} {stock} {free} {source}");
    }

    internal void Save(string path)
    {
        Dispose();
        if (failure != null) throw new InvalidDataException("Could not track volunteer water", failure);
        using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew));
        foreach (var entry in entries) output.WriteLine(entry);
    }

    public void Dispose()
    {
        foreach (var inventory in owners.Keys) inventory.InventoryStockChanged -= Changed;
        owners.Clear();
    }
}
