using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Consequences;

/// <summary>One completed builder job. The adapter still holds the delivered goods.
/// The original finished construction inventory is never a source of payment.</summary>
internal sealed class CompletedHomeRepair
{
    private readonly TimberbornBurnDamageTargetKey _key;
    private readonly Guid _home;
    private readonly string _template;
    private readonly string _instanceName;
    private readonly TimberbornBurnDamageResourceStack[] _delivered;
    private readonly Action _consume;
    private bool _spent;

    internal CompletedHomeRepair(Guid home, string template,
        IEnumerable<TimberbornBurnDamageResourceStack> delivered, Action consume)
    {
        _key = new(TimberbornBurnDamageIdentity.ForEntity(home, NativeBurnTargetFamily.Structure));
        _home = home;
        _template = template;
        _instanceName = template + "(Clone)";
        _delivered = delivered.OrderBy(s => s.ResourceId, StringComparer.Ordinal).ToArray();
        _consume = consume ?? throw new ArgumentNullException(nameof(consume));
    }

    // TemplateSpec supplies the blueprint name. Retained damage uses the live
    // block name, which Unity normally suffixes. Keep the saved identity intact.
    internal bool MatchesHome(string specId) =>
        (specId == _template || specId == _instanceName) && RebuildTemplates.Classify(_template) == RebuildKind.Housing;

    // The builder can wait through a membership change or renewed fire.
    // Never bill a neighboring occupant, a hidden slot or an inventory composite.
    internal FireSimMaterialHandoffBatch? Plan(FireSimSnapshot field, TimberbornNativeMaterialRegistry registry,
        TimberbornBurnDamageService damage)
    {
        if (_spent || field.PendingChanges.Length != 0 ||
            !damage.TryGetState(_key, out var state) || state.DamageTaken == 0 ||
            !MatchesHome(state.SpecId)) return null;

        var bill = damage.CaptureOwnedProfile(_key).ConstructionResources;
        if (bill.Count == 0 || !_delivered.SequenceEqual(bill.OrderBy(s => s.ResourceId, StringComparer.Ordinal)))
            return null;

        var requests = new List<FireSimMaterialHandoffRequest>(state.OwnedCellIndices.Count);
        foreach (int i in state.OwnedCellIndices)
        {
            var cell = registry.ResolveCell(i);
            if (cell.Owner is not { } owner || owner.EntityId != _home || cell.HasSameEntityStorageComposite ||
                cell.Profile.MaterialClass != WildfireMaterialClass.Building ||
                field.TargetIds[i] != owner.TargetId || field.SlotIds[i] != owner.SlotId ||
                PackedCell.BurningLevel(field.Cells[i]) != 0 || PackedCell.Heat(field.Cells[i]) >= 5) return null;
            requests.Add(FireSimMaterialHandoffRequest.Rebuild(i, new(owner.TargetId, owner.SlotId), cell.Definition()));
        }
        return requests.Count == 0 ? null : new(checked(field.MaterialAuthority.LastAttemptToken + 1), requests);
    }

    internal void Commit(TimberbornBurnDamageService damage)
    {
        if (_spent) throw new InvalidOperationException("A repair payment was already committed.");
        _spent = true;
        _consume();
        damage.CompleteHomeRepair(_key, this);
    }
}

public sealed partial class TimberbornBurnDamageService
{
    // The material receipt precedes this step's combustion deltas. A home
    // that catches again on the same step will accrue damage normally.
    internal void CompleteHomeRepair(TimberbornBurnDamageTargetKey key, CompletedHomeRepair order)
    {
        var state = _states[key];
        if (state.DamageTaken <= 0 || !order.MatchesHome(state.SpecId))
            throw new InvalidOperationException("The damaged home no longer matches the approved repair.");
        UpdateState(state with { DamageTaken = 0, LastDamagedTick = 0 });
    }
}
