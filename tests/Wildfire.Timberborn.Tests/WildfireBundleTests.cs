using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class WildfireBundleTests
{
    [Theory]
    [InlineData("Wildfire 2", "wildfire_compute_mac")]
    [InlineData("12345/version-1.1", "wildfire_visual_mac")]
    [InlineData("Local copy", "wildfire_effects_mac")]
    [InlineData("Another folder", "wildfire_diagnostic_mac")]
    public void EnabledPackageIsAuthoritativeEvenWithMissingFiles(string folder, string bundle)
    {
        string active = Path.Combine(Path.GetTempPath(), folder);
        string expected = Path.Combine(active, "ComputeShaders", bundle);
        Assert.Equal(expected, WildfireBundles.Resolve(active, "", bundle));
        Assert.Equal(expected, WildfireBundles.Resolve(active, "stale/Scripts/Wildfire.Timberborn.dll", bundle));
    }

    [Fact]
    public void IndependentFixtureUsesItsOwnFolderOrReportsNoLocation()
    {
        string root = Path.GetFullPath("fixture");
        Assert.Equal(Path.Combine(root, "ComputeShaders", "bundle"),
            WildfireBundles.Resolve(null, Path.Combine(root, "Scripts", "Wildfire.Timberborn.dll"), "bundle"));
        Assert.Throws<InvalidOperationException>(() => WildfireBundles.Resolve(null, "", "bundle"));
    }
}
