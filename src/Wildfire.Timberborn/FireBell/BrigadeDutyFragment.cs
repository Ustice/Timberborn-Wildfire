using Timberborn.BaseComponentSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.WorkSystem;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

// The native carrying line describes freight. A brigade bucket belongs to the
// worker's equipment inventory, even when their normal job is hauling.
public sealed class BrigadeDutyFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    public BrigadeDutyFragment(ILoc loc) => _loc = loc;

    private VisualElement _root = null!;
    private Label _label = null!;
    private BorrowedDutyExecutor? _duty;
    private Worker? _worker;
    private string? _shown;

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireBrigade");
        _label = FirePanel.Text();
        _label.name = "WildfireBrigadeDuty";
        _root.Add(_label);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _duty = entity.GetComponent<BorrowedDutyExecutor>();
        _worker = entity.GetComponent<Worker>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _worker = null;
        _duty = null;
        _shown = null;
        _root.style.display = DisplayStyle.None;
        _label.text = "";
    }

    public void UpdateFragment()
    {
        if (_duty is null && _worker is null) return;
        var key = CurrentDuty();
        if (key == _shown) return;
        _shown = key;
        _root.style.display = key is null ? DisplayStyle.None : DisplayStyle.Flex;
        _label.text = key is null ? "" : _loc.T(key);
    }

    private string? CurrentDuty()
    {
        if (_duty is { } duty && duty)
        {
            if (duty.CarriesBucket && duty.NativeExecutionOwned)
                return BucketMessage(duty.Phase, duty.WaterStock == 1);
            if (duty.HasPendingBucket) return "Wildfire.Brigade.Holding";
        }
        return _worker is { } worker && worker && worker.Employed && worker.Workplace &&
            worker.Workplace.GetComponent<FireBellStation>() ? "Wildfire.Brigade.Keeper" : null;
    }

    internal static string? BucketMessage(BorrowedDutyPhase phase, bool full) => phase switch
    {
        BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit when !full => "Wildfire.Brigade.Fetch",
        BorrowedDutyPhase.ApproachingFire or BorrowedDutyPhase.AwaitingApplication when full => "Wildfire.Brigade.Deliver",
        BorrowedDutyPhase.Returning => full ? "Wildfire.Brigade.ReturnWater" : "Wildfire.Brigade.Return",
        _ => null
    };
}
