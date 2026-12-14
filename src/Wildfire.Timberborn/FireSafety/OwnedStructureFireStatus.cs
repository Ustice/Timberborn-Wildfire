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
    private readonly ILoc _loc;
    public OwnedStructureFireStatus(ILoc loc) => _loc = loc;

    private StatusToggle? _danger;
    private StatusToggle? _damage;

    internal bool Dangerous => _danger?.IsActive == true;
    // The hot icon takes precedence over the damage icon. Devices still need
    // the underlying damage flag while both conditions hold.
    internal bool Damaged { get; private set; }

    internal string Describe() => $"fire_heat_status={_danger?.IsActive == true} fire_damage_status={_damage?.IsActive == true}";

    internal bool Matches(bool damaged, bool dangerous) =>
        Damaged == damaged && Dangerous == dangerous && (_damage?.IsActive == true) == (damaged && !dangerous);

    internal void Apply(bool damaged, bool dangerous)
    {
        Damaged = damaged;
        if (_danger is null)
        {
            if (!damaged && !dangerous) return;
            // A fire closure does not change the gate height. Calling it closed
            // would tell players that the gate is holding water even when open.
            string template = GetComponent<TemplateSpec>().TemplateName;
            bool passive = GetComponent<Floodgate>() ||
                TimberbornOwnedStructureRebuildApi.IsSinglePlatform(template);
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
        // Heat is the immediate reason to keep away; lasting damage remains visible once it cools.
        Set(_danger, dangerous);
        Set(_damage!, damaged && !dangerous);
    }

    // A hot stretch of dirt path can close without burning. Keep its status
    // available on selection without drawing a line of flames over the road.
    internal static StatusToggle HeatWarning(string template, string description) =>
        template == "Path"
            ? StatusToggle.CreatePriorityStatus("WildfireBurningStatus", description)
            : StatusToggle.CreatePriorityStatusWithFloatingIcon("WildfireBurningStatus", description, delayInHours: 0f);

    private static void Set(StatusToggle status, bool active)
    {
        if (active) status.Activate(); else status.Deactivate();
    }
}
