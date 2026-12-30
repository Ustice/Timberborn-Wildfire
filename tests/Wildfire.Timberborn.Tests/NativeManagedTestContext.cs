using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Wildfire.Timberborn.Tests;

/// <summary>Loads installed managed code for field/IL contracts, without constructing a game entity.</summary>
internal sealed class NativeManagedTestContext : AssemblyLoadContext, IDisposable
{
    // DispatchProxy's generated assembly resolves same-name native interfaces through its
    // first loaded assembly identity. All proxy fixtures must share that identity, while
    // their mutable native service instances stay independent.
    public static NativeManagedTestContext ProxyContracts { get; } = new(collectible: false);
    public string ManagedPath { get; } = typeof(NativeManagedTestContext).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(attribute => attribute.Key == "TimberbornManagedPath").Value!;
    public NativeManagedTestContext(bool collectible = true) : base(isCollectible: collectible) { }
    public Assembly LoadMod() => LoadFromAssemblyPath(typeof(TimberbornCompatibilityReport).Assembly.Location);
    public Assembly LoadNative(string name) => LoadFromAssemblyPath(Path.Combine(ManagedPath, name + ".dll"));

    // Bind the real GetComponent lookup without a Unity scene. Lifecycle callbacks
    // query interfaces, so fixtures must name those in addition to concrete types.
    internal void AttachComponents(List<object> components, params Type[] contracts)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var system = LoadNative("Timberborn.BaseComponentSystem");
        var cacheType = system.GetType("Timberborn.BaseComponentSystem.ComponentCache", true)!;
        var indexType = system.GetType("Timberborn.BaseComponentSystem.TypeIndexMap", true)!;
        var listType = LoadNative("Timberborn.Common").GetType("Timberborn.Common.ReadOnlyList`1", true)!;
        var view = Activator.CreateInstance(listType.MakeGenericType(typeof(object)), flags, null, [components], null)!;
        var index = Activator.CreateInstance(indexType)!;
        var register = indexType.GetMethod("CacheType")!;
        foreach (var type in components.Select(c => c.GetType()).Concat(contracts).Distinct())
            register.MakeGenericMethod(type).Invoke(index, [view]);

        var cache = RuntimeHelpers.GetUninitializedObject(cacheType);
        cacheType.GetField("_components", flags)!.SetValue(cache, components);
        cacheType.GetField("_typeIndexMap", flags)!.SetValue(cache, index);
        // Template specs participate in lookup but have no component cache of their own.
        var baseComponent = system.GetType("Timberborn.BaseComponentSystem.BaseComponent", true)!;
        var field = baseComponent.GetField("_componentCache", flags)!;
        foreach (var component in components.Where(baseComponent.IsInstanceOfType)) field.SetValue(component, cache);
    }

    protected override Assembly? Load(AssemblyName name)
    {
        if (name.Name is null || !(name.Name.StartsWith("Timberborn.") || name.Name.StartsWith("UnityEngine.") ||
            name.Name.StartsWith("Unity.RenderPipelines.") || name.Name.StartsWith("Bindito."))) return null;
        string path = Path.Combine(ManagedPath, name.Name + ".dll");
        return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
    }
    public void Dispose() { if (IsCollectible) Unload(); }
}
