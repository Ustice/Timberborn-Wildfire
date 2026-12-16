using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.EntitySystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

internal sealed class CrewWatch
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo Trip = typeof(BorrowedDutyExecutor).GetField("_waterTrip", Hidden);
    // Keep the shore= trace field comparable with earlier pond trials.
    // Their packages called the pickup point Shore before tank trips existed.
    private static readonly PropertyInfo Pickup = Trip.FieldType.GetProperty("PickupPoint")
        ?? Trip.FieldType.GetProperty("Shore") ?? throw new MissingMemberException(Trip.FieldType.FullName, "PickupPoint");
    private readonly BorrowedDutyExecutor actor;
    private readonly FireBrigadeWorkplace donor;
    private string previous;
    private int changes;
    private readonly bool film = File.Exists(Path.Combine(GroveDrill.Directory, "crew-film"));
    private ResponseFilm recorder;

    public CrewWatch(EntityRegistry entities)
    {
        donor = entities.Entities.Select(e => e.GetComponent<FireBrigadeWorkplace>())
            .Single(d => d && d.Supported && d.Volunteers);
        actor = donor.Workplace.AssignedWorkers.Single().GetComponent<BorrowedDutyExecutor>();
    }

    public void Prepare(string mode, ITerrainService terrain, IThreadSafeWaterMap water, IWaterService liquid)
    {
        if (mode == "river") return;
        var site = new Vector3Int(25, 14, 3);
        if (!terrain.OnGround(site + Vector3Int.forward) || water.CellIsUnderwater(site + Vector3Int.forward))
            throw new InvalidDataException("Expected a dry pond site.");
        terrain.UnsetTerrain(new System.Collections.Generic.HashSet<Vector3Int> { site });
        if (!terrain.OnGround(site)) throw new InvalidDataException("No pond floor.");
        float depth = mode switch { "pond" => .9f, "last" => .21f, "shallow" => .10f, _ => 0f };
        if (depth > 0) liquid.AddCleanWater(site, depth);
    }

    public void Recall() => donor.SetVolunteers(false);

    public void Observe(long step)
    {
        if (film && !recorder && step >= 4)
        {
            recorder = new GameObject("Brigade camera").AddComponent<ResponseFilm>();
            recorder.FramePeriod = .070f;
            recorder.Segment = "CREW";
        }
        var trip = Trip.GetValue(actor);
        var approach = trip?.GetType().GetProperty("Approach").GetValue(trip);
        var shore = trip == null ? null : Pickup.GetValue(trip);
        var cell = trip?.GetType().GetProperty("FireCell").GetValue(trip);
        object Read(string key) => typeof(BorrowedDutyExecutor).GetProperty(key, Hidden).GetValue(actor);
        var state = $"phase={actor.Phase} loaded={actor.GetComponent<WardenEquipment>().Loaded} assigned={donor.Workplace.AssignedWorkers.Any(w => w.GetComponent<BorrowedDutyExecutor>() == actor)} " +
            $"abort={Read("WaterAbortReason")} hit={Read("AppliedAt")} fire={cell} approach={approach} shore={shore}";
        if (state == previous) return;
        previous = state;
        Debug.Log($"BURN crew={step} {state} at={actor.Transform.position}");
        if (Read("AppliedAt") != null) Debug.Log($"BRIGADE applied {Time.time:F4} step={step}");
        if (++changes <= 24) ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, $"crew-{changes}.png"));
    }

    public void Finish()
    {
        if (recorder) recorder.Save(GroveDrill.Directory);
    }
}
