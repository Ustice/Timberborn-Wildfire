using Timberborn.InventorySystemUI;
using Timberborn.TooltipSystem;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;
using Timberborn.BaseComponentSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.CoreUI;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireResponse;

public sealed class WardenStationFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly ITooltipRegistrar _tips;
    private readonly NativeResourceCoordinator _delivery;
    private readonly FireSafetyField _field;
    private readonly WardenTargetSelector _targets;
    private VisualElement _root = null!;
    private Label _status = null!, _reason = null!, _incoming = null!, _tank = null!;
    private readonly SupplyRows _supplies;
    private WardenStation? _station;
    private readonly VisualElementLoader _views;
    private readonly WildfireCamera _camera;
    private ApproachLocator _locator = null!;
    private ResponseFireLocator _fires = null!;
    private PreciseSlider _target = null!;
    private Label _targetLabel = null!;

    public WardenStationFragment(ILoc loc, NativeResourceCoordinator delivery, FireSafetyField field, VisualElementLoader views,
        WardenTargetSelector targets, WildfireCamera camera, ITooltipRegistrar tips, InformationalRowsFactory rows)
    {
        _tips = tips;
        _loc = loc;
        _delivery = delivery;
        _field = field;
        _views = views;
        _targets = targets;
        _camera = camera;
        _supplies = new(rows);
    }

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireWardenStation");
        _status = AddLabel("WildfireWardenStatus");
        _fires = new(_loc, _targets, () => _station is { Finished: true } post && post && post.Access.Accesses.Count > 0
            ? post.Access.Accesses[0] : null, WardenTargetSelector.ResponseRange, _camera.Focus);
        _root.Add(_fires.Button);
        _locator = new(_loc, _field, _camera);
        _root.Add(_locator.Button);
        _reason = AddLabel();
        _tank = AddLabel();
        _targetLabel = AddLabel();
        _target = _views.LoadVisualElement("Game/EntityPanel/WaterSensorFragment").Q<PreciseSlider>("ThresholdSlider");
        _target.name = "WildfireWardenReserve";
        _target.SetStepWithoutNotify(1f);
        _target.SetValueChangedCallback(value =>
        {
            if (_station is null || !_station) return;
            _station.SetReserveTarget((int)Math.Round(value));
            RefreshTarget();
        });
        _root.Add(_target);

        _root.Add(_supplies.Root);
        _incoming = AddLabel("WildfireWardenIncoming");
        _tips.Register(_status, () => _loc.T("Wildfire.Warden.Coverage", WardenTargetSelector.ResponseRange));
        _tips.Register(_targetLabel, () => _loc.T("Wildfire.Warden.TargetHelp"));
        _tips.Register(_supplies.Root, () => _loc.T("Wildfire.Warden.FoamHelp"));
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _locator.Show(null);
        _station = entity.GetComponent<WardenStation>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _station = null;
        _supplies.Clear();
        _fires.Refresh();
        _locator.Show(null);
        _root.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (_station is null || !_station) { ClearFragment(); return; }
        _root.style.display = DisplayStyle.Flex;
        var fires = _fires.Refresh();
        var workplace = _station.Workplace;
        var worker = workplace.AssignedWorkers.FirstOrDefault();
        var executor = worker?.GetComponent<WardenExecutor>();
        var equipment = worker?.GetComponent<WardenEquipment>();
        var supply = _station.IncomingSupply;
        var fire = _station.GetComponent<OwnedStructureFireStatus>();
        var entry = _station.EntryObstruction;
        var state = new WardenStationViewState(_delivery.IsIndeterminate, _station.Finished,
            _station.Operational, _field.ResponseEnabled, workplace.NumberOfAssignedWorkers,
            supply is not null, executor?.Phase ?? WardenPhase.Idle,
            executor?.ResponseReason ?? WardenResponseReason.None) {
                Hot = fire?.Dangerous == true,
                Damaged = fire?.Damaged == true,
                Disconnected = !ResponseWorkplace.HasDistrict(workplace),
                OffDuty = _station.WardenOnShift is null,
                AwayFromStation = worker is not null && !ResponseWorkplace.InsidePost(worker, workplace),
                Detouring = executor?.Detouring == true,
                FetchingFoam = supply == WardenStation.FoamId,
                EntryBlocked = entry is not null,
                WaterRouteBlocked = _station.WaterObstruction is not null,
                WaterAvailable = equipment?.Loaded == true || _station.Inventory.HasUnreservedStock(WardenEquipment.Bucket)
            };
        var status = WardenStationPresentation.StatusKey(state, fires.Tiles > 0);
        _status.text = _loc.T(status);
        _locator.Show(status switch
        {
            "Wildfire.Warden.NoSafeFire" => _station.Obstruction,
            "Wildfire.Warden.NoEntry" => entry,
            "Wildfire.Warden.UnsafeWater" => _station.WaterObstruction,
            _ => null
        });
        _reason.style.display = state.Phase == WardenPhase.Returning && state.Reason != WardenResponseReason.None && !state.UnsafeResourceState
            ? DisplayStyle.Flex : DisplayStyle.None;
        _reason.text = _loc.T(WardenStationPresentation.ReasonKey(state.Reason, "Ready"));
        _supplies.Show(_station.Inventory);
        int incoming = _station.Inventory.ReservedCapacity(WardenEquipment.WaterId);
        _incoming.style.display = incoming > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        _incoming.text = incoming > 0 ? _loc.T("Wildfire.Warden.Incoming", incoming) : string.Empty;
        _tank.style.display = equipment?.Loaded == true ? DisplayStyle.Flex : DisplayStyle.None;
        _tank.text = _loc.T(equipment?.Primed == true ? "Wildfire.Warden.TankFoam" : "Wildfire.Warden.TankWater");
        RefreshTarget();
    }

    private void RefreshTarget()
    {
        if (_station is null) return;
        _target.UpdateValuesWithoutNotify(_station.ReserveTarget, 1, WardenStation.WaterCapacity);
        _targetLabel.text = _loc.T("Wildfire.Warden.Target", _station.ReserveTarget);
    }

    private Label AddLabel(string? name = null)
    {
        var label = FirePanel.Text(name);
        label.pickingMode = PickingMode.Position;
        _root.Add(label);
        return label;
    }
}
