using Timberborn.BaseComponentSystem;
using Timberborn.DuplicationSystem;
using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Mist;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class BrigadeSettingsBench
{
    public static void Run()
    {
        var keys = new HashSet<int>();
        for (int mask = 1; mask <= 255; mask++)
        {
            var (key, turns) = ResponseOutline.Tile(mask);
            keys.Add(key);
            for (int turn = 0; turn < turns; turn++) key = ((key >> 2) | (key << 6)) & 255;
            Require(key == mask, "Response boundary rotation changed the exposed sides");
        }
        Require(keys.Count == 69, "Unexpected number of Timberborn boundary assets");

        var original = new GameObject("Source");
        var copy = new GameObject("Copy");
        var duplicator = new Duplicator();
        try
        {
            var source = Site(original, "Folktails");
            source.SetVolunteers(true);
            var target = Site(copy, "Folktails");
            CreateWithSettings(source, target);
            Require(target.Volunteers, "New workplace did not inherit brigade permission");
            source.SetVolunteers(false);
            duplicator.Duplicate(source, target);
            Require(!target.Volunteers, "Paste did not revoke brigade permission");
            source.SetVolunteers(true);
            target = Site(copy, "IronTeeth");
            duplicator.Duplicate(source, target);
            Require(!target.IsDuplicable && !target.Volunteers, "Non-volunteer workplace recruited");

            var station = new WardenStation();
            var other = new WardenStation();
            Bind(original, station);
            station.SetReserveTarget(5);
            CreateWithSettings(station, other);
            Require(other.ReserveTarget == 5, "New Warden Station lost the water stock target");
            station.SetReserveTarget(20);
            duplicator.Duplicate(station, other);
            Require(other.ReserveTarget == 20, "Pasted Warden Station stock target did not change");
            station.SetReserveTarget(1);
            duplicator.Duplicate(station, other);
            Require(other.ReserveTarget == 1, "Pasting the default stock target did not clear the old order");

            var tower = new MistTower(null, null, null);
            var second = new MistTower(null, null, null);
            Bind(original, tower);
            tower.SetReserve(40);
            CreateWithSettings(tower, second);
            Require(second.Reserve == 40, "New mist tower lost the district water reserve");
            tower.SetReserve(200);
            duplicator.Duplicate(tower, second);
            Require(second.Reserve == 200, "Pasted tower reserve did not change");
            var operatorSite = new FireBrigadeWorkplace(new FireBellRoster());
            Bind(original, operatorSite, tower, new TemplateSpec { TemplateName = "Wildfire.MistTower.Folktails" }, Empty<Workplace>());
            operatorSite.Awake();
            Require(!operatorSite.IsDuplicable, "The tower operator can be recruited away during a fire");

            var bell = new FireBellStation(null) { AllowTankWater = true };
            var next = new FireBellStation(null);
            Bind(original, bell);
            CreateWithSettings(bell, next);
            Require(next.AllowTankWater, "New bell lost tank backup");
            bell.AllowTankWater = false;
            duplicator.Duplicate(bell, next);
            Require(!next.AllowTankWater, "Pasted bell kept tank backup");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(copy);
            UnityEngine.Object.DestroyImmediate(original);
        }

        void CreateWithSettings(BaseComponent from, BaseComponent to)
        {
            var type = typeof(Duplicator).Assembly.GetType("Timberborn.DuplicationSystem.DuplicableInitializer", true);
            var initializer = (IPreInitializableEntity)Activator.CreateInstance(type, duplicator);
            Bind(copy, to, initializer, new DuplicationInit(from));
            initializer.PreInitializeEntity();
        }
    }

    private static FireBrigadeWorkplace Site(GameObject host, string faction)
    {
        var site = new FireBrigadeWorkplace(new FireBellRoster());
        var jobs = Empty<Workplace>();
        Set(jobs, "_assignedWorkers", new List<Worker>());
        Bind(host, site, jobs, new TemplateSpec { TemplateName = "Workplace." + faction });
        site.Awake();
        // Leave vanilla job settings out of the synthetic clipboard.
        Bind(host, site);
        return site;
    }
}
