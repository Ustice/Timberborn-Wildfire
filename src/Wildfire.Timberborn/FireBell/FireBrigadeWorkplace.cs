using Timberborn.DuplicationSystem;
using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.BlockSystem;
using Timberborn.Persistence;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Player consent to interrupt this workplace; every existing workplace starts protected.</summary>
public sealed class FireBrigadeWorkplace : BaseComponent, IAwakableComponent, IPersistentEntity, IDuplicable<FireBrigadeWorkplace>, IFinishedStateListener
{
    private readonly FireBellRoster _roster;
    public FireBrigadeWorkplace(FireBellRoster roster) => _roster = roster;

    private static readonly ComponentKey Key = new("Wildfire.FireBrigadeWorkplace");
    private static readonly PropertyKey<bool> VolunteersKey = new("Volunteers");
    public Workplace Workplace { get; private set; } = null!;
    public bool Supported { get; private set; }
    public bool Volunteers { get; private set; }

    // A workplace may have employees starting on different sides of a fire.
    // Only a survey from the new departure can authorize tank backup.
    internal int FirstEmployee { get; private set; }

    internal void StartAfter(BorrowedDutyExecutor previous)
    {
        FirstEmployee = 0;
        var staff = Workplace.AssignedWorkers;
        if (!previous || staff.Count < 2) return;
        var prior = previous.GetComponent<Worker>();
        for (int i = 0; i < staff.Count; i++)
            if (ReferenceEquals(staff[i], prior)) { FirstEmployee = i + 1; return; }
    }

    public void Awake()
    {
        Workplace = GetComponent<Workplace>();
        Supported = GetComponent<TemplateSpec>().TemplateName.EndsWith(".Folktails", StringComparison.Ordinal) &&
            GetComponent<FireBellStation>() is null && GetComponent<Wildfire.Timberborn.Mist.MistTower>() is null;
    }

    public void OnEnterFinishedState()
    {
        if (Supported) _roster.Workplaces.Register(GetComponent<EntityComponent>().EntityId, this);
    }

    public void OnExitFinishedState()
    {
        if (Supported) _roster.Workplaces.Remove(GetComponent<EntityComponent>().EntityId, this);
    }

    // Only inspect the selected workplace. Opting out can leave a volunteer
    // walking back, so consent alone cannot tell us who is still away.
    internal (int Away, BorrowedDutyExecutor? Volunteer) ObserveVolunteers()
    {
        var staff = Workplace.AssignedWorkers;
        var priority = BucketDuty.None;
        BorrowedDutyExecutor? volunteer = null;
        int away = 0;
        for (int i = 0; i < staff.Count; ++i)
        {
            var worker = staff[i];
            if (!worker) continue;
            var actor = worker.GetComponent<BorrowedDutyExecutor>();
            if (!actor) continue;
            var duty = actor.DutyFor(Workplace);
            if (duty == BucketDuty.None) continue;
            ++away;
            if (duty <= priority) continue;
            priority = duty;
            volunteer = actor;
        }
        return (away, volunteer);
    }

    public void SetVolunteers(bool value)
    {
        Volunteers = Supported && value;
        if (Volunteers) return;
        // Revocation applies to already borrowed workers too; cargo keeps its independent recovery binding.
        foreach (var worker in Workplace.AssignedWorkers)
            if (worker) worker.GetComponent<BorrowedDutyExecutor>()?.RecallFrom(Workplace);
    }

    public bool IsDuplicable => Supported;

    public void DuplicateFrom(FireBrigadeWorkplace source)
    {
        if (Supported && source.Supported && Volunteers != source.Volunteers)
            SetVolunteers(source.Volunteers);
    }

    public void Save(IEntitySaver saver) => saver.GetComponent(Key).Set(VolunteersKey, Volunteers);

    public void Load(IEntityLoader loader)
    {
        Volunteers = Supported && loader.TryGetComponent(Key, out var state) && state.Get(VolunteersKey);
    }
}
