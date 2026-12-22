using Timberborn.AssetSystem;
using Timberborn.CoreUI;
using Timberborn.Localization;
using Timberborn.TooltipSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.Ash;

// The deposit panel and selected objects describe the same ground material.
internal sealed class AshDepositRow
{
    private readonly VisualElementLoader _views;
    private readonly ILoc _loc;
    private readonly IAssetLoader _assets;

    internal AshDepositRow(VisualElementLoader views, ILoc loc, IAssetLoader assets) =>
        (_views, _loc, _assets) = (views, loc, assets);

    private Label _name = null!, _amount = null!;
    private Image _icon = null!;

    internal VisualElement Build(ITooltipRegistrar tips, Func<string> help)
    {
        var goods = _views.LoadVisualElement("Game/EntityPanel/GoodStackFragment");
        var row = _views.LoadVisualElement("Game/EntityPanel/InventoryInformationalRow");
        row.Q("Type").AddToClassList("inventory-row-informational__type--output");
        row.Q("Limit").style.display = row.Q("Separator").style.display = DisplayStyle.None;
        _icon = row.Q<Image>("Image");
        _name = row.Q<Label>("Name");
        _amount = row.Q<Label>("Amount");
        goods.Add(row);
        goods.pickingMode = PickingMode.Position;
        tips.Register(goods, help);
        return goods;
    }

    internal Sprite Show(AshDepositReading deposit)
    {
        _icon.sprite = _assets.Load<Sprite>(deposit.IconPath);
        _name.text = _loc.T($"Good.{deposit.GoodId}.DisplayName");
        _amount.text = deposit.Units.ToString();
        return _icon.sprite;
    }
}
