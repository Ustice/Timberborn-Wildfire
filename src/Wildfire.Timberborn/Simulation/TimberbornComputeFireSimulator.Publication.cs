namespace Wildfire.Timberborn.Simulation;

public sealed partial class TimberbornComputeFireSimulator
{
    // Staging uses the null surface. Publish only after the owned world and native
    // consequences have been validated, while the runtime still gates dispatch.
    internal void PublishVisualSurface(ITimberbornGpuVisualFieldSurface surface)
    {
        ThrowIfDisposed();
        _step.ThrowIfSnapshotInProgress();
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        if (ReferenceEquals(surface, NullTimberbornGpuVisualFieldSurface.Instance) ||
            !ReferenceEquals(_visualFieldSurface, NullTimberbornGpuVisualFieldSurface.Instance) || surface.State.IsBound)
            throw new InvalidOperationException("Owned visual publication requires an unpublished simulator and an unbound native surface.");
        if (!TimberbornAutoDispatchPolicy.IsAllowedCellCount(Grid.CellCount))
            throw new InvalidOperationException("Owned visual publication exceeds the supported grid size.");
        _visualFieldBindingLifecycle?.Unbind();
        _visualFieldSurface = surface;
        _visualFieldBindingLifecycle = new(surface, _visualFields, _readTransportFields, _materialFields, Grid, VisualFieldStrideBytes);
        // A failed staged simulator is disposed by its initializer. Its lifecycle owns
        // cleanup even when a callback throws after publishing the binding.
        _visualFieldBindingLifecycle.Bind();
        _visualFieldBindingLifecycle.MarkUpdated(_step.CurrentTick);
    }
}
