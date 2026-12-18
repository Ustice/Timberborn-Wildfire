using Timberborn.TemplateSystem;
using Timberborn.BaseComponentSystem;
using Timberborn.StatusSystem;
using Timberborn.Localization;
using Timberborn.WaterBuildings;
using Wildfire.Timberborn.Automation;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>Native-body lifetime presentation; durable damage and heat remain owned-session authority.</summary>
public sealed class OwnedStructureFireStatus : BaseComponent
{
    // References live on the structure so removing it also drops the lookup.
    internal StructureClosureComponents? ClosureComponents { get; set; }

    private readonly ILoc _loc;
    public OwnedStructureFireStatus(ILoc loc) => _loc = loc;

    private StatusToggle? _danger;
    private StatusToggle? _damage;

    private StatusToggle? _localDanger;
    private StatusToggle? _localDamage;

    internal bool Dangerous => _danger?.IsActive == true || _localDanger?.IsActive == true;
    private bool ShowingDamage => _damage?.IsActive == true || _localDamage?.IsActive == true;
    internal bool HasMarker(bool hot) => (hot ? _danger : _damage)?.IsActive == true;
    // The hot icon takes precedence over the damage icon. Devices still need
    // the underlying damage flag while both conditions hold.
    internal bool Damaged { get; private set; }

    internal string Describe() => $"fire_heat_status={Dangerous} fire_damage_status={ShowingDamage}";

    internal bool Matches(bool damaged, bool dangerous, bool grouped = false) =>
        Damaged == damaged && Dangerous == dangerous && ShowingDamage == (damaged && !dangerous) &&
        (!dangerous && !damaged || HasMarker(dangerous) != grouped);

    internal void Apply(bool damaged, bool dangerous, bool grouped = false)
    {
        Damaged = damaged;
        if (_danger is null)
        {
            if (!damaged && !dangerous) return;
            // A fire closure does not change the gate height. Calling it closed
            // would tell players that the gate is holding water even when open.
            string template = GetComponent<TemplateSpec>().TemplateName;
            bool passive = GetComponent<Floodgate>() ||
                TimberbornOwnedStructureRebuildApi.IsSinglePlatform(template) ||
                TimberbornOwnedStructureRebuildApi.IsPowerShaft(template);
            bool heatWarning = passive || GetComponent<FieldSensor>();
            string warning = template == "Path" ? "Wildfire.Status.PathHot" :
                heatWarning ? "Wildfire.Status.GateHot" : "Wildfire.Status.Hot";
            _danger = HeatWarning(template, _loc.T(warning));
            _damage = StatusToggle.CreatePriorityStatusWithFloatingIcon("WildfireStructureDamageStatus",
                _loc.T(passive ? "Wildfire.Status.GateDamage" : "Wildfire.Status.Damage"), delayInHours: 0f);
            var subject = GetComponent<StatusSubject>();
            subject.RegisterStatus(_danger);
            subject.RegisterStatus(_damage);
        }
        // Floating visibility is immutable on a native status. Only register
        // selection-only alternatives for a building that actually needs one.
        if (grouped && _localDanger is null)
        {
            var subject = GetComponent<StatusSubject>();
            _localDanger = Local(_danger);
            _localDamage = Local(_damage!);
            subject.RegisterStatus(_localDanger);
            subject.RegisterStatus(_localDamage);
        }
        bool repair = damaged && !dangerous;
        _danger.Toggle(dangerous && !grouped);
        _damage!.Toggle(repair && !grouped);
        _localDanger?.Toggle(dangerous && grouped);
        _localDamage?.Toggle(repair && grouped);
    }

    // A hot stretch of dirt path can close without burning. Keep its status
    // available on selection without drawing a line of flames over the road.
    internal static StatusToggle HeatWarning(string template, string description) =>
        template == "Path"
            ? StatusToggle.CreatePriorityStatus("WildfireBurningStatus", description)
            : StatusToggle.CreatePriorityStatusWithFloatingIcon("WildfireBurningStatus", description, delayInHours: 0f);

    private static StatusToggle Local(StatusToggle source)
    {
        var spec = source.StatusSpecification;
        return StatusToggle.CreatePriorityStatus(spec.SpriteName, spec.StatusDescription);
    }
}
