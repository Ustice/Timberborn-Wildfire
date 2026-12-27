using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.BuildingsNavigation;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.Gathering;
using Timberborn.WorkSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Woodland;

public sealed class WoodlandPost : BaseComponent,
    IPostInitializableEntity, IDeletableEntity
{
    private readonly WoodlandCare _care;
    private readonly TreeCuttingArea _cutting;

    public WoodlandPost(WoodlandCare care, TreeCuttingArea cutting)
    {
        _care = care;
        _cutting = cutting;
    }

    private BuildingTerrainRange? _range;
    private BlockObject _block = null!;
    private PausableBuilding _building = null!;
    private Workplace _jobs = null!;
    private GathererFlag? _gatherer;
    private TendedBy _trade;
    private bool _staffed;
    private bool _changed;

    // The native range is a view over a mutable set. Keep the previous reach
    // so losing access also updates plants absent from the new range.
    private readonly HashSet<Vector3Int> _reach = new();

    public void PostInitializeEntity()
    {
        _block = GetComponent<BlockObject>();
        if (_block.IsPreview) return;
        _gatherer = GetComponent<GathererFlag>();
        if (GetComponent<Forester>()) _trade = TendedBy.Forester;
        else if (GetComponent<LumberjackFlagSpec>() is not null) _trade = TendedBy.Lumberjack;
        else if (_gatherer) _trade = TendedBy.Gatherer;
        else return;
        _jobs = GetComponent<Workplace>();
        _building = GetComponent<PausableBuilding>();
        if (!_jobs || !_building) return;
        _range = GetComponent<BuildingTerrainRange>();
        _care.Add(this);
        _range.RangeChanged += RangeChanged;
    }

    public void DeleteEntity()
    {
        if (_range is null) return;
        _range.RangeChanged -= RangeChanged;
        _care.Remove(this);
        _care.Refresh(_reach);
        _range = null;
    }

    private void RangeChanged(object sender, RangeChangedEventArgs args) => _changed = true;

    private bool Staffed()
    {
        // Workplace.Enabled can stay true while paused. Keep assigned crews overnight.
        if (!_block.Positioned || !_block.IsFinished || _building.Paused || !_jobs.Enabled) return false;
        foreach (var worker in _jobs.AssignedWorkers)
            if (worker.Employed && worker.Workplace == _jobs) return true;
        return false;
    }

    internal void Refresh(bool cuttingChanged)
    {
        bool staffed = Staffed();
        if (staffed == _staffed && !_changed)
        {
            if (cuttingChanged && _trade == TendedBy.Lumberjack) _care.Refresh(_reach);
            return;
        }
        _staffed = staffed;
        _changed = false;
        _care.Refresh(_reach);
        _reach.Clear();
        if (!staffed) return;
        foreach (var point in _range!.GetRange()) _reach.Add(point);
        _care.Refresh(_reach);
    }

    internal TendedBy ProviderFor(WoodlandPlant plant)
    {
        if (!_reach.Contains(plant.Position)) return TendedBy.None;
        return _trade switch
        {
            TendedBy.Forester => _trade,
            TendedBy.Lumberjack when plant.Tree && _cutting.IsInCuttingArea(plant.Position) => _trade,
            TendedBy.Gatherer when !plant.Tree && _gatherer!.CanGather(plant.Species) => _trade,
            _ => TendedBy.None
        };
    }
}
