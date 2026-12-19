using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.CharacterNavigation;
using Timberborn.BonusSystem;
using System.Collections.Immutable;
using Timberborn.TimbermeshAnimations;
using Timberborn.TickSystem;
using System.Runtime.Serialization;
using Timberborn.CharacterModelSystem;
using Timberborn.CharacterMovementSystem;
using Timberborn.EnterableSystem;
using Timberborn.GameDistricts;
using Timberborn.Navigation;
using Timberborn.WalkingSystem;
using UnityEngine;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Supply straight dry paths. WalkerMover owns the actual transform changes.
// No rendered model is required to measure travel.
internal sealed class WalkRig
{
    internal static void BindFlatTerrain(Navigator navigator) => Set(navigator, "_blockService", EmptyBlocks());

    internal static IBlockService EmptyBlocks(Vector3Int? size = null)
    {
        var blocks = FormatterServices.GetUninitializedObject(typeof(IBlockService).Assembly.GetType("Timberborn.BlockSystem.BlockService", true));
        var array = blocks.GetType().GetField("_blocks", BindingFlags.NonPublic | BindingFlags.Instance).FieldType;
        var provider = typeof(WalkRig).GetMethod(nameof(Defaults), BindingFlags.Static | BindingFlags.NonPublic)
            .MakeGenericMethod(array.GenericTypeArguments[0]).Invoke(null, null);
        Set(blocks, "_blocks", Activator.CreateInstance(array, size ?? new Vector3Int(9, 9, 5), provider));
        return (IBlockService)blocks;
    }

    private static Func<T> Defaults<T>() => () => default;

    private readonly INavigationService navigation;
    internal bool At(float x)
    {
        var here = Model.parent.position;
        return navigation.InStoppingProximity(here, new Vector3(x, here.y, here.z));
    }
    internal readonly Transform Model;
    internal readonly Walker Walker;
    internal readonly WalkerMover Mover;
    private sealed class AnimationSink : IAnimatorController
    {
        public IEnumerable<string> AnimationNames => Array.Empty<string>();
        public bool HasParameter(string name) => true;
        public void SetFloat(string name, float value) { }
        public void SetBool(string name, bool state) { }
        public void Enable() { }
        public void Disable() { }
    }

    internal sealed class Route : IDestination
    {
        private readonly float x;
        internal Route(float x) => this.x = x;
        public bool FindPath(Vector3 start, List<PathCorner> corners, out float distance)
        {
            distance = Math.Abs(x - start.x);
            corners.Add(new PathCorner(start, 1, 1));
            corners.Add(new PathCorner(new Vector3(x, start.y, start.z), 1, 1));
            return true;
        }
    }

    internal static WalkRig Dry(GameObject host, out WalkerSpeedManager speed, params object[] parts)
    {
        var perks = Empty<BonusTypeSpecService>();
        Set(perks, "_specs", ImmutableArray.Create(new BonusTypeSpec { Id = "MovementSpeed", MinimumValue = .1f, MaximumValue = 2 }));
        var bonus = new BonusManager(perks);
        speed = new WalkerSpeedManager(BenchColumn.DryLane(), perks);
        var spec = Activator.CreateInstance(typeof(WalkerSpeedManager).Assembly.GetType("Timberborn.WalkingSystem.WalkerSpeedManagerSpec", true));
        Set(spec, "<BaseWalkingSpeed>k__BackingField", 2.7f);
        Set(spec, "<BaseSlowedSpeed>k__BackingField", 1.35f);
        var rig = new WalkRig(host, parts.Concat(new object[] { bonus, speed, spec }).ToArray());
        bonus.Awake();
        speed.Awake();
        return rig;
    }

    internal WalkRig(GameObject host, params object[] parts)
    {
        var model = new GameObject("Model").transform;
        model.SetParent(host.transform, false);
        var character = new CharacterModel();
        Set(character, "_model", model);
        var movement = typeof(MovementAnimator).Assembly;
        var rotator = FormatterServices.GetUninitializedObject(movement.GetType("Timberborn.CharacterMovementSystem.CharacterRotator", true));
        Set(rotator, "_characterModel", character);
        var animator = new MovementAnimator(new AnimatedPathFollower());
        Set(animator, "_characterModel", character);
        Set(animator, "_characterRotator", rotator);
        navigation = (INavigationService)FormatterServices.GetUninitializedObject(typeof(INavigationService).Assembly
            .GetType("Timberborn.Navigation.NavigationService", true));
        var follower = new PathFollower(navigation, animator, host.transform);
        var walker = Empty<Walker>();
        var start = Activator.CreateInstance(typeof(Walker).Assembly.GetType("Timberborn.WalkingSystem.WalkerPathStart", true));
        var mover = Empty<WalkerMover>();
        var citizen = Empty<Citizen>();
        var enterer = Empty<Enterer>();
        var target = Empty<CharacterAnimator>();
        Set(target, "_animatorController", new AnimationSink());
        Set(animator, "_characterAnimator", target);
        var spec = Activator.CreateInstance(movement.GetType("Timberborn.CharacterMovementSystem.MovementAnimatorSpec", true));
        Set(spec, "<AnimationSpeedScale>k__BackingField", 1f);
        Set(animator, "_movementAnimatorSpec", spec);
        var ticks = FormatterServices.GetUninitializedObject(typeof(ITickService).Assembly.GetType("Timberborn.TickSystem.TickService", true));
        Set(ticks, "<TickIntervalInSeconds>k__BackingField", .6f);
        Set(mover, "_tickService", ticks);
        Bind(host, parts.Concat(new object[] { walker, start, mover, character, rotator, animator, citizen, enterer, target }).ToArray());
        Set(walker, "_walkerPathStart", start);
        Set(walker, "_citizen", citizen);
        Set(walker, "_enterer", enterer);
        Set(walker, "_pathCorners", new List<PathCorner>());
        Set(walker, "_tempPathCorners", new List<PathCorner>());
        Set(walker, "<PathFollower>k__BackingField", follower);
        mover.Awake();
        mover.EnableComponent();
        Model = model;
        Walker = walker;
        Mover = mover;
    }

    internal void Advance(float goal)
    {
        Walker.Tick();
        if (Walker.Stopped()) Walker.GoTo(new Route(goal));
        Mover.Tick();
    }
}
