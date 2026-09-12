using Bindito.Core;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.GoodStackSystem;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.Runtime;

// Notifications only: native cutting, cargo and deletion finish before the next fire dispatch.
public sealed class TimberbornTreeFuelLifecycle : BaseComponent,
    IPostInitializableEntity, IDeletableEntity
{
    private readonly TimberbornFireRuntime _runtime;
    private BlockObject? _block;
    private Cuttable? _cuttable;
    private GoodStack? _stack;

    public TimberbornTreeFuelLifecycle(TimberbornFireRuntime runtime) => _runtime = runtime;

    public void PostInitializeEntity()
    {
        var block = GetComponent<BlockObject>();
        if (block.IsPreview || !TimberbornEntityComponentCells.IsTreeName(block.Name)) return;
        _block = block;
        _cuttable = GetComponent<Cuttable>();
        _stack = GetComponent<GoodStack>();
        _cuttable.WasCut += OnChanged;
        _stack.GoodStackDisabled += OnChanged;
    }

    private void OnChanged(object sender, EventArgs args) => Notify();

    private void Notify()
    {
        if (_block is not { Positioned: true }) return;
        _runtime.QueueVacatedTreeCells(_block);
        _runtime.NotifyNativeMembershipChanged(_block.GetComponent<EntityComponent>().EntityId);
    }

    public void DeleteEntity()
    {
        Notify();
        if (_cuttable is not null) _cuttable.WasCut -= OnChanged;
        if (_stack is not null) _stack.GoodStackDisabled -= OnChanged;
        _block = null;
    }
}

[Context("Game")]
public sealed class TimberbornTreeFuelLifecycleConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<TimberbornTreeFuelLifecycle>().AsTransient();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<Cuttable, TimberbornTreeFuelLifecycle>();
            return builder.Build();
        }
    }
}
