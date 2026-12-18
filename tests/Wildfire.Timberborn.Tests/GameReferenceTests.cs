using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Wildfire.Timberborn.Tests;

public sealed class GameReferenceTests
{
    [Fact]
    public void DirectGameReferencesResolveAgainstInstalledAssemblies()
    {
        using var native = new NativeManagedTestContext();
        var mod = native.LoadMod();
        var module = mod.ManifestModule;
        using var image = new PEReader(File.OpenRead(mod.Location));
        var metadata = image.GetMetadataReader();
        var game = new HashSet<AssemblyReferenceHandle>();
        foreach (var reference in metadata.AssemblyReferences)
        {
            var name = metadata.GetString(metadata.GetAssemblyReference(reference).Name);
            if (!name.StartsWith("Timberborn.", StringComparison.Ordinal) &&
                !name.StartsWith("Bindito.", StringComparison.Ordinal)) continue;
            native.LoadNative(name);
            game.Add(reference);
        }

        var types = new HashSet<EntityHandle>();
        foreach (var reference in metadata.TypeReferences)
        {
            var scope = metadata.GetTypeReference(reference).ResolutionScope;
            while (scope.Kind == HandleKind.TypeReference)
                scope = metadata.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
            if (scope.Kind != HandleKind.AssemblyReference || !game.Contains((AssemblyReferenceHandle)scope)) continue;
            module.ResolveType(MetadataTokens.GetToken(reference));
            types.Add(reference);
        }
        var calls = metadata.MemberReferences.Where(r => types.Contains(DeclaringType(metadata, r))).ToArray();
        Assert.NotEmpty(calls);
        // Member references can retain open parameters from their caller.
        // Give the binder open parameters instead of inventing concrete arguments.
        var context = typeof(ValueTuple<,,,,,,,>).GetGenericArguments();
        foreach (var reference in calls)
            Assert.NotNull(module.ResolveMember(MetadataTokens.GetToken(reference), context, context));
        Console.WriteLine($"assemblies {game.Count} types {types.Count} members {calls.Length}");
    }

    // A method on a constructed generic interface points to a type specification.
    // Classify by the open type, then resolve the original member with its actual arguments.
    private static EntityHandle DeclaringType(MetadataReader metadata, MemberReferenceHandle reference)
    {
        var parent = metadata.GetMemberReference(reference).Parent;
        if (parent.Kind != HandleKind.TypeSpecification) return parent;
        var spec = metadata.GetTypeSpecification((TypeSpecificationHandle)parent);
        var signature = metadata.GetBlobReader(spec.Signature);
        if (signature.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance ||
            signature.ReadSignatureTypeCode() != SignatureTypeCode.TypeHandle) return default;
        return signature.ReadTypeHandle();
    }
}
