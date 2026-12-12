using System.Security.Cryptography;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAssemblyProfileTests
{
    [Fact]
    public void MissingUnknownAndMixedFilesCannotAdmitAnUnreviewedCapability()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var first = new Library("One", Digest(1), Digest(2));
            var second = new Library("Two", Digest(3), Digest(4));
            NativeBuild Read() => Identify(directory.FullName, first, second);
            void Write(Library lib, byte version) =>
                File.WriteAllBytes(Path.Combine(directory.FullName, $"Timberborn.{lib.Name}.dll"), [version]);
            Assert.Equal(NativeBuild.Unknown, Identify(directory.FullName));
            Write(first, 1);
            Assert.Equal(NativeBuild.Unknown, Read());
            Write(second, 3);
            Assert.Equal(NativeBuild.Legacy, Read());
            Write(first, 2);
            Assert.Equal(NativeBuild.Unknown, Read());
            Write(second, 4);
            Assert.Equal(NativeBuild.Steam1129, Read());
            Write(second, 0);
            Assert.Equal(NativeBuild.Unknown, Read());
        }
        finally { directory.Delete(recursive: true); }
    }

    private static string Digest(byte version) => Convert.ToHexStringLower(SHA256.HashData([version]));
}
