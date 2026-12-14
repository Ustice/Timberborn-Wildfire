using System.Threading;

namespace Wildfire.Timberborn.Runtime;

// Capture a stamp before reading the source. Keep it only if the read
// succeeds. Each reader owns its stamp, so a second reader or a retry
// cannot consume somebody else's notification.
internal sealed class ChangeSignal
{
    private long _revision;

    internal void Notify() => Interlocked.Increment(ref _revision);
    internal Stamp Observe() => new(this, Volatile.Read(ref _revision));

    internal readonly struct Stamp
    {
        private readonly ChangeSignal _source;
        private readonly long _revision;

        internal Stamp(ChangeSignal source, long revision)
            => (_source, _revision) = (source, revision);

        internal bool Matches(ChangeSignal source) =>
            ReferenceEquals(source, _source) && Volatile.Read(ref source._revision) == _revision;
    }
}
