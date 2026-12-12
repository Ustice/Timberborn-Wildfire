using System.Reflection;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;
using Timberborn.WalkingSystem;

namespace Wildfire.Timberborn.Compatibility;

/// <summary>Stops a reviewed native walker without leaving its destination and path out of sync.</summary>
public sealed class TimberbornOwnedWalker
{
    private readonly Walker _walker;
    private readonly WalkerMover _mover;
    private bool _pausedByOwner;
    private static readonly Lazy<MethodInfo> StopMethod = new(VerifyNativeStop);
    private static readonly Lazy<FieldInfo> DestinationField = new(VerifyDestinationField);
    internal IDestination? CurrentDestination => (IDestination?)DestinationField.Value.GetValue(_walker);

    public TimberbornOwnedWalker(Walker walker, WalkerMover mover) { _walker = walker; _mover = mover; }
    public static void Verify() => _ = StopMethod.Value;

    /// <summary>Safe inside StartedNewPath: disable the late mover, retaining the path FindPath still reads.</summary>
    public void RejectRoute()
    {
        Verify();
        if (!_mover.Enabled) return;
        _mover.DisableComponent();
        _pausedByOwner = true;
    }
    /// <summary>Call after GoTo/RefreshPath returns, never inside a normally returning StartedNewPath callback.</summary>
    public void Stop()
    {
        RejectRoute();
        StopMethod.Value.Invoke(_walker, null);
    }
    /// <summary>Only after an owned validated launch, or after a successful stop when releasing to native roots.</summary>
    public void ReleasePause()
    {
        if (!_pausedByOwner) return;
        _mover.EnableComponent();
        _pausedByOwner = false;
    }
    private static FieldInfo VerifyDestinationField()
    {
        Verify();
        var field = typeof(Walker).GetField("_currentDestination", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field?.FieldType != typeof(IDestination) || field.IsStatic)
            throw new InvalidOperationException("Native Walker destination identity field changed.");
        return field;
    }
    private static MethodInfo VerifyNativeStop()
    {
        string managed = Path.GetDirectoryName(typeof(Walker).Assembly.Location)!;
        if (Identify(managed, WalkingSystem, CharacterMovementSystem, BaseComponentSystem, TickSystem) == NativeBuild.Unknown)
            throw new InvalidOperationException("Native owned-walk stopping is not reviewed for this Timberborn build.");
        var method = typeof(Walker).GetMethod("StopMoving", BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, types: Type.EmptyTypes, modifiers: null);
        if (method is null || method.ReturnType != typeof(void))
            throw new InvalidOperationException("Native Walker.StopMoving signature changed.");
        return method;
    }
}
