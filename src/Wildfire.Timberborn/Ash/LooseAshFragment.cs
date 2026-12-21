using Timberborn.AssetSystem;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Planting;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using Timberborn.TooltipSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.Ash;

// Paths and dead plants take selection priority over the ground. Show
// their loose ash without creating another inventory or selection target.
public sealed class LooseAshFragment : IEntityPanelFragment
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly ILoc _loc;
    private readonly ITooltipRegistrar _tips;
    private readonly IDayNightCycle _clock;
    private readonly AshDepositRow _row;
    private VisualElement _root = null!;
    private Vector3Int? _tile;
    private LivingNaturalResource? _plant;
    private AshDepositReading? _shown;
    private long _revision;

    public LooseAshFragment(TimberbornFireRuntime runtime, VisualElementLoader views, ILoc loc,
        IAssetLoader assets, ITooltipRegistrar tips, IDayNightCycle clock)
    {
        _runtime = runtime;
        _loc = loc;
        _tips = tips;
        _clock = clock;
        _row = new(views, loc, assets);
    }

    public VisualElement InitializeFragment()
    {
        _root = _row.Build();
        _root.pickingMode = PickingMode.Position;
        _tips.Register(_root, Help);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        ClearFragment();
        if (entity.GetComponent<BlockObject>() is not { Positioned: true, IsPreview: false } block) return;
        if (entity.GetComponent<TemplateSpec>()?.TemplateName == "Path")
        {
            _root.name = "WildfirePathAsh";
            _tile = block.Coordinates;
        }
        else if (entity.GetComponent<Plantable>() is not null &&
                 entity.GetComponent<LivingNaturalResource>() is { } plant)
        {
            _root.name = "WildfirePlantAsh";
            _plant = plant;
            _tile = block.CoordinatesAtBaseZ;
        }
        else return;
        UpdateFragment();
    }

    public void UpdateFragment()
    {
        if (_tile is not { } tile) return;
        // A plant can die while selected, between two fire observations.
        if (_plant is { IsDead: false } || !_runtime.IsWildfireEnabled() || !_runtime.HasLooseAsh(tile))
        {
            if (_shown.HasValue) Hide();
            return;
        }
        long revision = _runtime.FireObservationRevision;
        if (_shown.HasValue && revision == _revision) return;
        _revision = revision;
        var next = _runtime.LooseAshAt(tile);
        if (_shown == next) return;
        if (next is not { } deposit) { Hide(); return; }
        _shown = deposit;
        _row.Show(deposit);
        _root.style.display = DisplayStyle.Flex;
    }

    private string Help()
    {
        if (_shown is not { } deposit) return string.Empty;
        int left = deposit.TenthsRemaining(_clock.DayNumber, _clock.DayProgress);
        return _loc.T(deposit.DescriptionKey) + "\n" + deposit.DecayText(_loc, left);
    }

    private void Hide()
    {
        _shown = null;
        _root.style.display = DisplayStyle.None;
    }

    public void ClearFragment()
    {
        _tile = null;
        _plant = null;
        Hide();
    }
}
