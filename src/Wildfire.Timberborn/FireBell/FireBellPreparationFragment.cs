using Timberborn.CharacterModelSystem;
using Timberborn.CameraSystem;
using Timberborn.SelectionSystem;
using Timberborn.EntitySystem;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireResponse;
using Timberborn.BaseComponentSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireBell;

public sealed class FireBellPreparationFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly BrigadeMarkers _markers;
    private readonly ShoreLocator _bank;
    private VisualElement _root = null!;
    private Label _status = null!;
    private Toggle _volunteers = null!, _tankBackup = null!;
    private Label _tankHelp = null!;
    private int? _tankCount;
    private float _nextTankCheck;
    private readonly record struct BellState(string? Closure, int Keepers, int Capacity,
        BrigadeStaffing Staffing, BrigadeReport Response, int? Returns);

    private BellState? _displayed;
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
        WardenTargetSelector targets, EntitySelectionService selection, BrigadeMarkers markers, ResourceMarker marker)
    {
        _loc = loc;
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
        _root = new VisualElement { name = "WildfireFireBellPreparation" };
        _root.style.paddingLeft = 8;
        _root.style.paddingRight = 8;
        _root.style.paddingTop = 6;
        _root.style.paddingBottom = 6;
        _status = new Label();
        _status.style.whiteSpace = WhiteSpace.Normal;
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
        _tankBackup.RegisterValueChangedCallback(change =>
        {
            if (_bell is null || !_bell || !_bell.Finished) return;
            _bell.AllowTankWater = change.newValue;
            UpdateFragment();
        });
        _tankHelp = new Label(_loc.T("Wildfire.FireBell.TankHelp")) { name = "WildfireTankHelp" };
        _tankHelp.style.whiteSpace = WhiteSpace.Normal;
        _root.Add(_tankHelp);
        ClearFragment();
        return _root;
    }

    private void ShowVolunteer()
    {
        if (_bell is not { Finished: true } bell || !bell || _mobilization.FindVolunteer(bell) is not { } actor) return;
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
        // The game-toggle skin uses a pale caption on a dark background.
        // Both brigade controls sit on the light building details panel.
        if (toggle.Q<Label>() is { } caption)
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
        _nextTankCheck = 0;
        _bell = entity.GetComponent<FireBellStation>();
        _fire = _bell ? entity.GetComponent<OwnedStructureFireStatus>() : null;
        _donor = entity.GetComponent<FireBrigadeWorkplace>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _markers.Clear();
        _bank.Show(null);
        _bell = null;
        _fire = null;
        _donor = null;
        _fires.Refresh();
        _locator.Show(null);
        _root.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        bool bell = _bell is not null && _bell;
        bool donor = _donor is not null && _donor && _donor.Supported;
        if (!bell && !donor) { ClearFragment(); return; }
        _root.style.display = DisplayStyle.Flex;
        _fires.Refresh();
        _volunteers.style.display = donor ? DisplayStyle.Flex : DisplayStyle.None;
        bool finishedBell = bell && _bell!.Finished;
        _tankBackup.style.display = finishedBell ? DisplayStyle.Flex : DisplayStyle.None;
        _tankHelp.style.display = finishedBell ? DisplayStyle.Flex : DisplayStyle.None;
        _bank.Show(finishedBell ? _bell : null);
        if (!finishedBell) _markers.Clear();
        _showVolunteer.style.display = finishedBell && _markers.Track(_mobilization, _bell!)
            ? DisplayStyle.Flex : DisplayStyle.None;
        if (bell)
        {
            var station = _bell!;
            _tankBackup.SetValueWithoutNotify(station.AllowTankWater);
            var closure = BrigadePanel.Closure(station.Finished, station.Operational, _fire?.Dangerous == true, _fire?.Damaged == true);
            RefreshTankHelp(station, closure is null && station.AllowTankWater);
            int? returns = station.Finished ? station.Returns.AmountInStock(WardenEquipment.WaterId) : null;
            var state = closure is null
                ? new BellState(null, station.Workplace.NumberOfAssignedWorkers, station.Workplace.MaxWorkers,
                    station.Staffing, _mobilization.Observe(station), returns)
                : new BellState(closure, 0, 0, default, default, returns);
            var report = state.Response;
            _locator.Show(closure is null && report.Standby == BellStandby.NoApproach &&
                report.Crew == default && report.Pending == 0 ? station.Obstruction : null);
            if (_displayed == state) return;
            _status.text = Describe(state);
            _displayed = state;
            return;
        }
        _locator.Show(null);
        _volunteers.SetValueWithoutNotify(_donor!.Volunteers);
        _status.text = _loc.T(_donor.Volunteers ? "Wildfire.FireBell.Volunteering" : "Wildfire.FireBell.Protected");
    }

    private void RefreshTankHelp(FireBellStation station, bool enabled)
    {
        // Only the selected bell polls the district. Reservations and closures
        // can change without any change to the brigade or the physical stock.
        float now = UnityEngine.Time.unscaledTime;
        if (enabled && now < _nextTankCheck) return;
        _nextTankCheck = enabled ? now + .5f : 0;
        var count = enabled ? FireBellMobilization.CountBackupTanks(station) : null;
        if (_tankCount == count) return;
        _tankCount = count;
        _tankHelp.text = count switch
        {
            null => _loc.T("Wildfire.FireBell.TankHelp"),
            0 => _loc.T("Wildfire.FireBell.NoTankSurplus"),
            _ => _loc.T("Wildfire.FireBell.TankSurplus", count.Value) + "\n" + _loc.T("Wildfire.FireBell.TankHelp")
        };
    }

    private string Describe(BellState state)
    {
        string status = state.Closure is { } key ? _loc.T(key) :
            _loc.T("Wildfire.FireBell.Keepers", state.Keepers, state.Capacity) +
            "\n" + FireBellMobilization.Describe(state.Response, _loc) +
            "\n" + _loc.T("Wildfire.FireBell.Participants", state.Staffing.Participants, state.Staffing.Staffed);
        if (state.Returns is { } water)
            status += "\n" + _loc.T("Wildfire.FireBell.Returns", water, FireBellStation.BrigadeLimit);
        return status + "\n" + _loc.T("Wildfire.FireBell.Coverage", FireBellStation.ResponseRange, FireBellStation.BrigadeLimit);
    }
}
