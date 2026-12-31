using Observation = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldExposureClassification;
using Entry = Wildfire.Timberborn.Beavers.BeaverExposureHistory.Entry;

namespace Wildfire.Timberborn.Beavers;

// Plan recoveries before calling native code. Missing residents keep their
// history. If several samples name one resident, any continuing exposure wins.
internal sealed class BeaverExposureBatch
{
    private readonly Dictionary<string, Entry> _clearing = new(StringComparer.Ordinal);
    private readonly List<Entry> _recoveries = new();
    private readonly List<Pending> _exposed = new();

    internal void Collect(IReadOnlyList<Observation> samples, BeaverExposureHistory history)
    {
        for (int i = 0; i < samples.Count; i++)
        {
            var sample = samples[i];
            bool smoke = sample.HasRespiratoryExposure;
            bool heat = sample.BurnExposureCells > 0;
            if (smoke || heat) _exposed.Add(new(sample, i, null));

            if (history.Count == 0 || smoke || sample.BeaverId is null) continue;
            if (history.TryFindRecovery(sample.BeaverId, out var entry)) _clearing.TryAdd(sample.BeaverId, entry);
        }

        if (_clearing.Count == 0) return;
        ExcludeContinuingExposure();

        _recoveries.AddRange(_clearing.Values);
        if (_recoveries.Count > 1) _recoveries.Sort(static (a, b) => a.Order.CompareTo(b.Order));
    }

    private void ExcludeContinuingExposure()
    {
        foreach (var pending in _exposed)
        {
            var sample = pending.Sample;
            if (sample.BeaverId is not { } id || !_clearing.TryGetValue(id, out var prior)) continue;
            // Flame alone cannot prolong a smoke penalty.
            if (sample.HasRespiratoryExposure || prior.State.LastVariant == TimberbornBeaverFieldBehaviorVariant.FireHeat)
                _clearing.Remove(id);
        }
    }

    internal IReadOnlyList<Entry> Recoveries => _recoveries;

    // Rank only after recovery callbacks finish. Unseen residents come
    // before tick zero. Break exact ties in original observation order.
    internal readonly record struct Pending(Observation Sample, int Index, uint? LastDecision) : IComparable<Pending>
    {
        public int CompareTo(Pending other)
        {
            int age = Nullable.Compare(LastDecision, other.LastDecision);
            if (age != 0) return age;
            int id = string.CompareOrdinal(Sample.BeaverId, other.Sample.BeaverId);
            return id != 0 ? id : Index.CompareTo(other.Index);
        }
    }

    internal IReadOnlyList<Pending> InDecisionOrder(BeaverExposureHistory history)
    {
        if (_exposed.Count < 2) return _exposed;
        for (int i = 0; i < _exposed.Count; ++i)
        {
            var item = _exposed[i];
            _exposed[i] = item with { LastDecision = history.Find(item.Sample.BeaverId)?.LastDecisionTick };
        }
        _exposed.Sort();
        return _exposed;
    }

    internal void Clear()
    {
        _clearing.Clear();
        _recoveries.Clear();
        _exposed.Clear();
    }
}
