using Timberborn.TooltipSystem;
using Timberborn.CameraSystem;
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
    private Label _status = null!, _reason = null!, _reserve = null!, _foam = null!;
    private WardenStation? _station;
    private readonly VisualElementLoader _views;
    private readonly CameraService _camera;
    private ApproachLocator _locator = null!;
    private ResponseFireLocator _fires = null!;
    private PreciseSlider _target = null!;
    private Label _targetLabel = null!;

    public WardenStationFragment(ILoc loc, NativeResourceCoordinator delivery, FireSafetyField field, VisualElementLoader views,
        WardenTargetSelector targets, CameraService camera, ITooltipRegistrar tips)
    { _tips = tips; _loc = loc; _delivery = delivery; _field = field; _views = views; _targets = targets; _camera = camera; }

    public VisualElement InitializeFragment()
    {
        _root = new VisualElement { name = "WildfireWardenStation" };
        _root.style.paddingLeft = 8;
        _root.style.paddingRight = 8;
        _root.style.paddingTop = 6;
        _root.style.paddingBottom = 6;
        _status = AddLabel("");
        _status.name = "WildfireWardenStatus";
        _fires = new(_loc, _targets, () => _station is { Finished: true } post && post && post.Access.Accesses.Count > 0
            ? post.Access.Accesses[0] : null, WardenTargetSelector.ResponseRange, point => _camera.MoveTargetTo(point));
        _root.Add(_fires.Button);
        _locator = new(_loc, _field, point => _camera.MoveTargetTo(point));
        _root.Add(_locator.Button);
        _reason = AddLabel("");
        _reserve = AddLabel("");
        _reserve.name = "WildfireWardenWater";
        _targetLabel = AddLabel("");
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

        _foam = AddLabel("");
        _foam.name = "WildfireWardenFoam";
        _tips.Register(_status, () => _loc.T("Wildfire.Warden.Coverage", WardenTargetSelector.ResponseRange));
        _tips.Register(_targetLabel, () => _loc.T("Wildfire.Warden.TargetHelp"));
        _tips.Register(_foam, () => _loc.T("Wildfire.Warden.FoamHelp"));
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _station = entity.GetComponent<WardenStation>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _station = null;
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
        var state = new WardenStationViewState(_delivery.IsIndeterminate, _station.Finished,
            _station.Operational, _field.ResponseEnabled, workplace.NumberOfAssignedWorkers,
            supply is not null, executor?.Phase ?? WardenPhase.Idle,
            executor?.ResponseReason ?? WardenResponseReason.None) {
                Hot = fire?.Dangerous == true,
                Damaged = fire?.Damaged == true,
                Disconnected = !ResponseWorkplace.HasDistrict(workplace),
                OffDuty = _station.WardenOnShift is null,
                Detouring = executor?.Detouring == true,
                FetchingFoam = supply == WardenStation.FoamId,
                WaterAvailable = equipment?.Loaded == true || _station.Inventory.HasUnreservedStock(WardenEquipment.Bucket)
            };
        var status = WardenStationPresentation.StatusKey(state, fires.Tiles > 0);
        _status.text = _loc.T(status);
        _locator.Show(status == "Wildfire.Warden.NoSafeFire" ? _station.Obstruction : null);
        _reason.style.display = state.Phase == WardenPhase.Returning && state.Reason != WardenResponseReason.None && !state.UnsafeResourceState
            ? DisplayStyle.Flex : DisplayStyle.None;
        _reason.text = _loc.T(WardenStationPresentation.ReasonKey(state.Reason, "Ready"));
        int stock = _station.Inventory.AmountInStock(WardenEquipment.WaterId);
        int incoming = _station.Inventory.ReservedCapacity(WardenEquipment.WaterId);
        _reserve.text = incoming > 0
            ? _loc.T("Wildfire.Warden.ReserveIncoming", stock, WardenStation.WaterCapacity, incoming)
            : _loc.T("Wildfire.Warden.Reserve", stock, WardenStation.WaterCapacity);
        RefreshTarget();
        _foam.text = _loc.T(equipment?.Primed == true ? "Wildfire.Warden.Primed" : "Wildfire.Warden.Foam",
            _station.Inventory.AmountInStock(WardenStation.FoamId), WardenStation.FoamCapacity);
        if (equipment?.Loaded == true && !equipment.Primed)
            _foam.text += " · " + _loc.T("Wildfire.Warden.TankWater");
    }

    private void RefreshTarget()
    {
        if (_station is null) return;
        _target.UpdateValuesWithoutNotify(_station.ReserveTarget, 1, WardenStation.WaterCapacity);
        _targetLabel.text = _loc.T("Wildfire.Warden.Target", _station.ReserveTarget);
    }

    private Label AddLabel(string text)
    {
        var label = new Label(text) { pickingMode = PickingMode.Position };
        label.style.whiteSpace = WhiteSpace.Normal;
        _root.Add(label);
        return label;
    }
}
