namespace Wildfire.Timberborn.Runtime;

// Private to one native membership. A refresh must leave the previous
// checks intact through fallback, final validation and any QA comparisons.
internal sealed class NativeCheckBuffer<T> where T : class
{
    private T[]? _published;
    private object? _dispatch;
    private T[]? _spare;

    internal T[] CopyForRefresh(T[] current)
    {
        var copy = _spare;
        _spare = null;
        if (copy is null || copy.Length != current.Length) return (T[])current.Clone();
        Array.Copy(current, copy, current.Length);
        return copy;
    }

    // Only a later dispatch can retire these rows. Independent reads
    // (including saves) may leave observers pointing at the last dispatch.
    internal void Publish(T[] current, object? dispatch)
    {
        if (dispatch is not null && !ReferenceEquals(dispatch, _dispatch) &&
            _published is { } prior && !ReferenceEquals(prior, current))
        {
            Array.Clear(prior, 0, prior.Length);
            _spare = prior;
        }
        _published = dispatch is null ? null : current;
        _dispatch = dispatch;
    }
}
