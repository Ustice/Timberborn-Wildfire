using System.Collections.ObjectModel;

namespace Wildfire.Core;

/// <summary>A read-only copy published by the coordinator. Its identity is stable while its bits match.</summary>
public sealed class PublishedPlane<T> : ReadOnlyCollection<T>
{
    internal PublishedPlane(T[] copy, bool stationary) : base(copy) => FromStationarySnapshot = stationary;

    // Describes the original copy. A reused plane can keep this proof about
    // its own bits even when other planes have since changed.
    internal bool FromStationarySnapshot { get; }
    public ReadOnlySpan<T> Span => (T[])Items;
}
