using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.EntitySystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Workshops;
using Timberborn.WorkSystem;
using Timberborn.TemplateSystem;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Ignition;

/// <summary>Register potential owners once; observe current native eligibility at an opportunity.</summary>
public sealed class NaturalIgnitionSource : BaseComponent, IPostInitializableEntity, IDeletableEntity
{
    private readonly NaturalIgnitionRegistry _registry;
    private BlockObject _block = null!;
    private LivingNaturalResource? _living;
    private Manufactory? _factory;
    private Workplace? _workplace;
    internal Guid Id { get; private set; }
    internal NaturalIgnitionKind Kind { get; private set; }
    internal BlockObject Block => _block;
    internal string TemplateName { get; private set; } = string.Empty;

    public NaturalIgnitionSource(NaturalIgnitionRegistry registry) => _registry = registry;

    public void PostInitializeEntity()
    {
        _block = GetComponent<BlockObject>();
        if (_block.IsPreview) return;
        TemplateName = GetComponent<TemplateSpec>().TemplateName;
        _living = GetComponent<LivingNaturalResource>();
        if (_living is not null && (TimberbornEntityComponentCells.IsTreeName(_block.Name) ||
            TimberbornEntityComponentCells.IsVegetationName(_block.Name))) Kind = NaturalIgnitionKind.DeadVegetation;
        else if (IsFireUsingTemplate(TemplateName))
        {
            Kind = NaturalIgnitionKind.FireUsingBuilding;
            _factory = GetComponent<Manufactory>();
            _workplace = GetComponent<Workplace>();
        }
        else return;
        Id = GetComponent<EntityComponent>().EntityId;
        _registry.Add(this);
    }

    // Workplace.Enabled may remain true after the player pauses a workshop.
    internal bool Paused => _workplace is not null && _workplace.GetComponent<PausableBuilding>() is { Paused: true };

    internal bool Active => this && _block && _block.Positioned && _block.IsFinished &&
        (Kind == NaturalIgnitionKind.DeadVegetation ? _living is { IsDead: true } : WorkshopActive());

    private bool WorkshopActive()
    {
        // Native HasFuel dereferences the recipe and also accepts recipes needing no fuel.
        // IsReadyToProduce includes the actual stock and remaining-fuel check.
        if (_factory?.CurrentRecipe is not { ConsumesFuel: true } || _workplace is not { Enabled: true } || Paused)
            return false;
        return _factory.IsReadyToProduce && _workplace.AssignedWorkers.Any(worker =>
            worker.Employed && worker.GetComponent<WorkerWorkingHours>().AreWorkingHours);
    }

    // Exact native templates with fuel-burning production; ordinary buildings are excluded.
    internal static bool IsFireUsingTemplate(string name) => name is
        "Grill.Folktails" or "Bakery.Folktails" or "Smelter.Folktails" or "Smelter.IronTeeth";

    public void DeleteEntity() => _registry.Remove(this);
}
