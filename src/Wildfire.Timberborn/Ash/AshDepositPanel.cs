using Timberborn.AssetSystem;
using Timberborn.CoreUI;
using Timberborn.Localization;
using Timberborn.TimeSystem;
using Timberborn.TooltipSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;
using Bar = Timberborn.CoreUI.ProgressBar;

namespace Wildfire.Timberborn.Ash;

internal readonly record struct AshDepositReading(int Units, bool Tainted, int UpdatedDay, int Interval)
{
    internal int TenthsRemaining(int day, float progress) =>
        Math.Clamp((int)Math.Ceiling((Interval - (day - UpdatedDay) - (double)progress) * 10), 0, Interval * 10);
}

// A field deposit has no inventory or selectable entity. Reuse Timberborn's
// panel and row templates without adding a world object for each tile.
public sealed class AshDepositPanel
{
    private readonly VisualElementLoader _views;
    private readonly ILoc _loc;
    private readonly IAssetLoader _assets;
    private readonly ITooltipRegistrar _tips;
    private readonly IDayNightCycle _clock;
    private readonly ResourceMarker _marker;

    public AshDepositPanel(VisualElementLoader views, ILoc loc, IAssetLoader assets,
        ITooltipRegistrar tips, IDayNightCycle clock, ResourceMarker marker)
    {
        _views = views;
        _loc = loc;
        _assets = assets;
        _tips = tips;
        _clock = clock;
        _marker = marker;
    }

    internal VisualElement Root { get; private set; } = null!;
    private Label _description = null!, _name = null!, _amount = null!, _time = null!;
    private Image _icon = null!;
    private VisualElement _avatar = null!;
    private Bar _bar = null!;
    private Vector3Int _tile;
    private AshDepositReading _reading;
    private int _tenths = -1;
    private bool _focused;

    private void Build(Action close)
    {
        Root = _views.LoadVisualElement("Common/EntityPanel/EntityPanel");
        Root.name = "WildfireAshDeposit";
        Root.Q<Label>("EntityNameText").text = _loc.T("Wildfire.Ash.Deposit");
        Root.Q<Button>("EntityName").SetEnabled(false);
        _avatar = Root.Q("EntityAvatar");
        foreach (string name in new[] { "EntityNameHint", "EntitySubtitle", "ClickableSubtitleWrapper" })
            Root.Q(name).style.display = DisplayStyle.None;

        var actions = Root.Q("RightButtons");
        var focus = (Button)_views.LoadVisualElement("Common/EntityPanel/FollowObjectFragment");
        var dismiss = (Button)_views.LoadVisualElement("Common/EntityPanel/UnselectObjectFragment");
        focus.clicked += Focus;
        dismiss.clicked += close;
        _tips.Register(focus, _loc.T("EntityPanel.Focus"));
        _tips.RegisterWithKeyBinding(dismiss, _loc.T("EntityPanel.Close"), "Cancel");
        actions.Add(focus);
        actions.Add(dismiss);

        var description = Root.Q("EntityDescription");
        var text = _views.LoadVisualElement("Game/EntityDescription/DescriptionText");
        text.AddToClassList("description-text--single-section");
        text.Q("Flavor").style.display = DisplayStyle.None;
        _description = text.Q<Label>("Description");
        description.Add(text);
        var hider = Root.Q<Button>("EntityDescriptionHider");
        hider.clicked += () =>
        {
            bool hide = !description.ClassListContains("entity-panel__description--hidden");
            description.EnableInClassList("entity-panel__description--hidden", hide);
            hider.EnableInClassList("entity-panel__description-hider--show-icon", hide);
        };

        var fragments = Root.Q("Fragments");
        var goods = _views.LoadVisualElement("Game/EntityPanel/GoodStackFragment");
        var row = _views.LoadVisualElement("Game/EntityPanel/InventoryInformationalRow");
        row.Q("Type").AddToClassList("inventory-row-informational__type--output");
        row.Q("Limit").style.display = row.Q("Separator").style.display = DisplayStyle.None;
        _icon = row.Q<Image>("Image");
        _name = row.Q<Label>("Name");
        _amount = row.Q<Label>("Amount");
        goods.Add(row);
        fragments.Add(goods);

        var decay = _views.LoadVisualElement("Game/EntityPanel/DeteriorableFragment");
        _bar = decay.Q<Bar>("ProgressBar");
        _time = decay.Q<Label>("Durability");
        fragments.Add(decay);
    }

    internal void Show(Vector3Int tile, AshDepositReading deposit, Action close)
    {
        if (Root is null) Build(close);
        _tile = tile;
        _reading = default;
        Update(deposit);
        Tick();
    }

    internal void Update(AshDepositReading deposit)
    {
        if (_reading == deposit) return;
        string good = deposit.Tainted ? "ContaminatedAsh" : "FertileAsh";
        _icon.sprite = _assets.Load<Sprite>($"Sprites/Goods/{good}Icon");
        _avatar.style.backgroundImage = new StyleBackground(_icon.sprite);
        _name.text = _loc.T($"Good.{good}.DisplayName");
        _amount.text = deposit.Units.ToString();
        _description.text = _loc.T(deposit.Tainted ? "Wildfire.Ash.TaintedDescription" : "Wildfire.Ash.FertileDescription");
        _reading = deposit;
        _tenths = -1;
        if (_focused) { _marker.Clear(); _focused = false; }
    }

    private void Focus()
    {
        _focused = true;
        string good = _reading.Tainted ? "ContaminatedAsh" : "FertileAsh";
        _marker.Show(new Vector3(_tile.x + .5f, _tile.z, _tile.y + .5f),
            "WildfireDepositFocus", $"Sprites/Goods/{good}Icon", new Color32(220, 185, 109, 255));
    }

    internal void Tick()
    {
        if (_focused) _marker.Track();
        int left = _reading.TenthsRemaining(_clock.DayNumber, _clock.DayProgress);
        if (left == _tenths) return;
        _tenths = left;
        _bar.SetProgress(1f - left / (10f * _reading.Interval));
        _time.text = left == 0 ? _loc.T("Wildfire.Ash.Due") :
            _loc.T(_reading.Units == 1 ? "Wildfire.Ash.LastDecay" : "Wildfire.Ash.NextDecay", (left / 10f).ToString("F1"));
    }

    internal void Hide()
    {
        _focused = false;
        _marker.Clear();
        Root.RemoveFromHierarchy();
    }
}
