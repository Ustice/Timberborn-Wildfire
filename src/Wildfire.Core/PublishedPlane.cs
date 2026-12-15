using System.Collections.ObjectModel;

namespace Wildfire.Core;

// Only the coordinator's private clone belongs here. Observers can keep this
// view across steps. Internal scans can read it without virtual calls per cell.
internal sealed class PublishedPlane<T> : ReadOnlyCollection<T>
{
    internal PublishedPlane(T[] copy, bool stationary) : base(copy) => FromStationarySnapshot = stationary;

    // Describes the original copy. A reused plane can keep this proof about
    // its own bits even when other planes have since changed.
    internal bool FromStationarySnapshot { get; }
    internal ReadOnlySpan<T> Span => (T[])Items;
}
