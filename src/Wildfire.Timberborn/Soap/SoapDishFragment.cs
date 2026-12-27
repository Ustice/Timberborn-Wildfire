using Timberborn.TooltipSystem;
using Timberborn.InventorySystemUI;
using Wildfire.Timberborn.FireSafety;
using Timberborn.BaseComponentSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Soap;

public sealed class SoapDishFragment : IEntityPanelFragment
{
    private readonly SupplyRows _supplies;
    private readonly ITooltipRegistrar _tips;
    private readonly ILoc _loc;
    private VisualElement _root = null!;
    private Label _incoming = null!;
    private Label _washing = null!;
    private SoapDish? _dish;
    private ShowerVisit? _visit;

    public SoapDishFragment(ILoc loc, ITooltipRegistrar tips, InformationalRowsFactory rows)
    {
        _loc = loc;
        _tips = tips;
        _supplies = new(rows);
    }

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireSoapDish");
        _root.Add(_supplies.Root);
        _tips.Register(_supplies.Root, () => _loc.T("Wildfire.Soap.Help"));
        _incoming = FirePanel.Text("WildfireSoapIncoming");
        _incoming.pickingMode = PickingMode.Position;
        _tips.Register(_incoming, () => _loc.T("Wildfire.Soap.DeliveryHelp"));
        _root.Add(_incoming);
        _washing = FirePanel.Text();
        _washing.text = _loc.T("Wildfire.Soap.Washing");
        _root.Add(_washing);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _dish = entity.GetComponent<SoapDish>();
        _visit = _dish ? entity.GetComponent<ShowerVisit>() : null;
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _dish = null;
        _visit = null;
        _supplies.Clear();
        _root.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (!_dish || !_visit || _dish!.Inventory is not { Enabled: true } inventory)
        {
            _root.style.display = DisplayStyle.None;
            return;
        }
        _root.style.display = DisplayStyle.Flex;
        _supplies.Show(inventory);
        int bars = _dish.IncomingBars;
        _incoming.text = bars > 0 ? _loc.T("Wildfire.Soap.Incoming", bars) : string.Empty;
        _incoming.style.display = bars > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        _washing.style.display = _visit!.Soapy ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
