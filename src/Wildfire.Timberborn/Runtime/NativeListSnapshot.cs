using System.Linq.Expressions;
using System.Reflection;
using Timberborn.Common;

namespace Wildfire.Timberborn.Runtime;

// A membership shortcut only. The state of every member is still live.
// Both Timberborn lists are edited through List<T> on the settled thread.
// Keep the actual sequence for changed lists, unknown runtimes and audits.
internal sealed class NativeListSnapshot<T> where T : class
{
    internal readonly struct Stamp
    {
        private readonly List<T>? _source;
        private readonly int _version;
        public Stamp(List<T> source, int version) => (_source, _version) = (source, version);

        internal T[]? CopyItems() => _source?.ToArray();
        internal bool Available => _source is not null;
        internal bool From(List<T> source) => ReferenceEquals(_source, source);
        internal bool Matches(Stamp other) =>
            Available && ReferenceEquals(_source, other._source) && _version == other._version;
    }

    private static readonly Func<ReadOnlyList<T>, Stamp>? ReadStamp = TryCreateReader();
    private readonly Stamp _stamp;
    internal T[] Items { get; }

    // A caller that can repeat the native lookup on a miss needs only a
    // revision. An unavailable stamp never matches, even another default.
    internal static Stamp Revision(ReadOnlyList<T> current) => ReadStamp?.Invoke(current) ?? default;

    internal NativeListSnapshot(ReadOnlyList<T> current)
    {
        _stamp = Revision(current);
        // The native view enumerates without exposing its size to LINQ.
        // Copy the probed list in one allocation when its layout is known.
        Items = _stamp.CopyItems() ?? current.ToArray();
    }

    internal bool Matches(ReadOnlyList<T> current)
    {
        if (Items.Length != current.Count) return false;
        if (ReadStamp is null || !_stamp.Matches(ReadStamp(current))) return SameReferences(current);
#if WILDFIRE_VERIFY_PROJECTION
        if (!SameReferences(current))
            throw new InvalidOperationException("Native list changed without a revision.");
        Interlocked.Increment(ref _verifiedHits);
#endif
        return true;
    }

#if WILDFIRE_VERIFY_PROJECTION
    private static long _verifiedHits;
    internal static long VerifiedHits => Interlocked.Read(ref _verifiedHits);
#endif

    private bool SameReferences(ReadOnlyList<T> current)
    {
        for (int i = 0; i < Items.Length; i++)
            if (!ReferenceEquals(Items[i], current[i])) return false;
        return true;
    }

    // Private layout is optional. Probe the closed generic type once. The
    // source identity matters even when two equal-sized lists share a version.
    private static Func<ReadOnlyList<T>, Stamp>? TryCreateReader()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var source = typeof(ReadOnlyList<T>).GetField("_list", flags);
        var version = typeof(List<T>).GetField("_version", flags);
        if (source?.FieldType != typeof(List<T>) || version?.FieldType != typeof(int)) return null;
        try
        {
            var view = Expression.Parameter(typeof(ReadOnlyList<T>));
            var list = Expression.Field(view, source);
            var ctor = typeof(Stamp).GetConstructor(new[] { typeof(List<T>), typeof(int) });
            if (ctor is null) return null;
            var read = Expression.Lambda<Func<ReadOnlyList<T>, Stamp>>(
                Expression.New(ctor, list, Expression.Field(list, version)), view).Compile();
            var sample = new List<T> { null!, null! };
            var initial = read(sample.AsReadOnlyList());
            if (!initial.From(sample)) return null;
            sample[0] = null!;
            var replaced = read(sample.AsReadOnlyList());
            if (replaced.Matches(initial)) return null;
            sample.Reverse();
            var reversed = read(sample.AsReadOnlyList());
            if (reversed.Matches(replaced)) return null;
            sample.RemoveAt(0);
            sample.Add(null!);
            return read(sample.AsReadOnlyList()).Matches(reversed) ? null : read;
        }
        catch (Exception error) when (error is NotSupportedException or MemberAccessException or ArgumentException)
        {
            return null;
        }
    }
}
