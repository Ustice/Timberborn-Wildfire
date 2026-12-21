using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.InventorySystemUI;
using Timberborn.Localization;
using Timberborn.TooltipSystem;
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
    private MistTower? _tower;
    private VisualElement _root = null!;
    private Label _reserve = null!, _status = null!;
    private PreciseSlider _slider = null!;
    private float _nextRefresh;
    private float _ashWarningUntil;
    private int _shownReserve;
    private string _statusHelp = "Wildfire.MistTower.ReserveHelp";

    public MistFragment(ILoc loc, VisualElementLoader views, ITooltipRegistrar tips, InformationalRowsFactory rows)
    {
        _loc = loc;
        _views = views;
        _tips = tips;
        _supplies = new(rows);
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
        _status = FirePanel.Text("WildfireMistStatus");
        _status.pickingMode = PickingMode.Position;
        _root.Add(_reserve);
        _root.Add(_slider);
        _root.Add(_supplies.Root);
        _root.Add(_status);
        _tips.Register(_reserve, () => _loc.T("Wildfire.MistTower.ReserveHelp"));
        _tips.Register(_status, () => _loc.T(_statusHelp));
        _tips.Register(_supplies.Root, () => _loc.T("Wildfire.MistTower.TankHelp"));
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _tower = entity.GetComponent<MistTower>();
        _shownReserve = -1;
        _ashWarningUntil = 0;
        UpdateFragment();
    }

    public void UpdateFragment()
    {
        if (_tower is null || !_tower) { ClearFragment(); return; }
        // Reflect edits immediately. Only the selected panel samples district
        // stock on this clock. Refilling and spraying always check live stock.
        if (_shownReserve != _tower.Reserve)
        {
            _shownReserve = _tower.Reserve;
            _reserve.text = _loc.T("Wildfire.MistTower.Reserve", _shownReserve);
            _slider.UpdateValuesWithoutNotify(_shownReserve, 0, MistTower.MaxReserve);
        }
        else if (Time.unscaledTime < _nextRefresh) return;
        float now = Time.unscaledTime;
        _nextRefresh = now + .25f;
        _root.style.display = DisplayStyle.Flex;
        if (_tower.Finished) _supplies.Show(_tower.Tank);
        else _supplies.Clear();
        bool blocked = _tower.Finished && !_tower.Range.CanReachGround;
        _tower.Range.UpdateSelection(blocked);
        bool holding = !blocked && _tower.Finished && _tower.Holding;
        // Smoke can dip below the settling threshold between gusts. Keep
        // the help target still long enough to read it, even at high speed.
        if (_tower.LastDemand == MistDemand.AshBlocked)
            _ashWarningUntil = now + 3.5f;
        if (now < _ashWarningUntil && (blocked || holding || !_tower.CanShowAshWarning))
            _ashWarningUntil = 0;
        bool refill = !blocked && !holding && _tower.RefillBlocked && _tower.Staffed;
        bool show = holding || refill || now < _ashWarningUntil;
        _status.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (!show) return;
        var (message, help) = holding ? ("Wildfire.MistTower.Holding", "Wildfire.MistTower.ReserveHelp")
            : refill ? ("Wildfire.MistTower.NoRoute", "Wildfire.MistTower.RouteHelp")
            : ("Wildfire.MistTower.AshBlocked", "Wildfire.MistTower.AshHelp");
        _status.text = _loc.T(message);
        _statusHelp = help;
    }

    public void ClearFragment()
    {
        if (_tower is { } tower && tower) tower.Range.ShowObstruction(false);
        _tower = null;
        _supplies.Clear();
        _root.style.display = DisplayStyle.None;
    }
}
