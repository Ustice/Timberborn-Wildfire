using System.Linq.Expressions;
using System.Reflection;
using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.Runtime;

// Within a single plant reading, components attached to the exact same native
// cache resolve the same EntityComponent. Never retain this proof between reads.
internal readonly struct NativeComponentOwner
{
    private static readonly Func<BaseComponent, object>? Cache = CreateReader();
    private readonly EntityComponent? _entity;
    private readonly object? _cache;

    internal NativeComponentOwner(EntityComponent entity) => (_entity, _cache) = (entity, null);

    private NativeComponentOwner(EntityComponent entity, object cache) => (_entity, _cache) = (entity, cache);

    // A worker can compare the current cache references, never resolve a
    // component. The game thread must independently confirm the live owner.
    private NativeComponentOwner(object? cache) => (_entity, _cache) = (null, cache);

    internal static NativeComponentOwner SharedCacheOnly(EntityComponent entity) =>
        new(Cache?.Invoke(entity));

    internal static NativeComponentOwner Group(EntityComponent entity) =>
        Cache?.Invoke(entity) is { } cache && ReferenceEquals(entity.GetComponent<EntityComponent>(), entity)
            ? new(entity, cache) : new(entity);

    internal bool Owns(BaseComponent component)
    {
        bool shared = _cache is not null && ReferenceEquals(Cache!(component), _cache);
        if (_entity is null) return shared;
        if (!shared)
            return ReferenceEquals(component.GetComponent<EntityComponent>(), _entity);
#if WILDFIRE_VERIFY_PROJECTION
        if (!ReferenceEquals(component.GetComponent<EntityComponent>(), _entity))
            throw new InvalidOperationException("Component cache differs from the live native owner.");
#endif
        return true;
    }

    private static Func<BaseComponent, object>? CreateReader()
    {
        try
        {
            var type = typeof(BaseComponent);
            var directory = Path.GetDirectoryName(type.Assembly.Location);
            if (string.IsNullOrEmpty(directory) ||
                NativeAssemblyProfile.Identify(directory!, NativeAssemblyProfile.BaseComponentSystem) != NativeBuild.Steam1129)
                return null;
            var field = type.GetField("_componentCache", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field?.FieldType.FullName != "Timberborn.BaseComponentSystem.ComponentCache") return null;
            var source = Expression.Parameter(type);
            return Expression.Lambda<Func<BaseComponent, object>>(Expression.Field(source, field), source).Compile();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or
            System.Security.Cryptography.CryptographicException or MemberAccessException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
