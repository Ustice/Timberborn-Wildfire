using System;
using System.IO;
using UnityEditor;

namespace Wildfire.Playground
{
    public static class FieldBundle
    {
        public static void Build()
        {
            var path = Environment.GetEnvironmentVariable("AIR_OUTPUT");
            Directory.CreateDirectory(path);
            var bundle = new AssetBundleBuild {
                assetBundleName = "field",
                assetNames = new[] { "Assets/Atmosphere.compute", "Assets/Field.shader", "Assets/FieldHistory.compute",
                    "Assets/FieldCards.shader", "Assets/FieldCull.compute",
                    "Assets/Grove.compute", "Assets/GroveDisplay.compute", "Assets/GroveFallout.compute" }
            };
            if (!BuildPipeline.BuildAssetBundles(path, new[] {bundle},
                BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneOSX))
                throw new InvalidOperationException("Field bundle build failed.");
        }
    }
}
