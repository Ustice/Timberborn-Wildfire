using Timberborn.TooltipSystem;
using Timberborn.Localization;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

// A brief snapshot on request. The actual search starts at each volunteer's
// workplace and also checks both walks. No intake or trip is created here.
internal sealed class ShoreLocator
{
    private readonly ILoc _loc;
    private readonly ResourceMarker _marker;

    private FireBellStation? _bell;
    private Button _button = null!;
    private Label _result = null!;
    private float _until;

    internal ShoreLocator(ILoc loc, ResourceMarker marker)
    {
        _loc = loc;
        _marker = marker;
    }

    internal void Attach(VisualElement panel, ITooltipRegistrar tips)
    {
        _button = FirePanel.ActionButton(_loc.T("Wildfire.FireBell.CheckBank"), Check);
        _button.name = "WildfireCheckBank";
        _button.style.display = DisplayStyle.None;
        tips.Register(_button, () => _loc.T("Wildfire.FireBell.BankHelp"));
        panel.Add(_button);
        _result = FirePanel.Text("WildfireBankResult");
        _result.style.display = DisplayStyle.None;
        panel.Add(_result);
    }

    internal void Show(FireBellStation? bell)
    {
        if (!ReferenceEquals(bell, _bell))
        {
            _bell = bell;
            _button.style.display = bell ? DisplayStyle.Flex : DisplayStyle.None;
            Clear();
        }
        if (_until == 0) return;
        if (Time.unscaledTime >= _until) Clear();
        else _marker.Track();
    }

    private void Clear()
    {
        _marker.Clear();
        _result.style.display = DisplayStyle.None;
        _until = 0;
    }

    private void Check()
    {
        Clear();
        if (_bell is not { Finished: true } bell || !bell) return;
        _until = Time.unscaledTime + 6;
        _result.style.display = DisplayStyle.Flex;
        if (bell.Mobilization.SurveyBank(bell) is not { } survey)
            _result.text = _loc.T("Wildfire.FireBell.BankUnavailable");
        else if (survey.Pickup is { } bank)
        {
            _marker.Show(bank, "WildfireBankLocator", "Sprites/Goods/WaterIcon", new Color32(104, 208, 248, 255));
            _result.text = _loc.T("Wildfire.FireBell.BankFound");
        }
        else if (survey.IntakeBlocked) _result.text = _loc.T("Wildfire.FireBell.BankBlocked");
        else _result.text = _loc.T("Wildfire.FireBell.BankMissing", FireBellStation.ResponseRange);
    }
}
