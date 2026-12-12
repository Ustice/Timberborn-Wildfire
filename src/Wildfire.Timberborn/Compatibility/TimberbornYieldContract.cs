#nullable enable
using System.Reflection;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;
using Timberborn.Goods;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Compatibility;

// The native serialization policy and the private field contract must match one
// complete reviewed build. Selecting per-assembly hashes would admit mixed builds.
internal sealed class TimberbornYieldContract
{
    private static readonly Lazy<TimberbornYieldContract> Reviewed = new(() => new());
    internal static TimberbornYieldContract Instance => Reviewed.Value;
    internal readonly FieldInfo Quantity;
    private readonly FieldInfo _initial;
    private readonly FieldInfo? _persist;

    private TimberbornYieldContract()
    {
        string directory = Path.GetDirectoryName(typeof(Yielder).Assembly.Location)!;
        var profile = Identify(directory, Yielding, Gathering, Cutting, Goods, ReservableSystem,
            BaseComponentSystem, WorldPersistence, NaturalResourcesModelSystem, TimeSystem,
            TemplateInstantiation, EntitySystem);
        if (profile == NativeBuild.Unknown)
            throw new InvalidOperationException("Plant yield is not reviewed for this assembly set.");

        Quantity = RequireField<GoodAmount>("_yield");
        _initial = RequireField<GoodAmount>("_initialYield");
        if (profile == NativeBuild.Steam1129) _persist = RequireField<bool>("_persistYield");
    }

    internal bool UsesNativePersistence(Yielder yielder) => _persist == null || (bool)_persist.GetValue(yielder)!;
    internal GoodAmount Current(Yielder yielder) => (GoodAmount)Quantity.GetValue(yielder)!;
    internal GoodAmount Initial(Yielder yielder) => (GoodAmount)_initial.GetValue(yielder)!;

    private static FieldInfo RequireField<T>(string name)
    {
        var field = typeof(Yielder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
        if (field is null || field.FieldType != typeof(T) || field.IsStatic || field.IsInitOnly)
            throw new InvalidOperationException($"Native yield field {name} changed.");
        return field;
    }
}
