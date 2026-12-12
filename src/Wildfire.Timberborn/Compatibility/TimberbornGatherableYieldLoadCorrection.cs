#nullable enable
using Timberborn.Cutting;
using Bindito.Core;
using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.TemplateInstantiation;
using Timberborn.WorldPersistence;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Compatibility;

// GatherableYieldGrower can refill on Load. Resolve the exact named component
// after all Load calls and before native initialization and reservation reconciliation.
internal abstract class TimberbornPlantYieldCorrection : BaseComponent,
    IAwakableComponent, IPersistentEntity, IPreInitializableEntity
{
    protected IEntityLoader? _loader;
    public abstract void Awake();
    protected abstract bool HasGrower { get; }
    protected abstract Yielder Resolve();

    protected static Yielder RequireNamed(Yielder yielder, YielderSpec spec)
    {
        if (yielder is null || !ReferenceEquals(yielder.YielderSpec, spec) ||
            string.IsNullOrEmpty(spec.YielderComponentName) || yielder.ComponentName != spec.YielderComponentName)
            throw new InvalidOperationException("Native plant lost its exact named yielder.");
        return yielder;
    }

    public void Save(IEntitySaver saver) => TimberbornPlantYieldSave.SavePartial(Resolve(), saver);

    public void Load(IEntityLoader loader)
    {
        if (_loader is not null)
            throw new InvalidOperationException("Native plant load was staged twice.");
        _loader = loader ?? throw new ArgumentNullException(nameof(loader));
    }

    public void PreInitializeEntity()
    {
        var loader = _loader;
        _loader = null;
        if (loader is not null) TimberbornPlantYieldSave.Restore(Resolve(), loader, HasGrower);
    }
}

internal sealed class TimberbornGatherableYieldLoadCorrection : TimberbornPlantYieldCorrection
{
    protected override bool HasGrower => true;
    private Gatherable _gatherable = null!;
    public override void Awake() => _gatherable = GetComponent<Gatherable>();
    protected override Yielder Resolve() => RequireNamed(_gatherable.Yielder, _gatherable.YielderSpec);
}

internal sealed class TimberbornCuttableYieldLoadCorrection : TimberbornPlantYieldCorrection
{
    protected override bool HasGrower => false;
    private Cuttable _cuttable = null!;
    public override void Awake() => _cuttable = GetComponent<Cuttable>();
    protected override Yielder Resolve() => RequireNamed(_cuttable.Yielder, _cuttable.YielderSpec);
}

[Context("Game")]
internal sealed class TimberbornGatherableYieldLoadConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<TimberbornGatherableYieldLoadCorrection>().AsTransient();
        Bind<TimberbornCuttableYieldLoadCorrection>().AsTransient();
        MultiBind<TemplateModule>().ToProvider<ModuleProvider>().AsSingleton();
    }
    private sealed class ModuleProvider : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            TimberbornPartialYieldLoss.Verify(); // Before creating/loading affected entities.
            var builder = new TemplateModule.Builder();
            builder.AddDecorator<Gatherable, TimberbornGatherableYieldLoadCorrection>();
            builder.AddDecorator<Cuttable, TimberbornCuttableYieldLoadCorrection>();
            return builder.Build();
        }
    }
}
