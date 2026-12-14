#if WILDFIRE_STREAM_PLANTS
namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly PlantStream _stream = new();

    // QA trial. The slot is only an address in an accepted projection. Its
    // exact native bindings and checked material facts must still match.
    private sealed class PlantStream : IDisposable
    {
        private BodyCheck[] _published = Array.Empty<BodyCheck>();
        private BodyWatch?[] _watches = Array.Empty<BodyWatch?>();
        private int _turn;
        internal int Reused { get; private set; }
        internal int Notified { get; private set; }
        internal int Inspected { get; private set; }

        internal void Begin()
        {
            _turn = (_turn + 1) & 15;
            Reused = Notified = Inspected = 0;
        }

        internal bool TryReuse(BodyCheck[] bodies, int i, string? specId)
        {
            if (!ReferenceEquals(_published, bodies) || _watches[i] is not { } watch) return false;
            if (watch.Drain())
            {
                Notified++;
                return false;
            }
            var check = bodies[i];
            var prior = watch.Facts;
            // Revisit one cohort each dispatch even without a notification.
            if ((check.Identity.Id.GetHashCode() & 15) == _turn)
            {
                Inspected++;
                return false;
            }
            if (!ReferenceEquals(check.Facts, prior) || prior.Body.SpecId != specId ||
                !ReferenceEquals(check.Block.Blocks, prior.Blocks) || !check.Block.Placement.Equals(prior.Placement))
                return false;
            Reused++;
            return true;
        }

        private static bool Eligible(BodyCheck check) =>
            check.Identity.Ordinary && check.Facts.Plant is { Life: not null, Links.Cut: not null } &&
            check.Facts.Body is { IsHarvestedTree: false, BodyProfile.Known: true } &&
            check.Facts.Body.Inventories.Count == 0;

        internal void Accept(BodyCheck[] bodies)
        {
            if (ReferenceEquals(_published, bodies)) return;
            // Both sets are Guid sorted. Insertions shift indexes. Keep a
            // subscription only if it is still attached to these exact facts.
            var next = new BodyWatch?[bodies.Length];
            int old = 0;
            for (int i = 0; i < bodies.Length; i++)
            {
                var check = bodies[i];
                while (old < _published.Length && _published[old].Identity.Id.CompareTo(check.Identity.Id) < 0)
                    _watches[old++]?.Dispose();
                BodyWatch? prior = null;
                if (old < _published.Length && _published[old].Identity.Id == check.Identity.Id)
                    prior = _watches[old++];
                if (Eligible(check))
                {
                    if (ReferenceEquals(prior?.Facts, check.Facts))
                    {
                        next[i] = prior;
                        continue;
                    }
                    next[i] = new BodyWatch(check.Facts);
                }
                prior?.Dispose();
            }
            while (old < _watches.Length) _watches[old++]?.Dispose();
            _watches = next;
            _published = bodies;
        }

        public void Dispose()
        {
            foreach (var watch in _watches) watch?.Dispose();
            _published = Array.Empty<BodyCheck>();
            _watches = Array.Empty<BodyWatch?>();
        }
    }
}
#endif
