using Timberborn.TooltipSystem;
using Timberborn.BaseComponentSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Soap;

public sealed class SoapDishFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private Label _status = null!;
    private SoapDish? _dish;
    private ShowerVisit? _visit;
    private (int Stock, bool Soapy) _shown;

    private readonly ITooltipRegistrar _tips;

    public SoapDishFragment(ILoc loc, ITooltipRegistrar tips)
    {
        _loc = loc;
        _tips = tips;
    }

    public VisualElement InitializeFragment()
    {
        _status = new Label { name = "WildfireSoapDish" };
        _status.pickingMode = PickingMode.Position;
        _tips.Register(_status, () => _loc.T("Wildfire.Soap.Help"));
        _status.style.whiteSpace = WhiteSpace.Normal;
        _status.style.paddingLeft = 8;
        _status.style.paddingRight = 8;
        ClearFragment();
        return _status;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _dish = entity.GetComponent<SoapDish>();
        _visit = _dish ? entity.GetComponent<ShowerVisit>() : null;
        _shown = (-1, false);
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _dish = null;
        _visit = null;
        _status.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (!_dish || !_visit || _dish!.Inventory is not { Enabled: true } inventory)
        {
            _status.style.display = DisplayStyle.None;
            return;
        }
        _status.style.display = DisplayStyle.Flex;
        int count = inventory.AmountInStock(SoapDish.Id);
        bool soapy = _visit!.Soapy;
        if (_shown == (count, soapy)) return;
        _status.text = _loc.T("Wildfire.Soap.Stock", count.ToString(), SoapDish.Capacity.ToString());
        if (soapy) _status.text += " · " + _loc.T("Wildfire.Soap.Washing");
        _shown = (count, soapy);
    }
}
