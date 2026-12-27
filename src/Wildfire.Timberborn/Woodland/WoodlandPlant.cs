using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Persistence;
using Timberborn.TemplateSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace Wildfire.Timberborn.Woodland;

internal enum TendedBy { None, Forester, Lumberjack, Gatherer }

// Time belongs to the living plant. A new tree on the same tile starts from zero.
public sealed class WoodlandPlant : BaseComponent,
    IPostInitializableEntity, IDeletableEntity, IPersistentEntity
{
    private readonly WoodlandCare _care;

    public WoodlandPlant(WoodlandCare care)
    {
        _care = care;
    }

    private static readonly ComponentKey Key = new("Wildfire.WoodlandCare");
    private static readonly PropertyKey<int> Work = new("WorkSteps");
    private LivingNaturalResource? _living;

    internal Vector3Int Position { get; private set; }
    internal string Species { get; private set; } = string.Empty;
    internal bool Tree { get; private set; }
    internal bool Alive => _living is { IsDead: false };
    internal TendedBy Provider { get; private set; }
    internal int WorkSteps { get; private set; }
    internal bool Managed => Provider != TendedBy.None && WorkSteps >= _care.RequiredSteps;

    public void PostInitializeEntity()
    {
        var block = GetComponent<BlockObject>();
        if (block.IsPreview || !block.Positioned) return;
        _living = GetComponent<LivingNaturalResource>();
        if (_living is null) return;
        Tree = GetComponent<TreeComponentSpec>() is not null;
        Position = block.Coordinates;
        Species = GetComponent<TemplateSpec>().TemplateName;
        _living.Died += Changed;
        _living.ReversedDeath += Changed;
        _care.Add(this);
    }

    private void Changed(object sender, EventArgs args) => _care.Refresh(this);

    public void DeleteEntity()
    {
        if (_living is null) return;
        _living.Died -= Changed;
        _living.ReversedDeath -= Changed;
        _care.Remove(this);
        _living = null;
    }

    internal void Assign(TendedBy provider)
    {
        Provider = provider;
        if (provider == TendedBy.None) WorkSteps = 0;
    }

    internal void Tend() => WorkSteps++;

    public void Save(IEntitySaver saver)
    {
        if (WorkSteps > 0 && Alive) saver.GetComponent(Key).Set(Work, WorkSteps);
    }

    public void Load(IEntityLoader loader)
    {
        if (loader.TryGetComponent(Key, out var data))
            WorkSteps = Math.Max(0, data.Get(Work));
    }
}
