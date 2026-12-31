using System.Text.Json;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Fertilizer;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Mist;

// These components are saved separately from the simulator snapshot. Only
// inspect Wildfire jobs and their own inventories. No Unity objects required.
internal sealed class SavedComponents
{
    private const string Fertile = TimberbornAshFieldService.FertileAshGoodId;
    private const string Contaminated = "ContaminatedAsh";
    private const string Water = WardenEquipment.WaterId;

    public int Gatherers { get; private set; }
    public int CarriedAsh { get; private set; }
    public int StoredAsh { get; private set; }
    public int Wardens { get; private set; }
    public int BorrowedJobs { get; private set; }
    public int Recoveries { get; private set; }

    public int Mist { get; private set; }
    public int Fans { get; private set; }

    public void ReadControls(JsonElement state)
    {
        if (state.TryGetProperty("Wildfire.MistTower", out var tower) &&
            tower.TryGetProperty("Droplets", out var cloud) && new MistCurtain(cloud.GetInt32()).Active)
            Mist++;
        if (state.TryGetProperty("Wildfire.SmokeFan", out var fan) &&
            fan.TryGetProperty("Fraction", out var drive) && new FanDraft(drive.GetInt32()).Remainder != 0)
            Fans++;
    }

    // Return only the water carried by this worker for the recovery check.
    public int ReadStock(JsonElement state)
    {
        var ash = Stock(state, "Inventory:" + FertileAshOutput.InventoryName, Fertile, Contaminated);
        var station = Stock(state, "Inventory:Wildfire.WardenStation", Water, WardenStation.FoamId);
        int water = Stock(state, "Inventory:Wildfire.WardenEquipment", Water).Total;
        if (ash.Total > FertileAshOutput.Capacity || water > 1 ||
            station.First > WardenStation.WaterCapacity || station.Second > WardenStation.FoamCapacity ||
            Stock(state, "Inventory:Wildfire.BucketReturns", Water).Total > FireBellStation.BrigadeLimit ||
            Stock(state, "Inventory:Wildfire.MistWater", Water).Total > MistTower.Capacity)
            throw new InvalidDataException();
        StoredAsh = checked(StoredAsh + ash.Total);
        return water;
    }

    public static void CheckSatchel(JsonElement state)
    {
        int doses = Stock(state, "Inventory:" + FertilizerSatchel.InventoryName, Fertile).Total;
        if (doses > 1) throw new InvalidDataException();

        // The packaged checker cannot reference the internal FertilizerJobPhase.
        // SavedFertilizerTests exercise these save values against the native enum.
        const int idle = 0, fetching = 1, approaching = 2, ready = 3, ending = 4;
        int phase = idle;
        if (state.TryGetProperty("Wildfire.FertilizerJob", out var job))
        {
            phase = job.GetProperty("Phase").GetInt32();
            float hours = job.TryGetProperty("Hours", out var elapsed) ? elapsed.GetSingle() : 0;
            if (phase is < idle or > ending || !float.IsFinite(hours) || hours is < 0 or > 4)
                throw new InvalidDataException();

            // A cancelled or legacy target still has cargo. At Ending, the
            // application may have spent the dose or left it with the worker.
            if (phase == fetching && doses != 0) throw new InvalidDataException();
            if (phase is (approaching or ready) && doses != 1) throw new InvalidDataException();
        }

        if (!state.TryGetProperty("Wildfire.FertilizerRecovery", out var recovery)) return;
        float duration = recovery.GetProperty("Hours").GetSingle();
        if (!float.IsFinite(duration) || duration < 0) throw new InvalidDataException();
        if (recovery.GetProperty("Active").GetBoolean() && (phase != idle || doses != 1))
            throw new InvalidDataException();
    }

    public void ReadWarden(JsonElement state, int water)
    {
        if (!state.TryGetProperty("Wildfire.WardenExecutor", out var job)) return;
        var sortie = new WardenSortie();
        sortie.Restore(job.GetProperty("Phase").GetInt32(), job.GetProperty("Hours").GetSingle());

        // A return can follow a paid spray or a withdrawal with a full tank.
        // After a foam shot the worker still owns the water, but the nozzle is spent.
        bool primed = state.TryGetProperty("Wildfire.WardenSprayer", out var nozzle) &&
            nozzle.GetProperty("Primed").GetBoolean();
        bool valid = sortie.Phase switch
        {
            WardenPhase.Fetching => water == 0,
            WardenPhase.Approaching or WardenPhase.Applying or WardenPhase.AwaitingApplication => water == 1,
            WardenPhase.Retargeting => water == 1 && !primed,
            _ => true
        };
        if (!valid) throw new InvalidDataException();
        Wardens++;
    }

    public void ReadHarvest(JsonElement state)
    {
        if (!state.TryGetProperty("Wildfire.AshHarvestExecutor", out var job)) return;
        Gatherers++;
        var cycle = new AshHarvestCycle();
        cycle.Restore(job.GetProperty("Phase").GetInt32(), job.GetProperty("Hours").GetSingle());
        int grade = job.TryGetProperty("AshContamination", out var band) ? band.GetInt32() : 0;
        if (grade is < 0 or > 7) throw new InvalidDataException();
        string expected = grade == 0 ? Fertile : Contaminated;
        CheckHarvestReservation(state, expected);
        if (state.TryGetProperty("GoodCarrier", out var carrier) &&
            carrier.TryGetProperty("CarriedGood", out var carried))
        {
            if (carried.GetProperty("Type").GetString() != "Uncountable") throw new InvalidDataException();
            var unit = carried.GetProperty("GoodAmount");
            cycle.ValidateCargo(true, unit.GetProperty("Good").GetString() == expected,
                unit.GetProperty("Amount").GetInt32());
            CarriedAsh++;
        }
        else cycle.ValidateCargo(false, false, 0);
    }

    private static void CheckHarvestReservation(JsonElement state, string expected)
    {
        // A demolished flag can leave a carrier with no slot or a new warehouse.
        if (!state.TryGetProperty("GoodReserver", out var claims)) return;
        if (claims.TryGetProperty("StockReservation", out _)) throw new InvalidDataException();
        if (!claims.TryGetProperty("CapacityReservation", out var slot)) return;

        var unit = slot.GetProperty("GoodAmount");
        if (string.IsNullOrWhiteSpace(slot.GetProperty("Inventory").GetString()) ||
            unit.GetProperty("Good").GetString() != expected || unit.GetProperty("Amount").GetInt32() != 1 ||
            !slot.GetProperty("FixedAmount").GetBoolean() ||
            (slot.TryGetProperty("ConsumeGood", out var consume) && consume.GetBoolean()))
            throw new InvalidDataException();
    }

    public void ReadDuty(JsonElement state, int water)
    {
        if (!state.TryGetProperty("Wildfire.BorrowedDutyExecutor", out var job)) return;
        BorrowedJobs++;
        var duty = new BorrowedDutyProgress();
        duty.Restore(job.GetProperty("Phase").GetInt32(), job.GetProperty("Hours").GetSingle(),
            job.GetProperty("Cancel").GetBoolean());
        // Legacy jobs have no version field. Explicit versions begin at 2.
        bool versioned = job.TryGetProperty("Version", out var value);
        int version = versioned ? value.GetInt32() : 1;
        if (versioned && version is not (2 or 3)) throw new InvalidDataException();
        bool returning = version >= 2 && job.GetProperty("ReturnOnly").GetBoolean();
        bool sortie = version >= 3 && job.GetProperty("WaterSortie").GetBoolean();
        if (sortie && duty.Phase is BorrowedDutyPhase.Idle or BorrowedDutyPhase.Outbound or BorrowedDutyPhase.AtPoint)
            throw new InvalidDataException();
        if (!sortie && duty.Phase > BorrowedDutyPhase.Returning) throw new InvalidDataException();

        // A return destination can disappear. An assignment alone can also
        // precede pickup. Only an active recovery walk requires a full bucket.
        if (!returning) return;
        if (sortie || duty.Phase != BorrowedDutyPhase.Returning || water != 1 ||
            !state.GetProperty("Wildfire.BorrowedReturn").GetProperty("Assigned").GetBoolean())
            throw new InvalidDataException();
        Recoveries++;
    }

    // Gatherer Flags share one limit across grades. Station water and foam
    // have independent limits. Count duplicate rows against the same budget.
    private readonly record struct Goods(int First, int Second)
    {
        public int Total => checked(First + Second);
    }

    private static Goods Stock(JsonElement state, string name, string first, string? second = null)
    {
        if (!state.TryGetProperty(name, out var inventory)) return default;
        int primary = 0, alternate = 0;
        foreach (var item in inventory.GetProperty("Storage").GetProperty("Goods").EnumerateArray())
        {
            string id = item.GetProperty("Good").GetString() ?? throw new InvalidDataException();
            int amount = item.GetProperty("Amount").GetInt32();
            if (amount < 0) throw new InvalidDataException();
            if (id == first) primary = checked(primary + amount);
            else if (id == second) alternate = checked(alternate + amount);
            else throw new InvalidDataException();
        }
        return new Goods(primary, alternate);
    }
}
