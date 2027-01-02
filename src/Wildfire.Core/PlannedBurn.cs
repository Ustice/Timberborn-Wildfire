using static Wildfire.Core.IgnitionFootprint;

namespace Wildfire.Core;

/// <summary>One occupied shape per selected object. A spark never skips a wet foot to light the crown.</summary>
public readonly record struct BurnSite(Guid Owner, int Cell);

public readonly record struct BurnMaterial(uint PackedState, bool ExplosiveStock, bool ContaminatedStock = false,
    bool OilTank = false);

public sealed record PlannedBurn(BurnSite[] Sites, int Wet, int Hot, int Empty, int BorderTiles,
    int DownwindTiles, int OverheadTiles, FireSimWind Wind, bool TaintedFuel)
{
    public const int ConnectedTileLimit = 100;
    public bool ExplosiveStock { get; init; }
    public bool OilTank { get; init; }
    public int OutsideResponseRange { get; init; }
    public int SitesWithoutDistrict { get; init; }
    public int InRangeWithoutStaff { get; init; }
    public int SitesOffDuty { get; init; }
    public int SitesAwaitingKeeper { get; init; }
    public int SitesWithoutBrigade { get; init; }
    public int SitesWithoutBrigadeStaff { get; init; }
    public int SitesWithDistantCrew { get; init; }
    public int SitesWithoutBucketStorage { get; init; }
    public int SitesWithoutNearbyPickup { get; init; }
    public int SitesWithWardenAway { get; init; }
    public int SitesWithoutWardenWater { get; init; }
    public int ConnectedTiles { get; init; }
    public int? AcrossGapTiles { get; init; }
    public BurnPlantExposure Plants { get; init; }

    // Transport spends one level immediately. Leave a wisp without heating
    // the fuel or thinning an existing plume before the conditional spark.
    public static FireSimChange? Kindling(int cell, WildfireTransportFieldState air, WildfireMaterialFieldState fuel) =>
        air.Smoke >= 2 ? null : new FireSimChange(cell, SetSmoke: 2,
            SetSmokeContamination: Math.Max(air.SmokeContamination, fuel.SmokeContamination));

    // Once confirmed, only the owner, spark cell and wind govern dispatch.
    // Never repeat the landscape survey during the fire step.
    public static BurnSite[] RecheckSites(FireGrid grid, IReadOnlyList<ushort> field,
        IEnumerable<IgnitionFootprint> objects) => BurnSelection.Pick(grid, new BurnCells(field), objects).Sites;

    public static PlannedBurn Inspect(FireGrid grid, IReadOnlyList<ushort> field, FireSimWind wind,
        IEnumerable<IgnitionFootprint> objects, Func<int, BurnMaterial>? materialAt = null,
        IEnumerable<BurnPlant>? livePlants = null)
    {
        wind = wind.Normalized();
        var cells = new BurnCells(field);
        var selection = BurnSelection.Pick(grid, cells, objects);
        var (sites, footprint, wet, hot, empty) = selection;

        // Inspect all heights. Count a neighbouring tile once regardless of canopy height
        // or how many selected objects touch it. This is exposure, not a spread forecast.
        int layer = grid.Width * grid.Height;
        var border = new HashSet<int>();
        var downwind = new HashSet<int>();
        var above = new HashSet<int>();
        bool explosiveStock = false, oilTank = false;
        BurnPlantSurvey? survey = null;
        foreach (int i in footprint)
        {
            CheckSource(i);
            var (x, y, z) = grid.FromIndex(i);
            if (z + 1 < grid.Depth && OutsideFuel(i + layer)) above.Add(i % layer);
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if ((uint)(x + dx) >= grid.Width || (uint)(y + dy) >= grid.Height) continue;
                int j = i + dx + dy * grid.Width;
                if (!OutsideFuel(j)) continue;
                border.Add(j % layer);
                if (wind.DirectionX * dx + wind.DirectionY * dy > 0f) downwind.Add(j % layer);
            }
        }
        var exposure = new BurnPreviewTracer().Review(grid, cells, footprint);
        return new(sites, wet, hot, empty, border.Count, downwind.Count, above.Count, wind, survey is not null)
        {
            ExplosiveStock = explosiveStock,
            OilTank = oilTank,
            ConnectedTiles = exposure.Connected,
            AcrossGapTiles = exposure.AcrossGap,
            Plants = survey is not null && livePlants is not null
                ? survey.Measure(wind, livePlants)
                : default
        };

        bool OutsideFuel(int i)
        {
            if (footprint.Contains(i) || !HasFuel(field[i])) return false;
            CheckSource(i);
            return true;
        }

        void CheckSource(int i)
        {
            if (materialAt == null) return;
            var material = materialAt(i);
            explosiveStock |= material.ExplosiveStock;
            oilTank |= material.OilTank;
            if (!material.ContaminatedStock && !WildfireMaterialFieldState.Unpack(material.PackedState).EmitsTaintedSmoke) return;
            (survey ??= new(grid)).AddSource(i);
        }
    }
}
