using System.Reflection;
using Timberborn.CharacterMovementSystem;
using Timberborn.Navigation;

namespace Wildfire.Timberborn.Compatibility;

// Walker.PathCorners includes the journey so far. PathFollower advances an
// index into that list, starting at 1. Read it synchronously before movement.
internal sealed class NativeWalkProgress
{
    private static readonly Lazy<NativeWalkProgress> Shared = new(() => new());
    internal static NativeWalkProgress Instance => Shared.Value;

    private readonly FieldInfo _path;
    private readonly FieldInfo _next;

    private NativeWalkProgress()
    {
        TimberbornOwnedWalker.Verify();
        _path = Field("_pathCorners", typeof(IReadOnlyList<PathCorner>));
        _next = Field("_nextCornerIndex", typeof(int));
    }

    private static FieldInfo Field(string name, Type type)
    {
        var field = typeof(PathFollower).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field is null || field.FieldType != type || field.IsInitOnly)
            throw new InvalidOperationException($"Native walking progress field changed: {name}.");
        return field;
    }

    internal (IReadOnlyList<PathCorner> Path, int Next)? Read(PathFollower follower)
    {
        if (_path.GetValue(follower) is not IReadOnlyList<PathCorner> path) return null;
        int next = (int)_next.GetValue(follower)!;
        if (next < 1 || next > path.Count)
            throw new InvalidOperationException("Native path progress is outside the reviewed range.");
        return (path, next);
    }
}
