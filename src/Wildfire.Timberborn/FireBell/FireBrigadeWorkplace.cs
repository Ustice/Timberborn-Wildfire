using Timberborn.BaseComponentSystem;
using Timberborn.Persistence;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Player consent to interrupt this workplace; every existing workplace starts protected.</summary>
public sealed class FireBrigadeWorkplace : BaseComponent, IAwakableComponent, IPersistentEntity
{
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
