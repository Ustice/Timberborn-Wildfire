using Timberborn.TemplateAttachmentSystem;

namespace Wildfire.Timberborn.FireResponse.Presentation;

/// <summary>Transient presentation state; native executor ownership remains the only duty authority.</summary>
internal sealed class WardenGearVisibility
{
    private readonly Func<TemplateAttachmentVisibilityToggle[]> _create;
    private readonly Action<Exception> _reportFailure;
    private TemplateAttachmentVisibilityToggle[]? _toggles;
    private bool _visible;
    internal bool Visible => _visible;
    private bool _failed;

    internal WardenGearVisibility(Func<TemplateAttachmentVisibilityToggle[]> create, Action<Exception> reportFailure)
    {
        _create = create;
        _reportFailure = reportFailure;
    }

    internal void Observe(bool ownsExecutor, WardenPhase phase, bool alive)
    {
        if (_failed) return;
        bool visible = ownsExecutor && alive && phase is WardenPhase.Fetching or WardenPhase.Approaching or
            WardenPhase.Applying or WardenPhase.AwaitingApplication or WardenPhase.Retargeting or WardenPhase.Returning;
        if (visible == _visible) return;
        try
        {
            _toggles ??= _create();
            foreach (var part in _toggles)
                if (visible) part.Show();
                else part.Hide();
            _visible = visible;
        }
        catch (Exception error)
        {
            _failed = true;
            // Rendering callbacks can fail after changing native visibility. Never retry an
            // uncertain creation every frame, and never let presentation abort worker logic.
            foreach (var part in _toggles ?? Array.Empty<TemplateAttachmentVisibilityToggle>())
            {
                try { part.Hide(); }
                catch { /* Continue hiding the remaining parts. */ }
            }
            _visible = false;
            _reportFailure(error);
        }
    }
}
