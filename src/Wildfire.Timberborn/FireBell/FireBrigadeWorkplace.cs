using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.BlockSystem;
using Timberborn.Persistence;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Player consent to interrupt this workplace; every existing workplace starts protected.</summary>
public sealed class FireBrigadeWorkplace : BaseComponent, IAwakableComponent, IPersistentEntity, IFinishedStateListener
{
    private readonly FireBellRoster _roster;
    public FireBrigadeWorkplace(FireBellRoster roster) => _roster = roster;

    private static readonly ComponentKey Key = new("Wildfire.FireBrigadeWorkplace");
    private static readonly PropertyKey<bool> VolunteersKey = new("Volunteers");
    public Workplace Workplace { get; private set; } = null!;
    public bool Supported { get; private set; }
    public bool Volunteers { get; private set; }

    public void Awake()
    {
        Workplace = GetComponent<Workplace>();
        Supported = GetComponent<TemplateSpec>().TemplateName.EndsWith(".Folktails", StringComparison.Ordinal) &&
            GetComponent<FireBellStation>() is null;
    }

    public void OnEnterFinishedState()
    {
        if (Supported) _roster.Workplaces.Register(GetComponent<EntityComponent>().EntityId, this);
    }

    public void OnExitFinishedState()
    {
        if (Supported) _roster.Workplaces.Remove(GetComponent<EntityComponent>().EntityId, this);
    }

    public void SetVolunteers(bool value)
    {
        Volunteers = Supported && value;
        if (Volunteers) return;
        // Revocation applies to already borrowed workers too; cargo keeps its independent recovery binding.
        foreach (var worker in Workplace.AssignedWorkers)
            worker.GetComponent<BorrowedDutyExecutor>()?.RequestCancel();
    }

    public void Save(IEntitySaver saver) => saver.GetComponent(Key).Set(VolunteersKey, Volunteers);

    public void Load(IEntityLoader loader)
    {
        Volunteers = Supported && loader.TryGetComponent(Key, out var state) && state.Get(VolunteersKey);
    }
}
