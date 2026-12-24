using Bindito.Core;
using Timberborn.BaseComponentSystem;
using Timberborn.BlueprintSystem;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.MechanicalSystem;
using Timberborn.Persistence;
using Timberborn.TemplateInstantiation;
using Timberborn.WorldPersistence;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Fan;

public sealed record WildfireSmokeFanSpec : ComponentSpec;

[Context("Game")]
public sealed class FanConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<SmokeFan>().AsTransient();
        Bind<FanRange>().AsTransient();
        Bind<FanOutletMarker>().AsTransient();
        Bind<FanRotor>().AsTransient();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            var builder = new TemplateModule.Builder();
            builder.AddDecorator<WildfireSmokeFanSpec, SmokeFan>();
            builder.AddDecorator<SmokeFan, FanRange>();
            builder.AddDecorator<SmokeFan, FanOutletMarker>();
            builder.AddDecorator<SmokeFan, FanRotor>();
            return builder.Build();
        }
    }
}

public sealed class SmokeFan : BaseComponent, IAwakableComponent, IFinishedStateListener, IPersistentEntity
{
    private static readonly ComponentKey Key = new("Wildfire.SmokeFan");
    private static readonly PropertyKey<int> Credit = new("Fraction");
    private readonly TimberbornFireRuntime _runtime;
    private MechanicalNode _node = null!;
    private bool _finished;

    public SmokeFan(TimberbornFireRuntime runtime) => _runtime = runtime;

    public FanDraft Draft { get; private set; }
    internal FanRange Range { get; private set; } = null!;

    public int Power => _finished && _node.IsConsuming && _node.ActiveAndPowered
        ? Math.Clamp((int)Math.Round(_node.PowerEfficiency * FanDraft.FullPower), 0, FanDraft.FullPower)
        : 0;

    public void Awake()
    {
        _node = GetComponent<MechanicalNode>();
        Range = GetComponent<FanRange>();
    }

    public void OnEnterFinishedState()
    {
        _finished = true;
        _runtime.SmokeControls.Fans.Register(GetComponent<EntityComponent>().EntityId, this);
    }

    public void OnExitFinishedState()
    {
        _runtime.SmokeControls.Fans.Remove(GetComponent<EntityComponent>().EntityId, this);
        _finished = false;
    }

    internal void Commit(FanDraft draft) => Draft = draft;

    public void Save(IEntitySaver saver) => saver.GetComponent(Key).Set(Credit, Draft.Remainder);

    public void Load(IEntityLoader loader)
    {
        if (loader.TryGetComponent(Key, out var data) && data.Has(Credit)) Draft = new(data.Get(Credit));
    }
}
