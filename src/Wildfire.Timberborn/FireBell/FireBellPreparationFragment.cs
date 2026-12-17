using Timberborn.CameraSystem;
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
    private VisualElement _root = null!;
    private Label _status = null!;
    private Toggle _volunteers = null!, _tankBackup = null!;
    private Label _tankHelp = null!;
    private readonly record struct BellState(string? Closure, int Keepers, int Capacity,
        int Participants, BrigadeReport Response);

    private BellState? _displayed;
    private FireBellStation? _bell;
    private OwnedStructureFireStatus? _fire;
    private FireBrigadeWorkplace? _donor;

    private readonly FireBellMobilization _mobilization;
    private readonly CameraService _camera;
    private readonly FireSafetyField _field;
    private readonly WardenTargetSelector _targets;
    private ApproachLocator _locator = null!;
    private ResponseFireLocator _fires = null!;

    public FireBellPreparationFragment(ILoc loc, FireBellMobilization mobilization, FireSafetyField field, CameraService camera,
        WardenTargetSelector targets)
    {
        _loc = loc;
        _mobilization = mobilization;
        _camera = camera;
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
        _locator = new(_loc, _field, point => _camera.MoveTargetTo(point));
        _root.Add(_locator.Button);
        _volunteers = AddToggle("Wildfire.FireBell.Volunteers");
        _volunteers.RegisterValueChangedCallback(change => _donor?.SetVolunteers(change.newValue));
        _tankBackup = AddToggle("Wildfire.FireBell.AllowTank");
        _tankBackup.RegisterValueChangedCallback(change =>
        {
            if (_bell is null || !_bell || !_bell.Finished) return;
            _bell.AllowTankWater = change.newValue;
            UpdateFragment();
        });
        _tankHelp = new Label(_loc.T("Wildfire.FireBell.TankHelp"));
        _tankHelp.style.whiteSpace = WhiteSpace.Normal;
        _root.Add(_tankHelp);
        ClearFragment();
        return _root;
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
        _displayed = null;
        _bell = entity.GetComponent<FireBellStation>();
        _fire = _bell ? entity.GetComponent<OwnedStructureFireStatus>() : null;
        _donor = entity.GetComponent<FireBrigadeWorkplace>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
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
        bool tankControl = bell && _bell!.Finished;
        _tankBackup.style.display = tankControl ? DisplayStyle.Flex : DisplayStyle.None;
        _tankHelp.style.display = tankControl ? DisplayStyle.Flex : DisplayStyle.None;
        if (bell)
        {
            var station = _bell!;
            _tankBackup.SetValueWithoutNotify(station.AllowTankWater);
            var closure = Closure(station.Finished, station.Operational, _fire?.Dangerous == true, _fire?.Damaged == true);
            var state = closure is null
                ? new BellState(null, station.Workplace.NumberOfAssignedWorkers, station.Workplace.MaxWorkers,
                    station.ParticipatingWorkplaces, _mobilization.Observe(station))
                : new BellState(closure, 0, 0, 0, default);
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

    internal static string? Closure(bool finished, bool operational, bool hot, bool damaged) =>
        !finished ? "Wildfire.FireBell.Construction" :
        hot ? "Wildfire.FireBell.Hot" :
        damaged ? "Wildfire.FireBell.Damaged" :
        !operational ? "Wildfire.FireBell.Paused" : null;

    private string Describe(BellState state)
    {
        string status = state.Closure is { } key ? _loc.T(key) :
            _loc.T("Wildfire.FireBell.Keepers", state.Keepers, state.Capacity) +
            "\n" + FireBellMobilization.Describe(state.Response, _loc) +
            "\n" + _loc.T("Wildfire.FireBell.Participants", state.Participants);
        return status + "\n" + _loc.T("Wildfire.FireBell.Coverage", FireBellStation.ResponseRange, FireBellStation.BrigadeLimit);
    }
}
