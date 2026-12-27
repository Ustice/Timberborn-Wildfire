using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.InventorySystemUI;
using Timberborn.Localization;
using Timberborn.TooltipSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Mist;

public sealed class MistFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly VisualElementLoader _views;
    private readonly ITooltipRegistrar _tips;
    private readonly SupplyRows _supplies;
    private readonly FireSafetyField _field;
    private readonly WildfireCamera _camera;
    private ApproachLocator _locator = null!;
    private BlockedApproach? _obstruction;
    private MistTower? _tower;
    private VisualElement _root = null!;
    private Label _reserve = null!, _incoming = null!, _status = null!;
    private PreciseSlider _slider = null!;
    private float _nextRefresh;
    private float _ashWarningUntil;
    private int _shownReserve;
    private string _statusHelp = "Wildfire.MistTower.ReserveHelp";

    public MistFragment(ILoc loc, VisualElementLoader views, ITooltipRegistrar tips, InformationalRowsFactory rows,
        FireSafetyField field, WildfireCamera camera)
    {
        _loc = loc;
        _views = views;
        _tips = tips;
        _supplies = new(rows);
        _field = field;
        _camera = camera;
    }

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireMistTower");
        _reserve = FirePanel.Text("WildfireMistReserve");
        _reserve.pickingMode = PickingMode.Position;
        _slider = _views.LoadVisualElement("Game/EntityPanel/WaterSensorFragment").Q<PreciseSlider>("ThresholdSlider");
        _slider.name = "WildfireMistReserveSlider";
        _slider.SetStepWithoutNotify(1f);
        _slider.SetValueChangedCallback(value =>
        {
            if (_tower is null || !_tower) return;
            _tower.SetReserve((int)Math.Round(value));
            UpdateFragment();
        });
        _incoming = FirePanel.Text("WildfireMistIncoming");
        _incoming.pickingMode = PickingMode.Position;
        _status = FirePanel.Text("WildfireMistStatus");
        _status.pickingMode = PickingMode.Position;
        _root.Add(_reserve);
        _root.Add(_slider);
        _root.Add(_supplies.Root);
        _root.Add(_incoming);
        _root.Add(_status);
        _locator = new(_loc, _field, _camera);
        _root.Add(_locator.Button);
        _tips.Register(_reserve, () => _loc.T("Wildfire.MistTower.ReserveHelp"));
        _tips.Register(_incoming, () => _loc.T("Wildfire.MistTower.DeliveryHelp"));
        _tips.Register(_status, () => _loc.T(_statusHelp));
        _tips.Register(_supplies.Root, () => _loc.T("Wildfire.MistTower.TankHelp"));
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _locator.Show(null);
        _tower = entity.GetComponent<MistTower>();
        _shownReserve = -1;
        _ashWarningUntil = 0;
        UpdateFragment();
    }

    public void UpdateFragment()
    {
        if (_tower is null || !_tower) { ClearFragment(); return; }
        RefreshStatus(_tower);
        // Track the map outline every frame, independently of the stock check.
        _locator.Show(_obstruction);
    }

    private void RefreshStatus(MistTower tower)
    {
        // Reflect edits immediately. Only the selected panel samples district
        // stock on this clock. Refilling and spraying always check live stock.
        if (_shownReserve != tower.Reserve)
        {
            _shownReserve = tower.Reserve;
            _reserve.text = _loc.T("Wildfire.MistTower.Reserve", _shownReserve);
            _slider.UpdateValuesWithoutNotify(_shownReserve, 0, MistTower.MaxReserve);
        }
        else if (Time.unscaledTime < _nextRefresh) return;
        float now = Time.unscaledTime;
        _nextRefresh = now + .25f;
        _root.style.display = DisplayStyle.Flex;
        _supplies.ShowWithDeliveries(tower.Finished ? tower.Tank : null, _incoming, _loc, includeFoam: false);
        bool blocked = tower.Finished && !tower.Range.CanReachGround;
        tower.Range.UpdateSelection(blocked);
        bool holding = !blocked && tower.Finished && tower.Holding;
        // Smoke can dip below the settling threshold between gusts. Keep
        // the help target still long enough to read it, even at high speed.
        if (tower.LastDemand == MistDemand.AshBlocked)
            _ashWarningUntil = now + 3.5f;
        if (now < _ashWarningUntil && (blocked || holding || !tower.CanShowAshWarning))
            _ashWarningUntil = 0;
        var entry = tower.EntryObstruction;
        // A moving plume can clear one tile while the rest of the road
        // stays blocked. Only the locator needs a live hazard on that tile.
        bool waiting = entry.HasValue;
        bool refill = !blocked && !holding && tower.RefillBlocked && tower.Staffed;
        _obstruction = waiting ? entry : refill ? tower.RefillObstruction : null;
        if (waiting) ShowStatus("Wildfire.MistTower.NoEntry", "Wildfire.MistTower.EntryHelp");
        else if (holding) ShowStatus("Wildfire.MistTower.Holding", "Wildfire.MistTower.ReserveHelp");
        else if (refill) ShowStatus("Wildfire.MistTower.NoRoute", "Wildfire.MistTower.RouteHelp");
        else if (now < _ashWarningUntil) ShowStatus("Wildfire.MistTower.AshBlocked", "Wildfire.MistTower.AshHelp");
        else if (!blocked && tower.Finished && _field.ResponseEnabled && tower.AbsentOperator is { } worker)
            ShowStatus(worker.GetComponent<WorkerWorkingHours>().AreWorkingHours
                ? "Wildfire.MistTower.Away" : "Wildfire.MistTower.OffDuty", "Wildfire.MistTower.OperatorHelp");
        else _status.style.display = DisplayStyle.None;
    }

    private void ShowStatus(string message, string help)
    {
        _status.style.display = DisplayStyle.Flex;
        _status.text = _loc.T(message);
        _statusHelp = help;
    }

    public void ClearFragment()
    {
        if (_tower is { } tower && tower) tower.Range.ShowObstruction(false);
        _tower = null;
        _obstruction = null;
        _locator.Show(null);
        _supplies.Clear();
        _root.style.display = DisplayStyle.None;
    }
}
