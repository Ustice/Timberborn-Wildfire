using System.Reflection;
namespace Wildfire.Timberborn.Tests;

internal static class NativeSoilFixture
{
    internal const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal static readonly NativeManagedTestContext Native = NativeManagedTestContext.ProxyContracts;
    internal static object Proxy(string name, Func<MethodInfo, object?> get) => NativePersistenceProxy.Create(T(name), (method, _) => get(method));
    internal static Type Mod(string name) => Native.LoadMod().GetType("Wildfire.Timberborn." + name, true)!;
    internal static Type T(string name) => Native.LoadNative("Timberborn." + name.Split('.')[0]).GetType("Timberborn." + name, true)!;
    internal static object Vector(int x, int y) => Activator.CreateInstance(Native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector2Int")!, x, y)!;
    internal static object View(Array data) => Activator.CreateInstance(T("Common.ReadOnlyArray`1").MakeGenericType(data.GetType().GetElementType()!), data)!;
    internal static object New(string name, params object?[] args) => Activator.CreateInstance(T(name), Flags, null, args, null)!;
    internal static object Get(object owner, string name) => owner.GetType().GetProperty(name, Flags)!.GetValue(owner)!;
    internal static void Set(object owner, string name, object data) => owner.GetType().GetField(name, Flags)!.SetValue(owner, data);
    internal static object Call(object owner, string name, params object[] args) => owner.GetType().GetMethods(Flags).Single(m =>
        m.Name == name && !m.IsGenericMethodDefinition && m.GetParameters().Length == args.Length).Invoke(owner, args)!;
    internal static object Field(object owner, string name) => owner.GetType().GetField(name, Flags)!.GetValue(owner)!;

    internal static Array SoilDeposits(params (int Cell, int Strength)[] items)
    {
        var type = Mod("Ash.TimberbornTaintedAshSoilPoisoningCandidate");
        var result = Array.CreateInstance(type, items.Length);
        for (int i = 0; i < items.Length; i++)
            result.SetValue(Activator.CreateInstance(type, items[i].Cell, items[i].Strength), i);
        return result;
    }

    internal static object EmptyWorld()
    {
        var version = T("Versioning.Version").GetMethod("Create")!.Invoke(null, ["1.1.2.9-2ca4f6e-xsm"]);
        return New("WorldSerialization.SerializedWorld", version);
    }
}
