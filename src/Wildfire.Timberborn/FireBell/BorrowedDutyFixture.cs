using Timberborn.EntitySystem;
using Timberborn.SingletonSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.Qa;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

// Test offers require an explicit opt-in. Status can still inspect real
// volunteer trips, including ones restored from a save.
public sealed class BorrowedDutyFixture : ILoadableSingleton
{
    public const string OptInSwitch = "--wildfire-enable-borrowed-duty";
    private readonly NativeResourceCoordinator _resources;
    private Workplace? _donor;
    private Vector3 _point;
    private BorrowedWaterTrip? _waterTrip;

    public BorrowedDutyFixture(NativeResourceCoordinator resources) => _resources = resources;

    public bool AdmissionsEnabled { get; } = Environment.GetCommandLineArgs().Contains(OptInSwitch, StringComparer.Ordinal);

    // Each pass keeps the registration order it started with, even if a
    // callback removes a responder. Wardens share this list with volunteers.
    private IEnumerable<BorrowedDutyExecutor> Volunteers =>
        _resources.WaterResponders.OfType<BorrowedDutyExecutor>();

    public void Load() => Disarm();

    public void Arm(Workplace donor, Vector3 destination)
    {
        if (!AdmissionsEnabled) throw new InvalidOperationException($"Borrowed duty requires {OptInSwitch}.");
        if (_donor is not null) throw new InvalidOperationException("Cancel the existing borrowed duty offer before arming another.");
        if (Volunteers.Any(executor => executor.Phase != BorrowedDutyPhase.Idle))
            throw new InvalidOperationException("The previous borrowed duty must finish before arming another.");
        if (!donor || !donor.Enabled || !float.IsFinite(destination.x) || !float.IsFinite(destination.y) || !float.IsFinite(destination.z))
            throw new ArgumentException("A live enabled donor and finite destination are required.");
        _donor = donor;
        _point = destination;
    }

    internal void ArmWater(Workplace donor, BorrowedWaterTrip trip)
    {
        Arm(donor, trip.PickupPoint);
        try
        {
            bool prepared = false;
            foreach (var executor in Volunteers) prepared |= executor.PrepareWaterOffer(donor);
            if (!prepared) throw new InvalidOperationException("The finite water offer requires a current initialized donor employee.");
            _waterTrip = trip;
        }
        catch { Disarm(); throw; }
    }

    public BorrowedDutyQaStatus CaptureQaStatus()
    {
        bool donorLive = _donor is not null && _donor && !_donor.GetComponent<EntityComponent>().Deleted;
        return new BorrowedDutyQaStatus(AdmissionsEnabled,
            _donor is null ? "none" : donorLive ? "armed" : "unavailable",
            donorLive ? _donor!.GetComponent<EntityComponent>().EntityId : null,
            Volunteers.Where(actor => actor.Phase != BorrowedDutyPhase.Idle || actor.RetainedWater)
                .Select(Describe).ToArray(),
            _donor is null ? null : new BorrowedDutyQaPoint(_point.x, _point.y, _point.z));
    }

    private static BorrowedDutyQaActor Describe(BorrowedDutyExecutor actor) =>
        new(actor.EntityId, actor.Phase.ToString(), actor.CancellationRequested, actor.NativeExecutionOwned,
            actor.WaterIntent, actor.WaterStock, actor.WaterSourceId, actor.ReturnAssigned,
            actor.ElapsedHours, actor.WaterAbortReason, actor.WaterAbortHours);

    public void Disarm()
    {
        _donor = null;
        _waterTrip = null;
    }

    public void Cancel()
    {
        Disarm();
        foreach (var executor in Volunteers) executor.RequestCancel();
    }

    internal bool IsArmedAt(Workplace donor) => AdmissionsEnabled && ReferenceEquals(donor, _donor);

    internal bool TryOffer(Workplace donor, BorrowedDutyExecutor executor)
    {
        if (!IsArmedAt(donor)) return false;
        bool launched = _waterTrip is { } trip ? executor.TryLaunchWater(donor, trip) : executor.TryLaunchPoint(donor, _point);
        if (!launched) return false;
        Disarm();
        return true;
    }
}
