using Timberborn.BaseComponentSystem;
using Timberborn.Carrying;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using Timberborn.WorkSystem;
using Timberborn.TooltipSystem;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Fertilizer;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

// Keep ownership of the empty native cargo label in one place. Satchels,
// buckets and Warden tanks are equipment and can coexist with ordinary freight.
public sealed class BrigadeDutyFragment : IEntityPanelFragment, ILateUpdatableSingleton
{
    private readonly ILoc _loc;
    private readonly BrigadeMarkers _markers;

    private readonly ITooltipRegistrar _tips;

    public BrigadeDutyFragment(ILoc loc, BrigadeMarkers markers, ITooltipRegistrar tips)
    {
        _loc = loc;
        _markers = markers;
        _tips = tips;
    }

    private VisualElement _root = null!;
    private Label _label = null!;
    private Label _reason = null!, _ash = null!;
    private FertilizerSatchel? _satchel;
    private BorrowedDutyExecutor? _duty;
    private Worker? _worker;
    private WardenExecutor? _warden;
    private GoodCarrier? _carrier;
    private Label? _freight;
    private StyleEnum<Visibility> _visibility;
    private StyleEnum<Position> _position;
    private bool _collapsed;
    private (string? Duty, BlockedThrow? Turnback, int Ash) _shown;

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireBrigade");
        _label = FirePanel.Text();
        _label.name = "WildfireBrigadeDuty";
        _label.pickingMode = PickingMode.Position;
        _tips.Register(_label, () => _warden && _warden!.WearingGear ? _loc.T("Wildfire.Warden.GearHelp") : "");
        _root.Add(_label);
        _reason = FirePanel.Text();
        _reason.name = "WildfireBlockedThrow";
        _root.Add(_reason);
        _ash = FirePanel.Text();
        _ash.name = "WildfireSatchelCargo";
        _root.Add(_ash);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        ClearFragment();
        _carrier = entity.GetComponent<GoodCarrier>();
        _freight = _carrier ? _root.parent?.Q<Label>("GoodCarrierFragment") : null;
        _duty = entity.GetComponent<BorrowedDutyExecutor>();
        _worker = entity.GetComponent<Worker>();
        _satchel = entity.GetComponent<FertilizerSatchel>();
        _warden = entity.GetComponent<WardenExecutor>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _markers.Clear();
        RestoreFreight();
        _freight = null;
        _carrier = null;
        _satchel = null;
        _ash.style.display = DisplayStyle.None;
        _ash.text = "";
        _worker = null;
        _warden = null;
        _duty = null;
        _shown = default;
        _reason.style.display = DisplayStyle.None;
        _root.style.display = DisplayStyle.None;
        _label.text = "";
    }

    public void LateUpdateSingleton() => _markers.Project();

    public void UpdateFragment()
    {
        if (_duty is null && _worker is null && _warden is null && _satchel is null) return;
        var key = RefreshDuty(out var turnback);
        int ash = _satchel ? _satchel!.Inventory.AmountInStock(FertilizerSatchelStock.GoodId) : 0;
        bool visible = key is not null || ash > 0;
        if (visible && _carrier && !_carrier!.IsCarrying) HideEmptyFreight();
        else RestoreFreight();
        if (_shown == (key, turnback, ash)) return;
        _shown = (key, turnback, ash);
        _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        _ash.style.display = ash > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        _ash.text = ash > 0 ? _loc.T("Carrying.Carry", _loc.T("Wildfire.Fertilizer.Carried", ash)) : "";
        _label.style.display = key is null ? DisplayStyle.None : DisplayStyle.Flex;
        _label.text = key is null ? "" : _loc.T(key);
        _reason.style.display = turnback.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
        _reason.text = turnback is { } cause ? _loc.T(cause.Message) : "";
    }

    // The native cargo fragment sets display every frame, including while
    // contaminated. Leave that rule intact and take only its empty label
    // out of the layout. An unfamiliar panel keeps both rows.
    private void HideEmptyFreight()
    {
        if (_freight is null || _collapsed) return;
        var style = _freight.style;
        _visibility = style.visibility;
        _position = style.position;
        style.visibility = Visibility.Hidden;
        style.position = Position.Absolute;
        _collapsed = true;
    }

    private void RestoreFreight()
    {
        if (_freight is null || !_collapsed) return;
        _freight.style.visibility = _visibility;
        _freight.style.position = _position;
        _collapsed = false;
    }

    private string? RefreshDuty(out BlockedThrow? turnback)
    {
        turnback = null;
        if (_duty is { } duty && duty)
        {
            var bucket = duty.SelectedBucketDuty;
            _markers.Track(duty, bucket);
            if (bucket is BucketDuty.ReturnWater or BucketDuty.Holding) turnback = duty.Turnback;
            if (bucket.Message(fromTank: duty.PendingTank is not null) is { } message) return message;
        }
        else _markers.Clear();
        if (_warden is { } warden && warden)
        {
            if (warden.HasTankReturn)
                return warden.WearingGear ? "Wildfire.Warden.TankReturn" : "Wildfire.Warden.TankHeld";
            if (warden.WornTank is { } tank && tank)
                return WardenStationPresentation.TankKey(tank.Loaded, tank.Primed);
        }
        if (_worker is not { } worker || !worker || !worker.Employed || !worker.Workplace) return null;
        var bell = worker.Workplace.GetComponent<FireBellStation>();
        if (!bell) return null;

        var fire = bell.GetComponent<OwnedStructureFireStatus>();
        if (fire?.Dangerous == true) return "Wildfire.Brigade.KeeperHot";
        if (fire?.Damaged == true) return "Wildfire.Brigade.KeeperDamaged";
        if (!bell.Operational) return "Wildfire.Brigade.KeeperPaused";
        if (!ResponseWorkplace.HasDistrict(bell.Workplace)) return "Wildfire.Brigade.KeeperDisconnected";
        return bell.KeeperIssueFor(worker) switch
        {
            BellStandby.OffDuty => "Wildfire.Brigade.KeeperOffDuty",
            BellStandby.AwaitingKeeper => "Wildfire.Brigade.KeeperAway",
            _ => "Wildfire.Brigade.Keeper"
        };
    }
}
