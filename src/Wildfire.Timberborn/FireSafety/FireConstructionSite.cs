using Timberborn.BaseComponentSystem;
using Timberborn.BlockingSystem;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.ConstructionSites;
using Timberborn.StatusSystem;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.FireSafety;

// No saved closure flag: derive danger from restored fire fields and retain native pause independently.
public sealed class FireConstructionSite : BaseComponent, IAwakableComponent, IPostInitializableEntity,
    IDeletableEntity, IUnfinishedStateListener, IConstructionSiteValidator
{
    private readonly ConstructionFireSafety _safety;
    private BlockObject _block = null!;
    private ConstructionFireBlock _closure = null!;
    private StatusToggle _status = null!;
    private StatusToggle _offline = null!;
    public FireConstructionSite(ConstructionFireSafety safety) => _safety = safety;
    public event EventHandler? ValidationStateChanged;
    // Native IsOn consults this synchronously, including before the first update after reload.
    public bool IsValid => _safety.ConstructionAllowed(this);
    public bool IsModelValid => true;
    public void Validate() => _safety.Dirty();
    public void Awake() => _block = GetComponent<BlockObject>();

    public void PostInitializeEntity()
    {
        _closure = new ConstructionFireBlock(GetComponent<BlockableObject>());
        _status = StatusToggle.CreatePriorityStatusWithFloatingIcon("WildfireBurningStatus",
            "Construction waits for fire to cool", delayInHours: 0f);
        _offline = StatusToggle.CreatePriorityStatus("WildfireBurningStatus",
            "Construction waiting for Wildfire. Check Heat view for details.");
        GetComponent<StatusSubject>().RegisterStatus(_status);
        GetComponent<StatusSubject>().RegisterStatus(_offline);
    }

    internal bool NeedsBlock(bool enabled, FireFieldObservation? field)
    {
        if (!enabled || !_block || !_block.Positioned || !_block.IsUnfinished) return false;
        if (field is null) return true; // Hold construction until the restored world is observable.
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        return TimberbornEntityComponentCells.OccupiedCoordinates(_block)
            .Where(cell => TimberbornEntityComponentCells.IsInsideGrid(cell, grid))
            .Any(cell => ConstructionFireBlock.Dangerous(field.Cells[grid.ToIndex(cell.x, cell.y, cell.z)]));
    }

    internal void Apply(bool blocked, bool observed)
    {
        // Native exit runs before the state changes. Retire on the next guarded
        // review so we release our token and statuses even if the site was hot.
        if (!_block || !_block.IsUnfinished) _safety.Remove(this);
        _offline.Toggle(blocked && !observed);
        _status.Toggle(blocked && observed);
        if (_closure.Blocked == blocked) return;
        _closure.SetBlocked(blocked);
        ValidationStateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void OnEnterUnfinishedState() => _safety.Add(this, _block);
    public void OnExitUnfinishedState() => _safety.Dirty();
    public void DeleteEntity() => _safety.Remove(this);
}
