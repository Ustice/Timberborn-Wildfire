namespace Wildfire.Timberborn.Consequences;

public enum OwnedPresentationResult { NotLive, Applied, AlreadySatisfied, Unavailable }

/// <summary>Only presentation rehydration; no yield, inventory, harvest, drying, or death operation is exposed.</summary>
public interface ITimberbornOwnedPresentationApi
{
    OwnedPresentationResult Rehydrate(Guid entityId, NativeBurnTargetFamily family, OwnedCharredPresentation desired);
}

public sealed partial class TimberbornOwnedDeltaConsumer
{
    public IReadOnlyList<OwnedPresentationResult> RehydratePresentation(ITimberbornOwnedPresentationApi presentation)
    {
        if (presentation is null) throw new ArgumentNullException(nameof(presentation));
        // Replay needs live presence just like staging. A save still reads the
        // full history independently, even if no presentation has changed.
        var history = _guard.CaptureAtRest(CopyStagedHistoryDuringCapture);
        var results = new List<OwnedPresentationResult>();
        // Keep the restored owner identities only if every callback completes
        // and the sinks still report the same durable presentation.
        var plan = history;
        _planningHistory = null;
        _consuming = true;
        try
        {
            foreach (var progress in history.NaturalRows)
            {
                if (progress.DesiredPresentation == OwnedCharredPresentation.None) continue;
                var owner = history.RequireOwner(progress.EntityId);
                if (owner.Retention != OwnedBodyRetention.RetainedBody) continue;

                var result = presentation.Rehydrate(progress.EntityId, owner.Family, progress.DesiredPresentation);
                if (!Enum.IsDefined(typeof(OwnedPresentationResult), result)) throw new InvalidOperationException("Invalid presentation receipt.");
                if (owner.Family == NativeBurnTargetFamily.Tree) _trees.RecordRehydratedPresentation(owner, result);
                else _crops.RecordRehydratedPresentation(owner, result);

                // A legacy leftover visual without a physical leftover receipt
                // can become a burned body when the renderer acknowledges it.
                if (plan is not null && CaptureProgress(owner).DesiredPresentation != progress.DesiredPresentation)
                    plan = null;
                results.Add(result);
            }
            _planningHistory = plan;
            return results.ToArray();
        }
        finally { _consuming = false; }
    }
}
