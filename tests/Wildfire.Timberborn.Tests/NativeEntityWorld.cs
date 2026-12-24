using System.Collections;
using System.Text;

namespace Wildfire.Timberborn.Tests;

// Exercise real component keys and native value formats without a Unity scene.
// Each write starts with a fresh world so omitted properties cannot leak through.
internal sealed class NativeEntityWorld
{
    private readonly NativeManagedTestContext _native;
    private readonly object _serializer;

    internal NativeEntityWorld(NativeManagedTestContext native)
    {
        _native = native;
        // The game's JToken.WriteTo overload differs from the test host's.
        native.LoadNative("Newtonsoft.Json");
        var reader = Create("SerializationSystem", "SerializedObjectReaderWriter", new object?[1]);
        _serializer = Create("WorldSerialization", "WorldSerializer", reader);
    }

    internal object Loader(string json) => Create("WorldPersistence", "EntityLoader", Entity(Read(json)));

    internal string Save(string emptyWorld, Action<object> save)
    {
        var world = Read(emptyWorld);
        save(Create("WorldPersistence", "EntitySaver", Entity(world)));
        using var bytes = new MemoryStream();
        Call(_serializer, "WriteToSaveEntryStream", bytes, world);
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private object Read(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return Call(_serializer, "ReadFromSaveEntryStream", stream);
    }

    private static object Entity(object world) => ((IEnumerable)Call(world, "Entities")).Cast<object>().Single();

    private object Create(string assembly, string type, params object?[] args) =>
        Activator.CreateInstance(_native.LoadNative($"Timberborn.{assembly}").GetType($"Timberborn.{assembly}.{type}")!, args)!;

    private static object Call(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method)!.Invoke(target, args)!;
}
