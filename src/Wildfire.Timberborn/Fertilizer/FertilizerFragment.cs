using Timberborn.BaseComponentSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Fertilizer;

/// <summary>Show the actual private inventory and current work without exposing diagnostic state.</summary>
public sealed class FertilizerFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly NativeResourceCoordinator _resources;
    private VisualElement _root = null!;
    private Label _stock = null!, _status = null!;
    private FertilizerSatchel? _satchel;
    private FertilizerExecutor? _job;
    private FertilizerRecoveryExecutor? _recovery;

    public FertilizerFragment(ILoc loc, NativeResourceCoordinator resources)
    { _loc = loc; _resources = resources; }

    public VisualElement InitializeFragment()
    {
        _root = new VisualElement { name = "WildfireFertilizer" };
        _root.style.paddingLeft = 8; _root.style.paddingRight = 8;
        _root.style.paddingTop = 6; _root.style.paddingBottom = 6;
        _stock = new Label(); _status = new Label();
        _stock.style.whiteSpace = WhiteSpace.Normal;
        _status.style.whiteSpace = WhiteSpace.Normal;
        _root.Add(_stock); _root.Add(_status);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _satchel = entity.GetComponent<FertilizerSatchel>();
        _job = entity.GetComponent<FertilizerExecutor>();
        _recovery = entity.GetComponent<FertilizerRecoveryExecutor>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _satchel = null; _job = null; _recovery = null;
        _root.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (_satchel is null || !_satchel || _job is null || !_job)
        { ClearFragment(); return; }
        int amount = _satchel.Inventory.AmountInStock(FertilizerSatchelStock.GoodId);
        bool active = _job.Phase is FertilizerJobPhase.Fetching or FertilizerJobPhase.Approaching or FertilizerJobPhase.Ready;
        if (amount == 0 && !active) { _root.style.display = DisplayStyle.None; return; }
        _root.style.display = DisplayStyle.Flex;
        _stock.text = _loc.T("Wildfire.Fertilizer.Carried", amount);
        string key = _resources.IsIndeterminate ? "Wildfire.Resources.Recovery" :
            _recovery is not null && _recovery && _recovery.Active ? "Wildfire.Fertilizer.Returning" :
            _job.Phase switch
            {
                FertilizerJobPhase.Fetching => "Wildfire.Fertilizer.Fetching",
                FertilizerJobPhase.Approaching when _job.Planting => "Wildfire.Fertilizer.Sowing",
                FertilizerJobPhase.Approaching => "Wildfire.Fertilizer.Approaching",
                FertilizerJobPhase.Ready => "Wildfire.Fertilizer.Applying",
                _ => "Wildfire.Fertilizer.Retained",
            };
        _status.text = _loc.T(key);
    }
}
