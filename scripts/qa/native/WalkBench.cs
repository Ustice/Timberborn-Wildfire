using System.Runtime.Serialization;
using Timberborn.CharacterModelSystem;
using Timberborn.CharacterMovementSystem;
using Timberborn.EnterableSystem;
using Timberborn.GameDistricts;
using Timberborn.Navigation;
using Timberborn.WalkingSystem;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// The route is supplied. Walker still owns event order, destination, bounds
// and the PathFollower. StopMoving calls into real Unity model transforms.
internal static class WalkBench
{
    private sealed class Route : IDestination
    {
        public bool FindPath(Vector3 start, List<PathCorner> corners, out float distance)
        {
            distance = 4;
            corners.Add(new PathCorner(start, 1, 1));
            corners.Add(new PathCorner(start + Vector3.right * distance, 1, 1));
            return true;
        }
    }

    internal static void Run()
    {
        var host = new GameObject("Walker");
        try
        {
            var model = new GameObject("Model").transform;
            model.SetParent(host.transform, false);
            model.localPosition = Vector3.right * .1f;
            model.rotation = Quaternion.Euler(30, 65, 0);
            var character = new CharacterModel();
            Set(character, "_model", model);
            var movement = typeof(MovementAnimator).Assembly;
            var rotator = FormatterServices.GetUninitializedObject(movement.GetType("Timberborn.CharacterMovementSystem.CharacterRotator", true));
            Set(rotator, "_characterModel", character);
            var animator = new MovementAnimator(new AnimatedPathFollower());
            Set(animator, "_characterModel", character);
            Set(animator, "_characterRotator", rotator);
            var navigation = (INavigationService)FormatterServices.GetUninitializedObject(typeof(INavigationService).Assembly
                .GetType("Timberborn.Navigation.NavigationService", true));
            var follower = new PathFollower(navigation, animator, host.transform);
            var walker = Empty<Walker>();
            var start = Activator.CreateInstance(typeof(Walker).Assembly.GetType("Timberborn.WalkingSystem.WalkerPathStart", true));
            var mover = Empty<WalkerMover>();
            var citizen = Empty<Citizen>();
            var enterer = Empty<Enterer>();
            Bind(host, walker, start, mover, character, rotator, animator, citizen, enterer);
            Set(walker, "_walkerPathStart", start);
            Set(walker, "_citizen", citizen);
            Set(walker, "_enterer", enterer);
            Set(walker, "_pathCorners", new List<PathCorner>());
            Set(walker, "_tempPathCorners", new List<PathCorner>());
            Set(walker, "<PathFollower>k__BackingField", follower);
            Set(mover, "_walker", walker);
            mover.EnableComponent();
            var owned = new TimberbornOwnedWalker(walker, mover);
            var route = new Route();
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
