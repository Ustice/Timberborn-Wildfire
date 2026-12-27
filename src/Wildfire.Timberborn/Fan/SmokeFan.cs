using Bindito.Core;
using Timberborn.BaseComponentSystem;
using Timberborn.BlueprintSystem;
using Timberborn.BlockSystem;
using Timberborn.DuplicationSystem;
using Timberborn.EntityPanelSystem;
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
        Bind<FanFragment>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<Panel>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
    }

    private sealed class Panel : IProvider<EntityPanelModule>
    {
        private readonly FanFragment _fragment;
        public Panel(FanFragment fragment) => _fragment = fragment;

        public EntityPanelModule Get()
        {
            EntityPanelModule.Builder builder = new();
            builder.AddMiddleFragment(_fragment, 0);
            return builder.Build();
        }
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

public sealed class SmokeFan : BaseComponent, IAwakableComponent, IFinishedStateListener, IPersistentEntity, IDuplicable<SmokeFan>
{
    private static readonly ComponentKey Key = new("Wildfire.SmokeFan");
    private static readonly PropertyKey<int> Credit = new("Fraction");
    private static readonly PropertyKey<bool> UpdraftKey = new("Updraft");
    private readonly TimberbornFireRuntime _runtime;
    private MechanicalNode _node = null!;
    private bool _finished;

    public SmokeFan(TimberbornFireRuntime runtime) => _runtime = runtime;

    public bool Updraft { get; internal set; }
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

    // Copy the player's choice. Motor credit stays with the physical machine.
    public void DuplicateFrom(SmokeFan source) => Updraft = source.Updraft;

    public void Save(IEntitySaver saver)
    {
        var data = saver.GetComponent(Key);
        data.Set(Credit, Draft.Remainder);
        data.Set(UpdraftKey, Updraft);
    }

    public void Load(IEntityLoader loader)
    {
        if (!loader.TryGetComponent(Key, out var data)) return;
        if (data.Has(Credit)) Draft = new(data.Get(Credit));
        Updraft = data.Has(UpdraftKey) && data.Get(UpdraftKey);
    }
}
