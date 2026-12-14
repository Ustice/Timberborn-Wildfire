using System.Runtime.CompilerServices;
using Timberborn.Cutting;
using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Presence of either death-removal spec or decorator forbids retained natural yield.</summary>
internal static class TimberbornNativeYieldRemovalPolicy
{
    private static readonly Type Spec = typeof(Cuttable).Assembly.GetType(
        "Timberborn.Cutting.DeadCuttableYieldRemoverSpec", throwOnError: true)!;
    private static readonly Type Decorator = typeof(Cuttable).Assembly.GetType(
        "Timberborn.Cutting.DeadCuttableYieldRemover", throwOnError: true)!;
    private static readonly ConditionalWeakTable<EntityComponent, Observation> Observations = new();

    internal static bool HasDeathRemoval(EntityComponent entity)
    {
        var components = entity.AllComponents;
        if (Observations.TryGetValue(entity, out var previous) && previous.Components.Matches(components))
            return previous.HasRemoval;
        // Object types cannot change. Reuse is valid only while every current reference
        // matches, including specs absent from the native typed component index.
        var captured = new NativeListSnapshot<object>(components);
        bool hasRemoval = ContainsRemoval(captured.Items);
        Observations.Remove(entity);
        Observations.Add(entity, new(captured, hasRemoval));
        return hasRemoval;
    }

    internal static bool ContainsRemoval(object[] components) =>
        components.Any(component => Spec.IsInstanceOfType(component) || Decorator.IsInstanceOfType(component));

    private sealed record Observation(NativeListSnapshot<object> Components, bool HasRemoval);
}
