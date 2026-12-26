using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Runtime;

// The same component can appear through several cells or both native and
// Unity lookups. A runtime hash selects a bucket, never the component itself.
internal sealed class NativeReference<T> : IEqualityComparer<T> where T : class
{
    internal static readonly NativeReference<T> Instance = new();

    public bool Equals(T? x, T? y) => ReferenceEquals(x, y);
    public int GetHashCode(T component) => RuntimeHelpers.GetHashCode(component);
}
