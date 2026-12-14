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
        private readonly List<(BodyWatch Watch, ChangeSignal.Stamp Stamp)> _pending = new();
        private int _turn;
        internal int RecheckedHits { get; private set; }
        internal int Reused { get; private set; }
        internal int Notified { get; private set; }
        internal int Inspected { get; private set; }

        internal void Begin()
        {
            _turn = (_turn + 1) & 15;
            _pending.Clear();
            Reused = Notified = Inspected = RecheckedHits = 0;
        }

        internal bool TryReuse(BodyCheck check, int i, string? specId, bool rechecking)
        {
            // A mixed walk can carry a cloned array after an earlier refresh.
            // The actual slot and native facts still have to match exactly.
            if (i >= _published.Length || !ReferenceEquals(_published[i], check) ||
                _watches[i] is not { } watch) return false;
            if (watch.Dirty)
            {
                // Keep this dirty on a second visit during fallback. A callback
                // during the ensuing read must also survive publication.
                _pending.Add((watch, watch.Observe()));
                Notified++;
                return false;
            }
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
            var plant = prior.Plant!;
            if (!ComponentIdentity.Same(plant.Components, check.Entity.AllComponents)) return false;
            // A yielder can be disabled or reset without an add/decrease.
            // Recheck the mutable values even if no notification arrived.
            for (int n = 0; n < plant.Yielders.Length; n++)
            {
                var yielder = plant.Yielders[n];
                var saved = prior.Body.Yields[n];
                var current = yielder.Yield;
                if (saved.YieldEnabled != yielder.Enabled || saved.ActualAmount != current.Amount ||
                    saved.ActualGoodId != (current.GoodId ?? "")) return false;
            }
            if (rechecking) RecheckedHits++;
            else Reused++;
            return true;
        }

        private static bool Eligible(BodyCheck check) =>
            check.Identity.Ordinary && check.Facts.Plant is { Life: not null, Links.Cut: not null } &&
            check.Facts.Body is { IsHarvestedTree: false, BodyProfile.Known: true } &&
            check.Facts.Body.Inventories.Count == 0;

        internal void Accept(BodyCheck[] bodies)
        {
            foreach (var (watch, stamp) in _pending) watch.Accepted = stamp;
            _pending.Clear();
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
            _pending.Clear();
            foreach (var watch in _watches) watch?.Dispose();
            _published = Array.Empty<BodyCheck>();
            _watches = Array.Empty<BodyWatch?>();
        }
    }
}
#endif
