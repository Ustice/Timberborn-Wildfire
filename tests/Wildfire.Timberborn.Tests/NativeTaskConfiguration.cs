using System.IO.Compression;
using System.Text.Json;

namespace Wildfire.Timberborn.Tests;

internal static class NativeTaskConfiguration
{
    internal static object ReadSpec(ZipArchive zip, string name, string type)
    {
        using var json = JsonDocument.Parse(zip.GetEntry($"Configurations/{name}.blueprint.json")!.Open());
        object New(string name, params object[] args) => Activator.CreateInstance(
            NativeManagedTestContext.ProxyContracts.LoadNative(name.StartsWith("UnityEngine.", StringComparison.Ordinal)
                ? "UnityEngine.CoreModule" : name[..name.LastIndexOf('.')]).GetType(name, true)!, args)!;
        var spec = New(type);
        foreach (var member in json.RootElement.GetProperty(name + "Spec").EnumerateObject())
        {
            var property = spec.GetType().GetProperty(member.Name)!;
            object value = property.PropertyType == typeof(int) ? (object)member.Value.GetInt32()
                : property.PropertyType == typeof(float) ? member.Value.GetSingle()
                : New("UnityEngine.Vector2Int", member.Value.GetProperty("X").GetInt32(), member.Value.GetProperty("Y").GetInt32());
            property.SetValue(spec, value);
        }
        return spec;
    }
}
