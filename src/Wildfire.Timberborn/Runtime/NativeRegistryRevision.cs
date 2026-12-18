using System.Reflection;
using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.Runtime;

// A revision proves only that the same Guid still resolves to the same
// reference (including absence). It says nothing about the entity's state.
// Call only on the reviewed registry during a settled read.
internal readonly struct NativeRegistryRevision
{
    private static readonly Func<EntityRegistry, NativeRegistryRevision>? Read = CreateReader();
    private readonly Dictionary<Guid, EntityComponent>? _entries;
    private readonly int _version;

    private NativeRegistryRevision(Dictionary<Guid, EntityComponent> entries, int version) =>
        (_entries, _version) = (entries, version);

    internal static NativeRegistryRevision Capture(EntityRegistry registry) => Read?.Invoke(registry) ?? default;

    internal bool Matches(NativeRegistryRevision other) => _entries is not null &&
        ReferenceEquals(_entries, other._entries) && _version == other._version;

    // Some runtimes leave the version unchanged on overwrite or removal.
    // Require invalidation for each operation even when the size is restored.
    private static Func<EntityRegistry, NativeRegistryRevision>? CreateReader()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var entries = typeof(EntityRegistry).GetField("_entities", flags);
        var type = typeof(Dictionary<Guid, EntityComponent>);
        var version = type.GetField("_version", flags) ?? type.GetField("version", flags);
        if (entries?.FieldType != type || version?.FieldType != typeof(int)) return null;
        try
        {
            NativeRegistryRevision ReadIndex(Dictionary<Guid, EntityComponent> index) =>
                new(index, (int)version.GetValue(index)!);
            var sample = new Dictionary<Guid, EntityComponent>();
            var key = Guid.Empty;
            var empty = ReadIndex(sample);
            sample.Add(key, null!);
            var added = ReadIndex(sample);
            sample[key] = null!;
            var replaced = ReadIndex(sample);
            sample.Remove(key);
            var removed = ReadIndex(sample);
            sample.Add(key, null!);
            var restored = ReadIndex(sample);
            sample.Clear();
            if (empty.Matches(added) || added.Matches(replaced) || replaced.Matches(removed) ||
                removed.Matches(restored) || restored.Matches(ReadIndex(sample))) return null;
            NativeRegistryRevision ReadRegistry(EntityRegistry registry) =>
                ReadIndex((Dictionary<Guid, EntityComponent>)entries.GetValue(registry)!);
            var probe = new EntityRegistry();
            return ReadRegistry(probe).Matches(ReadRegistry(probe)) ? ReadRegistry : null;
        }
        catch (Exception error) when (error is MemberAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }
}
