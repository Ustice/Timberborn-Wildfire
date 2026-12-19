using Timberborn.TooltipSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.CoreUI;
using Timberborn.CameraSystem;
using Timberborn.SelectionSystem;
using Timberborn.EntitySystem;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireResponse;
using Timberborn.BaseComponentSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireBell;

public sealed class FireBellPreparationFragment : IEntityPanelFragment, ILateUpdatableSingleton
{
    private readonly ILoc _loc;
    private readonly ITooltipRegistrar _tips;
    private readonly BrigadeMarkers _markers;
    private readonly ShoreLocator _bank;
    private VisualElement _root = null!;
    private Label _status = null!;
    private Toggle _volunteers = null!, _tankBackup = null!;
    private BackupTankPanel _backup = null!;
    private readonly record struct BellState(string? Closure, int Keepers, int Capacity,
        BrigadeStaffing Staffing, BrigadeReport Response, int? Returns);

    private BellState? _displayed;
    private (bool Volunteers, int Assigned, int Away)? _shownWorkplace;
    private FireBellStation? _bell;
    private OwnedStructureFireStatus? _fire;
    private FireBrigadeWorkplace? _donor;

    private readonly FireBellMobilization _mobilization;
    private readonly CameraService _camera;
    private readonly EntitySelectionService _selection;
    private Button _showVolunteer = null!;
    private readonly FireSafetyField _field;
    private readonly WardenTargetSelector _targets;
    private ApproachLocator _locator = null!;
    private ResponseFireLocator _fires = null!;

    public FireBellPreparationFragment(ILoc loc, FireBellMobilization mobilization, FireSafetyField field, CameraService camera,
        WardenTargetSelector targets, EntitySelectionService selection, BrigadeMarkers markers, ResourceMarker marker,
        ITooltipRegistrar tips)
    {
        _loc = loc;
        _tips = tips;
        _markers = markers;
        _bank = new ShoreLocator(loc, marker);
        _mobilization = mobilization;
        _camera = camera;
        _selection = selection;
        _field = field;
        _targets = targets;
    }

    public VisualElement InitializeFragment()
    {
        _root = new NineSliceVisualElement { name = "WildfireFireBellPreparation" };
        _root.AddToClassList("entity-sub-panel");
        _status = new Label { name = "WildfireFireBellStatus" };
        _status.style.whiteSpace = WhiteSpace.Normal;
        _status.pickingMode = PickingMode.Position;
        _tips.Register(_status, BellDetails);
        _root.Add(_status);
        _fires = new(_loc, _targets, () => _bell is { Finished: true } post && post && post.Access.Accesses.Count > 0
            ? post.Access.Accesses[0] : null, FireBellStation.ResponseRange, point => _camera.MoveTargetTo(point));
        _root.Add(_fires.Button);
        _showVolunteer = FirePanel.ActionButton(_loc.T("Wildfire.FireBell.ShowVolunteer"), ShowVolunteer);
        _showVolunteer.name = "WildfireShowVolunteer";
        _root.Add(_showVolunteer);
        _locator = new(_loc, _field, point => _camera.MoveTargetTo(point));
        _root.Add(_locator.Button);
        _volunteers = AddToggle("Wildfire.FireBell.Volunteers");
        _volunteers.RegisterValueChangedCallback(change => _donor?.SetVolunteers(change.newValue));
        _bank.Attach(_root);
        _tankBackup = AddToggle("Wildfire.FireBell.AllowTank");
        _tips.Register(_tankBackup, () => _loc.T("Wildfire.FireBell.TankHelp"));
        _tankBackup.RegisterValueChangedCallback(change =>
        {
            if (_bell is null || !_bell || !_bell.Finished) return;
            _bell.AllowTankWater = change.newValue;
            UpdateFragment();
        });
        _backup = new(_root, _loc, point => _camera.MoveTargetTo(point));
        ClearFragment();
        return _root;
    }

    private void ShowVolunteer()
    {
        var actor = _bell is { Finished: true } bell && bell ? _mobilization.FindVolunteer(bell) :
            _donor is { Supported: true } donor && donor ? donor.ObserveVolunteers().Volunteer : null;
        if (actor is null || !actor) return;
        var entity = actor.GetComponent<EntityComponent>();
        if (!entity || entity.Deleted) return;
        // On stairs and immediately after reload the route can be several tiles
        // ahead of the animated beaver. Use Timberborn's own camera target.
        var model = actor.GetComponent<CharacterModel>();
        var position = model && model.Model ? model.CameraTargetPosition : entity.GameObject.transform.position;
        _selection.Select(entity);
        _camera.MoveTargetTo(position);
    }

    private Toggle AddToggle(string key)
    {
        var toggle = new Toggle { text = _loc.T(key), name = key };
        toggle.AddToClassList("game-toggle");
        toggle.AddToClassList("entity-panel__text");
        toggle.AddToClassList("entity-panel__toggle");
        // The bell has a light details panel. Workplaces use the native hauling toggle skin.
        if (key == "Wildfire.FireBell.AllowTank" && toggle.Q<Label>() is { } caption)
        {
            caption.style.color = new UnityEngine.Color(.10f, .08f, .06f);
            caption.style.whiteSpace = WhiteSpace.Normal;
        }
        _root.Add(toggle);
        return toggle;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _bank.Show(null);
        _displayed = null;
        _shownWorkplace = null;
        _backup.Reset();
        _bell = entity.GetComponent<FireBellStation>();
        _root.EnableInClassList("bg-sub-box--green", !_bell);
        _status.EnableInClassList("entity-panel__text", !_bell);
        _status.style.display = _bell ? DisplayStyle.Flex : DisplayStyle.None;
        _fire = _bell ? entity.GetComponent<OwnedStructureFireStatus>() : null;
        _donor = entity.GetComponent<FireBrigadeWorkplace>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _markers.Clear();
        _backup.Reset();
        _bank.Show(null);
        _displayed = null;
        _bell = null;
        _fire = null;
        _donor = null;
        _fires.Refresh();
        _locator.Show(null);
        _root.style.display = DisplayStyle.None;
    }

    public void LateUpdateSingleton() => _markers.Project();

    public void UpdateFragment()
    {
        bool bell = _bell is not null && _bell;
        bool donor = _donor is not null && _donor && _donor.Supported;
        if (!bell && !donor) { ClearFragment(); return; }
        _root.style.display = DisplayStyle.Flex;
        var fires = _fires.Refresh();
        _volunteers.style.display = donor ? DisplayStyle.Flex : DisplayStyle.None;
        bool finishedBell = bell && _bell!.Finished;
        _tankBackup.style.display = finishedBell ? DisplayStyle.Flex : DisplayStyle.None;
        _bank.Show(finishedBell ? _bell : null);
        if (!finishedBell) _markers.Clear();
        if (bell)
        {
            var station = _bell!;
            var report = finishedBell ? _markers.Track(_mobilization, station).ForPanel(fires.Tiles) : default;
            _showVolunteer.style.display = _markers.HasVolunteer ? DisplayStyle.Flex : DisplayStyle.None;
            _tankBackup.SetValueWithoutNotify(station.AllowTankWater);
            var closure = BrigadePanel.Closure(station.Finished, station.Operational, _fire?.Dangerous == true, _fire?.Damaged == true);
            _backup.Show(finishedBell ? station : null, closure is null);
            int? returns = station.Finished ? station.Returns.AmountInStock(WardenEquipment.WaterId) : null;
            var state = closure is null
                ? new BellState(null, station.Workplace.NumberOfAssignedWorkers, station.Workplace.MaxWorkers,
                    station.Staffing, report, returns)
                : new BellState(closure, 0, 0, default, report, returns);
            var blocked = report.Standby == BellStandby.NoApproach && report.Crew == default && report.Pending == 0
                ? station.Obstruction : report.Turnback?.Spot;
            _locator.Show(closure is null ? blocked : null);
            if (_displayed == state) return;
            _status.text = Describe(state);
            _displayed = state;
            return;
        }
        _locator.Show(null);
        ShowWorkplace(_donor!);
    }

    private void ShowWorkplace(FireBrigadeWorkplace donor)
    {
        var state = (donor.Volunteers, Assigned: donor.Workplace.NumberOfAssignedWorkers, donor.ObserveVolunteers().Away);
        if (_shownWorkplace == state) return;
        _shownWorkplace = state;
        _volunteers.SetValueWithoutNotify(state.Volunteers);
        var display = state.Away > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        _showVolunteer.style.display = _status.style.display = display;
        _status.text = state.Away > 0 ? _loc.T("Wildfire.FireBell.OnDuty", state.Away, state.Assigned) : string.Empty;
    }

    private string BellDetails()
    {
        if (!_bell || _displayed is not { } state) return string.Empty;
        var range = _loc.T("Wildfire.FireBell.Coverage", FireBellStation.ResponseRange, FireBellStation.BrigadeLimit);
        if (state.Closure is not null) return range;
        return _loc.T("Wildfire.FireBell.Keepers", state.Keepers, state.Capacity) + "\n" +
            _loc.T("Wildfire.FireBell.Participants", state.Staffing.Participants, state.Staffing.Staffed) + "\n" + range;
    }

    private string Describe(BellState state)
    {
        var response = state.Response;
        var status = state.Closure is { } closure ? _loc.T(closure)
            : response.PostWarning is { } warning ? _loc.T(warning) : string.Empty;
        if (status.Length == 0 || response.Crew != default)
        {
            if (status.Length > 0) status += "\n";
            status += FireBellMobilization.Describe(response, _loc);
        }
        if (state.Closure is null && response.Turnback is { } turnback)
            status += "\n" + _loc.T(turnback.Message);
        if (state.Closure is null)
            status += "\n" + _loc.T("Wildfire.FireBell.Staffed", state.Staffing.Staffed, state.Staffing.Participants);
        if (state.Returns is { } water && (state.Closure is null || water > 0))
            status += (state.Closure is null ? " · " : "\n") +
                _loc.T("Wildfire.FireBell.Returns", water, FireBellStation.BrigadeLimit);
        return status;
    }
}
