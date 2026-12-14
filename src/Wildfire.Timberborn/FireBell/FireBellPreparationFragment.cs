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
    private Toggle _volunteers = null!;
    private FireBellStation? _bell;
    private FireBrigadeWorkplace? _donor;

    private readonly FireBellMobilization _mobilization;

    public FireBellPreparationFragment(ILoc loc, FireBellMobilization mobilization)
    {
        _loc = loc;
        _mobilization = mobilization;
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
        _volunteers = new Toggle { text = _loc.T("Wildfire.FireBell.Volunteers") };
        _volunteers.AddToClassList("game-toggle");
        _volunteers.AddToClassList("entity-panel__text");
        _volunteers.AddToClassList("entity-panel__toggle");
        _volunteers.RegisterValueChangedCallback(change => _donor?.SetVolunteers(change.newValue));
        _root.Add(_volunteers);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _bell = entity.GetComponent<FireBellStation>();
        _donor = entity.GetComponent<FireBrigadeWorkplace>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _bell = null;
        _donor = null;
        _root.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        bool bell = _bell is not null && _bell;
        bool donor = _donor is not null && _donor && _donor.Supported;
        if (!bell && !donor) { ClearFragment(); return; }
        _root.style.display = DisplayStyle.Flex;
        _volunteers.style.display = donor ? DisplayStyle.Flex : DisplayStyle.None;
        if (bell)
        {
            var station = _bell!;
            _status.text = !station.Finished ? _loc.T("Wildfire.FireBell.Construction") :
                !station.Operational ? _loc.T("Wildfire.FireBell.Paused") :
                _loc.T("Wildfire.FireBell.Keepers", station.Workplace.NumberOfAssignedWorkers, station.Workplace.MaxWorkers);
            if (station.Operational) _status.text += "\n" + _mobilization.Describe(station, _loc);
            if (station.Operational)
                _status.text += "\n" + _loc.T("Wildfire.FireBell.Participants", station.ParticipatingWorkplaces);
            _status.text += "\n" + _loc.T("Wildfire.FireBell.Coverage", FireBellStation.ResponseRange, FireBellStation.BrigadeLimit);
            return;
        }
        _volunteers.SetValueWithoutNotify(_donor!.Volunteers);
        _status.text = _loc.T(_donor.Volunteers ? "Wildfire.FireBell.Volunteering" : "Wildfire.FireBell.Protected");
    }
}
