using Bindito.Core;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.Runtime;

// Coalesce lifecycle notifications until the next fire tick, after native creation/deletion completes.
public sealed class TimberbornNativeMembershipLifecycle : BaseComponent,
    IPostInitializableEntity, IDeletableEntity, IFinishedStateListener
{
    private readonly TimberbornFireRuntime _runtime;
    public TimberbornNativeMembershipLifecycle(TimberbornFireRuntime runtime) => _runtime = runtime;
    public void PostInitializeEntity() => Notify();
    public void DeleteEntity() => Notify(deleted: true);
    public void OnEnterFinishedState() => Notify();
    public void OnExitFinishedState() => Notify();
    private void Notify(bool deleted = false)
    {
        if (TryGetComponent(out BlockObject block) && !block.IsPreview)
            _runtime.NotifyNativeMembershipChanged(GetComponent<EntityComponent>().EntityId, deleted);
    }
}

[Context("Game")]
public sealed class TimberbornNativeMembershipLifecycleConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<TimberbornNativeMembershipLifecycle>().AsTransient();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
    }
    private sealed class Module : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<BlockObject, TimberbornNativeMembershipLifecycle>();
            return builder.Build();
        }
    }
}
