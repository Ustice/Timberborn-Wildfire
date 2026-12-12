#nullable enable
using System.Reflection;
using System.Security.Cryptography;
using Timberborn.Goods;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Compatibility;

// The native serialization policy and the private field contract must match one
// complete reviewed build. Selecting per-assembly hashes would admit mixed builds.
internal sealed class TimberbornYieldContract
{
    private static readonly Lazy<TimberbornYieldContract> Reviewed = new(() => new());
    internal static TimberbornYieldContract Instance => Reviewed.Value;
    internal readonly FieldInfo Quantity;
    private readonly FieldInfo _initial;
    private readonly FieldInfo? _persist;

    private TimberbornYieldContract()
    {
        string directory = Path.GetDirectoryName(typeof(Yielder).Assembly.Location)!;
        const string yielding = "Timberborn.Yielding.dll";
        string version = Fingerprint(directory, yielding);
        var profile = version == Legacy[yielding] ? Legacy : PlantOptOut;
        foreach (var pair in profile)
            TimberbornPartialYieldLoss.RequireFingerprint(pair.Key, pair.Value,
                pair.Key == yielding ? version : Fingerprint(directory, pair.Key));

        Quantity = RequireField<GoodAmount>("_yield");
        _initial = RequireField<GoodAmount>("_initialYield");
        if (profile == PlantOptOut) _persist = RequireField<bool>("_persistYield");
    }

    internal bool UsesNativePersistence(Yielder yielder) => _persist == null || (bool)_persist.GetValue(yielder)!;
    internal GoodAmount Current(Yielder yielder) => (GoodAmount)Quantity.GetValue(yielder)!;
    internal GoodAmount Initial(Yielder yielder) => (GoodAmount)_initial.GetValue(yielder)!;

    private static FieldInfo RequireField<T>(string name)
    {
        var field = typeof(Yielder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
        if (field is null || field.FieldType != typeof(T) || field.IsStatic || field.IsInitOnly)
            throw new InvalidOperationException($"Native yield field {name} changed.");
        return field;
    }

    private static string Fingerprint(string directory, string name)
    {
        using var stream = File.OpenRead(Path.Combine(directory, name));
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    private static readonly Dictionary<string, string> Legacy = new()
    {
        ["Timberborn.Yielding.dll"] = "de35358244b4b6c3ee880596ee1fc09b0d7a5928c5f481a360e2a3b6db3916d5",
        ["Timberborn.Gathering.dll"] = "fa592667f30dd8e206030d954cdf2f68e73bce1ed20bbf995fd5b04971aeadfa",
        ["Timberborn.Cutting.dll"] = "cd57d0a80d5964130228ad5df79bab15aeb94c527a9cef26ae893b85083fdbcd",
        ["Timberborn.Goods.dll"] = "18a2514e0984bfb4105e2deb918b149b6cacf20b379caef0366df22587e8da7b",
        ["Timberborn.ReservableSystem.dll"] = "49d6a259ba27c0c3008d783f5b608b13082a0e1cf61b495c11a7534ab7ee9a8c",
        ["Timberborn.BaseComponentSystem.dll"] = "0d479b9533880e1368b5df144f8d83f30d9c8774cfc8f96f071ac53d5851318d",
        ["Timberborn.WorldPersistence.dll"] = "831546b1f90af169d6d85076ca26bd885574daf56e0ad27f3b90bc5b1fdb8bb0",
        ["Timberborn.NaturalResourcesModelSystem.dll"] = "de06f91172601e1e6930c75d026a75bb0aa324639c33d64085bffab25abe539a",
        ["Timberborn.TimeSystem.dll"] = "e4d1f60b5a4bca37927659b28412f6fcd9b1ef02f85a6329c2a84bd8d2a4d20e",
        ["Timberborn.TemplateInstantiation.dll"] = "259c6e6e6337675c45e480e33eaf8f08e687c70f2d43d0d3af68ee43dfaf4336",
        ["Timberborn.EntitySystem.dll"] = "c198cf97f6c57a50117c2593a686aa7874cd8eeb567fd25f3409e18d29a0635e",
    };

    // Timberborn 1.1.2.9
    private static readonly Dictionary<string, string> PlantOptOut = new()
    {
        ["Timberborn.Yielding.dll"] = "e0cb401f559a50ee87b9c279e18593b43c004cd7c1bca99322e110b94d2e9872",
        ["Timberborn.Gathering.dll"] = "199e594ed1ef27d928f746f3f61bafb2efbfbea59d873d09fbdcb6932f5b8b42",
        ["Timberborn.Cutting.dll"] = "306ca956a05c981a866821f9683c672658798e3ed95afc8537bb991f9439b780",
        ["Timberborn.Goods.dll"] = "5594543a706a6bf4c760344cec1a557bac687c3b08f22320b2992e644bf4dda1",
        ["Timberborn.ReservableSystem.dll"] = "6357c8f940bcc593bf2b03a20a3255d4a640687c826ec4cbc7059a3288a5aeab",
        ["Timberborn.BaseComponentSystem.dll"] = "4c6f486d9df52a62666afe9f57f1db0b19d46148e6fec739de7c310f3445b203",
        ["Timberborn.WorldPersistence.dll"] = "44af6f9f7c8314d3bb5fba8ba087a56ad542e411225fd37add6ad8cd64bc8411",
        ["Timberborn.NaturalResourcesModelSystem.dll"] = "3f2edc91938b193f91f5e88aa8ae730007ae0cc39793a90dda0911f2ef1550b3",
        ["Timberborn.TimeSystem.dll"] = "9402c83d774a2e51aea6e71a6952805e64142ae26c093529373c6a4929ec1b53",
        ["Timberborn.TemplateInstantiation.dll"] = "3ada735898ae056e93658cfbd994073a113a9f31b4225d62441901a378d04aab",
        ["Timberborn.EntitySystem.dll"] = "50e4ffac521c2c0ca70b6046ef38b5e84a900a759e45cb0879749505d40b187b",
    };
}
