using UnityEngine;

namespace Wildfire.Timberborn.Compatibility;

internal static class WildfireAssetBundles
{
    // Synced Documents can evict a file between the compatibility probe
    // and Unity opening its archive. Read the small Mac bundles completely
    // through managed I/O before handing the archive to Unity.
    internal static AssetBundle Load(string path)
    {
        if (Application.platform != RuntimePlatform.OSXPlayer) return AssetBundle.LoadFromFile(path);
        try
        {
            if (new FileInfo(path).Length <= 1024 * 1024)
                return AssetBundle.LoadFromMemory(File.ReadAllBytes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning($"wildfire_bundle_read_failed bundle={Path.GetFileName(path)} error={error.GetType().Name}");
        }
        return AssetBundle.LoadFromFile(path);
    }
}
