using System.Reflection;

namespace Wildfire.Timberborn.Tests;

// xUnit owns one collectible context per test class. Share only the loaded code.
// Each contract constructs its own simulator, services and mutable world.
public sealed class NativeRuntimeContracts<T> : IDisposable
{
    private readonly NativeManagedTestContext _native = new();
    private readonly Type _suite;

    public NativeRuntimeContracts()
    {
        _native.LoadMod();
        var tests = _native.LoadFromAssemblyPath(typeof(T).Assembly.Location);
        _suite = tests.GetType(typeof(T).FullName!, throwOnError: true)!;
    }

    public void Run(string name)
    {
        var method = _suite.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static, Type.EmptyTypes)
            ?? throw new MissingMethodException(_suite.FullName, name);
        method.CreateDelegate<Action>()();
    }

    public void Dispose() => _native.Dispose();
}
