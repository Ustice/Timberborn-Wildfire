using Observation = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldExposureClassification;
using History = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorStateEntry;

namespace Wildfire.Timberborn.Beavers;

// Plan recoveries before calling native code. Missing residents keep their
// history. If several samples name one resident, any continuing exposure wins.
internal sealed class BeaverExposureBatch
{
    private readonly Dictionary<string, bool> _continuing = new(StringComparer.Ordinal);
    private readonly List<History> _recoveries = new();
    private readonly List<Pending> _exposed = new();

    internal void Collect(IReadOnlyList<Observation> samples, Dictionary<string, History> history)
    {
        for (int i = 0; i < samples.Count; i++)
        {
            var sample = samples[i];
            bool smoke = sample.HasRespiratoryExposure;
            bool heat = sample.BurnExposureCells > 0;
            if (smoke || heat) _exposed.Add(new(sample, i, null));

            if (history.Count == 0 || sample.BeaverId is null || !history.TryGetValue(sample.BeaverId, out var prior))
                continue;
            if (!prior.IsExposed && prior.ConsecutiveExposedSamples <= 0 && prior.ConsecutiveFireHeatExposedSamples <= 0)
                continue;

            // Flame alone cannot prolong a smoke penalty.
            if (smoke || heat && prior.LastVariant == TimberbornBeaverFieldBehaviorVariant.FireHeat)
                _continuing[sample.BeaverId] = true;
            else
                _continuing.TryAdd(sample.BeaverId, false);
        }

        if (_continuing.Count == 0) return;
        foreach (var prior in history.Values)
            if (_continuing.TryGetValue(prior.BeaverId, out bool exposed) && !exposed)
                _recoveries.Add(prior);
    }

    internal IReadOnlyList<History> Recoveries => _recoveries;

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

    internal IReadOnlyList<Pending> InDecisionOrder(Dictionary<string, History> history)
    {
        if (_exposed.Count < 2) return _exposed;
        for (int i = 0; i < _exposed.Count; ++i)
        {
            var item = _exposed[i];
            if (history.TryGetValue(item.Sample.BeaverId, out var prior))
                _exposed[i] = item with { LastDecision = prior.LastDecisionTick };
        }
        _exposed.Sort();
        return _exposed;
    }

    internal void Clear()
    {
        _continuing.Clear();
        _recoveries.Clear();
        _exposed.Clear();
    }
}
