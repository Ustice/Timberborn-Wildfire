using UnityEngine;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// The route is supplied. Walker still owns event order, destination, bounds
// and the PathFollower. StopMoving calls into real Unity model transforms.
internal static class WalkBench
{
    internal static void Run()
    {
        var host = new GameObject("Walker");
        try
        {
            var rig = new WalkRig(host);
            var walker = rig.Walker;
            var mover = rig.Mover;
            var follower = walker.PathFollower;
            var model = rig.Model;
            model.localPosition = Vector3.right * .1f;
            model.rotation = Quaternion.Euler(30, 65, 0);
            var owned = new TimberbornOwnedWalker(walker, mover);
            var route = new WalkRig.Route(4);
            int callbacks = 0;
            walker.StartedNewPath += (_, _) =>
            {
                callbacks++;
                Require(owned.CurrentDestination == null, "Destination already published in path callback");
                owned.RejectRoute();
                Require(!mover.Enabled && walker.PathCorners.Count == 2, "Rejected route must retain path until GoTo returns");
            };
            var position = host.transform.position;
            walker.GoTo(route);
            Require(callbacks == 1 && ReferenceEquals(owned.CurrentDestination, route) && !mover.Enabled,
                "GoTo did not leave the rejected route paused");
            var access = global::Wildfire.Timberborn.Beavers.Emergency.CarryEmergencyBehaviorAccess.CreateVerified();
            var remaining = access.ReadRemainingPath(follower);
            Require(remaining.Count == 1 && remaining[0].Position == position + Vector3.right * 4,
                "Route inspection omitted the next corner or included the starting point");
            owned.Stop();
            Require(access.ReadRemainingPath(follower) == null, "Stopped follower retained an active path");
            Require(walker.Stopped() && owned.CurrentDestination == null && !mover.Enabled &&
                model.localPosition == Vector3.zero && Quaternion.Angle(model.rotation, Quaternion.Euler(0, 65, 0)) < .1f,
                "Native movement stop failed to clear path and reset animation");
            owned.ReleasePause();
            walker.Tick();
            mover.Tick();
            Require(mover.Enabled && host.transform.position == position, "Late mover advanced after stop");
            mover.DisableComponent();
            owned.Stop();
            owned.ReleasePause();
            Require(!mover.Enabled, "Released a pause owned by another component");
            Debug.Log("BENCH route rejected during callback, walker and animation stopped, external pause preserved");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }
}
