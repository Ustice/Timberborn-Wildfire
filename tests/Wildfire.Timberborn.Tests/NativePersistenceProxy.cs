using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public class NativePersistenceProxy : DispatchProxy
{
    private Func<MethodInfo, object?[], object?> _call = null!;
    internal static object Create(Type contract, Func<MethodInfo, object?[], object?> call)
    {
        var proxy = (NativePersistenceProxy)Create(contract, typeof(NativePersistenceProxy));
        proxy._call = call; return proxy;
    }
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => _call(targetMethod!, args ?? Array.Empty<object?>());
}
