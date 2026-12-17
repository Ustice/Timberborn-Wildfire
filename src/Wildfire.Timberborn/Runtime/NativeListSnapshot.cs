using System.Linq.Expressions;
using System.Reflection;
using Timberborn.Common;

namespace Wildfire.Timberborn.Runtime;

// A membership shortcut only. The state of every member is still live.
// Both Timberborn lists are edited through List<T> on the settled thread.
// Keep the actual sequence for changed lists, unknown runtimes and audits.
internal sealed class NativeListSnapshot<T> where T : class
{
    private readonly record struct Stamp(List<T>? Source, int Version)
    {
        internal bool Matches(Stamp other) =>
            Source is not null && ReferenceEquals(Source, other.Source) && Version == other.Version;
    }

    private static readonly Func<ReadOnlyList<T>, Stamp>? ReadStamp = TryCreateReader();
    private readonly Stamp _stamp;
    internal T[] Items { get; }

    internal NativeListSnapshot(ReadOnlyList<T> current)
    {
        _stamp = ReadStamp?.Invoke(current) ?? default;
        Items = current.ToArray();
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

    internal int CommonPrefixLength(ReadOnlyList<T> current)
    {
        int limit = Math.Min(Items.Length, current.Count);
        int index = 0;
        while (index < limit && ReferenceEquals(Items[index], current[index])) index++;
        return index;
    }

    private bool SameReferences(ReadOnlyList<T> current) => CommonPrefixLength(current) == Items.Length;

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
            if (!ReferenceEquals(initial.Source, sample)) return null;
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
