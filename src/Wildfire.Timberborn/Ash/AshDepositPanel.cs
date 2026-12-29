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

internal readonly record struct AshDepositReading(int Units, bool Tainted, int UpdatedDay, int Interval, bool Fertilized)
{
    internal string GoodId => Tainted ? AshHarvestGoods.Contaminated : TimberbornAshFieldService.FertileAshGoodId;
    internal string IconPath => $"Sprites/Goods/{GoodId}Icon";
    internal string DescriptionKey => Tainted ? "Wildfire.Ash.TaintedDescription" : "Wildfire.Ash.FertileDescription";
    internal string GradeHintKey => Tainted ? "Wildfire.Ash.TaintedOrigin" : "Wildfire.Ash.FertileOrigin";

    internal AshDepositReading(NearbyAsh loose, TimberbornAshFieldEntry entry)
        : this(loose.Strength, loose.Contamination > 0, entry.UpdatedDayNumber, entry.DecayInterval, entry.BoundStrength > 0) { }

    // A bound dose expires first, even though only loose units appear in the goods row.
    internal string DecayKey => Fertilized ? "Wildfire.Ash.FertilizerDecay" :
        Units == 1 ? "Wildfire.Ash.LastDecay" : "Wildfire.Ash.NextDecay";

    internal string DecayText(ILoc loc, int left) => left == 0 ? loc.T("Wildfire.Ash.Due") :
        loc.T(DecayKey, (left / 10f).ToString("F1"));

    internal int TenthsRemaining(int day, float progress) =>
        Math.Clamp((int)Math.Ceiling((Interval - (day - UpdatedDay) - (double)progress) * 10), 0, Interval * 10);
}

// A field deposit has no inventory or selectable entity. Reuse Timberborn's
// panel and row templates without adding a world object for each tile.
public sealed class AshDepositPanel
{
    private readonly VisualElementLoader _views;
    private readonly ILoc _loc;
    private readonly AshDepositRow _row;
    private readonly ITooltipRegistrar _tips;
    private readonly IDayNightCycle _clock;
    private readonly ResourceMarker _marker;

    public AshDepositPanel(VisualElementLoader views, ILoc loc, IAssetLoader assets,
        ITooltipRegistrar tips, IDayNightCycle clock, ResourceMarker marker)
    {
        _views = views;
        _loc = loc;
        _row = new(views, loc, assets);
        _tips = tips;
        _clock = clock;
        _marker = marker;
    }

    internal VisualElement Root { get; private set; } = null!;
    private Label _description = null!, _time = null!;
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
        actions.Add(dismiss);
        actions.Add(focus);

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
        fragments.Add(_row.Build(_tips, () => _loc.T(_reading.GradeHintKey)));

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
        _avatar.style.backgroundImage = new StyleBackground(_row.Show(deposit));
        _description.text = _loc.T(deposit.DescriptionKey);
        _reading = deposit;
        _tenths = -1;
        if (_focused) { _marker.Clear(); _focused = false; }
    }

    private void Focus()
    {
        _focused = true;
        _marker.Show(new Vector3(_tile.x + .5f, _tile.z, _tile.y + .5f),
            "WildfireDepositFocus", _reading.IconPath, new Color32(220, 185, 109, 255));
    }

    internal void Tick()
    {
        if (_focused) _marker.Track();
        int left = _reading.TenthsRemaining(_clock.DayNumber, _clock.DayProgress);
        if (left == _tenths) return;
        _tenths = left;
        _bar.SetProgress(1f - left / (10f * _reading.Interval));
        _time.text = _reading.DecayText(_loc, left);
    }

    internal void Hide()
    {
        _focused = false;
        _marker.Clear();
        Root.RemoveFromHierarchy();
    }
}
