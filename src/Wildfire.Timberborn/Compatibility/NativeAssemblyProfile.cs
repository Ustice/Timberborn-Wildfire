using System.Security.Cryptography;

namespace Wildfire.Timberborn.Compatibility;

internal enum NativeBuild { Unknown, Legacy, Steam1129 }

// Capabilities name the exact subset they depend on. Every file in that
// subset must match a single reviewed release, including shared dependencies.
internal static class NativeAssemblyProfile
{
    internal readonly record struct Library(string Name, string? Legacy, string Steam1129);

    internal static NativeBuild Identify(string directory, params Library[] dependencies)
    {
        if (dependencies.Length == 0) return NativeBuild.Unknown;
        bool legacy = true, steam = true;
        using var sha = SHA256.Create();
        foreach (var dependency in dependencies)
        {
            var file = Path.Combine(directory, "Timberborn." + dependency.Name + ".dll");
            if (!File.Exists(file)) return NativeBuild.Unknown;
            using var stream = File.OpenRead(file);
            string hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            legacy &= hash == dependency.Legacy;
            steam &= hash == dependency.Steam1129;
            if (!legacy && !steam) return NativeBuild.Unknown;
        }
        return steam ? NativeBuild.Steam1129 : NativeBuild.Legacy;
    }

    internal static readonly Library BaseComponentSystem = new("BaseComponentSystem",
        "0d479b9533880e1368b5df144f8d83f30d9c8774cfc8f96f071ac53d5851318d",
        "4c6f486d9df52a62666afe9f57f1db0b19d46148e6fec739de7c310f3445b203");

    internal static readonly Library BeaverBehavior = new("BeaverBehavior",
        "e295fbe6d941c02093df7ebdd0d06503dad452fe9bef5b99252d98643657600e",
        "cf70c98c530ddddd03e78945f1166be4ca7f13c9c8d68169279ee57595e3e54b");

    internal static readonly Library BehaviorSystem = new("BehaviorSystem",
        "d49c74ab361748bb8bd815a2fade378246224565fdbc3ed048e633f4704ba8a8",
        "c3beff896908b5f52421ff060f9b0285239878c5bbb42441268703c47916ae1f");

    internal static readonly Library BlockSystem = new("BlockSystem",
        "49aef9433b68891abbeb9fc12c91f5932220b501d19b63b4e059110abd2baec1",
        "f4a7de1316bb996d84885d76ee8c6a830497b521696f8680ff12796bb4828f58");

    internal static readonly Library Buildings = new("Buildings", null,
        "e7126443aa6f20a846dbc9059420add0976c389ec0146b64330048bb1b26b866");

    internal static readonly Library ConstructionSites = new("ConstructionSites", null,
        "c179fc4797fdb1002cbb896089865c62d516b2179685e96a0080c36dd5576749");

    internal static readonly Library Carrying = new("Carrying",
        "0c1c05da9f2b0701c6ec8bedaeb8b9b631ca7e6fc0f44164f1dd708a7ffbe08c",
        "738e95c9f48abfd580eb0d779fc881ffa8d6b61e98438eaab6766e797adaa3ee");

    internal static readonly Library CharacterMovementSystem = new("CharacterMovementSystem",
        "e39989352ceaaa6571ae403d06d5ab73ca60d627ffd35ae015b3c83e747a5aa4",
        "7779309a073f26c6b4f7197c34c23ba3f27c6d72dc126d868451808b1238a5a3");

    internal static readonly Library Common = new("Common", null,
        "f12db0ee8cb728d09c76d0df7c96175a76b9ef6468ef59e5206085ae37687caf");

    internal static readonly Library PlacementValues = new("Coordinates", null,
        "1b628c4745604a073f94cf2ef8b3dbf80601964f99c2fcc43626371c8015ca65");

    internal static readonly Library Cutting = new("Cutting",
        "cd57d0a80d5964130228ad5df79bab15aeb94c527a9cef26ae893b85083fdbcd",
        "306ca956a05c981a866821f9683c672658798e3ed95afc8537bb991f9439b780");

    internal static readonly Library EnterableSystem = new("EnterableSystem",
        "3a25b059edaebac237b089724233527d3c33ff29ccedbccee3cbc01f860c1a6a",
        "a9dfd8627526cab1ab03b0280e7113c07f89f082e41d1cb867492fd82a6f63cb");

    internal static readonly Library EntitySystem = new("EntitySystem",
        "c198cf97f6c57a50117c2593a686aa7874cd8eeb567fd25f3409e18d29a0635e",
        "50e4ffac521c2c0ca70b6046ef38b5e84a900a759e45cb0879749505d40b187b");

    internal static readonly Library Fields = new("Fields", null,
        "3fd07a24604911cd71e9d1ff77e1f7f0b0f6f7d6d2e7203732b9d7aef4224dcb");

    internal static readonly Library Gathering = new("Gathering",
        "fa592667f30dd8e206030d954cdf2f68e73bce1ed20bbf995fd5b04971aeadfa",
        "199e594ed1ef27d928f746f3f61bafb2efbfbea59d873d09fbdcb6932f5b8b42");

    internal static readonly Library Goods = new("Goods",
        "18a2514e0984bfb4105e2deb918b149b6cacf20b379caef0366df22587e8da7b",
        "5594543a706a6bf4c760344cec1a557bac687c3b08f22320b2992e644bf4dda1");

    internal static readonly Library GoodStackSystem = new("GoodStackSystem", null,
        "c766d10fc8f6f3cfef6906781ef3a9214fb3f0b4a47cfea8ef0eb358eb4b1d28");

    internal static readonly Library InventorySystem = new("InventorySystem",
        "ba109660d20d82d88c8348965957a4c2fdb3d172a8e60033a2afd794b9d12f8f",
        "f1ad8303b75f9da7506f984b8d9caa1af58da1389fb2277e6e2819568d87d4e3");

    internal static readonly Library MapIndexSystem = new("MapIndexSystem",
        "98835422a1ece2779495dfd3751ec5346734bdf279393f63da4f76828483220e",
        "fafc4f93d6bcd4ce85c4f63121247c309efbef85e4536eaeeb486575666819e7");

    internal static readonly Library Multithreading = new("Multithreading",
        "b6d19044c571b88139db1a2cba3acc7c4e0b3073b4c062de6fd3768e62a6f2c1",
        "c4a8aa6dd096adea04e0d40df0fdb793de64bfd674e55cfbdb2a16d3d704b1f6");

    internal static readonly Library NaturalResourcesModelSystem = new("NaturalResourcesModelSystem",
        "de06f91172601e1e6930c75d026a75bb0aa324639c33d64085bffab25abe539a",
        "3f2edc91938b193f91f5e88aa8ae730007ae0cc39793a90dda0911f2ef1550b3");

    internal static readonly Library Persistence = new("Persistence",
        "d62b8712b75211682eb0cad07af993cd3b0ff6cbc7d8e080288b6d2cbdd26c5e",
        "fcb93617c5f57f98b9a3b3e0eb94c3662bf06f10ad1ca7cf055f8d4a92be0508");

    internal static readonly Library ReservableSystem = new("ReservableSystem",
        "49d6a259ba27c0c3008d783f5b608b13082a0e1cf61b495c11a7534ab7ee9a8c",
        "6357c8f940bcc593bf2b03a20a3255d4a640687c826ec4cbc7059a3288a5aeab");

    internal static readonly Library SimpleOutputBuildings = new("SimpleOutputBuildings", null,
        "05970578434eecd4237c87ab1df203901339686750057cce25034d01e9338c12");

    internal static readonly Library SingletonSystem = new("SingletonSystem",
        "231e0464941fc95f44809302c4f4b2e87b61904e1bb16ff937684011582b8aab",
        "a6512988d0fde4041ec8499876b7c8713d2442fc643cd6e9ab7e3950d48e8c7e");

    internal static readonly Library SoilContaminationSystem = new("SoilContaminationSystem",
        "dca062222ef4b6334faddd79aa5cc94528e98cf9df1ed86c5781f08837bda97c",
        "d2f435245791e529b127ad3be122edc0929874b93856828234d39758c2f1aa65");

    // Only the Steam 1.1.2.9 indexed moisture getter has been reviewed.
    internal static readonly Library SoilMoistureSystem = new("SoilMoistureSystem", string.Empty,
        "91bf035450b70c4a6ce76739018ef759832dc683e77a73d2c0af95eafd6036a3");

    internal static readonly Library Stockpiles = new("Stockpiles", null,
        "6cdb6aae637431745d2e2c5f1beec2dca265904e9d7486fb0b07daddaf09ebb3");

    internal static readonly Library TemplateInstantiation = new("TemplateInstantiation",
        "259c6e6e6337675c45e480e33eaf8f08e687c70f2d43d0d3af68ee43dfaf4336",
        "3ada735898ae056e93658cfbd994073a113a9f31b4225d62441901a378d04aab");

    internal static readonly Library TerrainSystem = new("TerrainSystem",
        "227f8f121a8032df3f05f38351a7f25a4cd359d87b0814bbf747c357e07b1b1e",
        "db8976c744023ba623f0dcabfbffda68c03e785079722a41549c6453884d2866");

    internal static readonly Library TickSystem = new("TickSystem",
        "5df66413408a54fc616343668600f114fd33056fafe0bf4b2465be084c55cb9d",
        "7015b61d6d3c1dc2a522280213c0ffa1376765d3431991613649188f06da6127");

    internal static readonly Library TimeSystem = new("TimeSystem",
        "e4d1f60b5a4bca37927659b28412f6fcd9b1ef02f85a6329c2a84bd8d2a4d20e",
        "9402c83d774a2e51aea6e71a6952805e64142ae26c093529373c6a4929ec1b53");

    internal static readonly Library WalkingSystem = new("WalkingSystem",
        "458ef206ef59c4af6cff0a11c050abc188376e412ca170da2762cd8f91672061",
        "10b921d7d77b580eca43eef13c05d90bf29e41a7ef4c46e3d743f26a7c307dad");

    internal static readonly Library WaterBuildings = new("WaterBuildings",
        "f006ae2661e3c3682cb55cba4ee75c58f1ebff7c9028edc775c823490c9106f3",
        "3f36081b6307aa87b19659018d4d4d02d1fcb9768589866d605204882d9d9ea9");

    internal static readonly Library WaterSystem = new("WaterSystem",
        "0680fd336e1d33ac7107b8a4f7d5e47f0535cd0d998c6654086ade44d8bebe20",
        "f899f5a9e87699bc1902e3f11464c5f38eb8ebc3b7630c24a2f38ef46c36c016");

    internal static readonly Library WaterWorkshops = new("WaterWorkshops",
        "322f0974802d582bf2fcc27ed03ad00a6c6445fdf464e9f5a4a5015688e7ac3a",
        "dd6e3f96d2774b25e6891773971d3bf6aca407750573b365762ffee76e8705d3");

    internal static readonly Library WorkSystem = new("WorkSystem",
        "e1b32c9b6c2c97223c9e3ca1d95c60e72f2afe7aa276175f5819b810fc69ca7e",
        "c7c33deac1992d52b63caca3ae957ef35c9ad3029046bbef3f26cf1691c2fd02");

    internal static readonly Library Workshops = new("Workshops", null,
        "603fbc75f597283b5a2a0d31ce663f5a1ddf6bebbf300c5ead85fd91dd3a8f51");

    internal static readonly Library WorldPersistence = new("WorldPersistence",
        "831546b1f90af169d6d85076ca26bd885574daf56e0ad27f3b90bc5b1fdb8bb0",
        "44af6f9f7c8314d3bb5fba8ba087a56ad542e411225fd37add6ad8cd64bc8411");

    internal static readonly Library WorldSerialization = new("WorldSerialization",
        "706966f455bfee0fa75ad6d9d7e007e0e46d89c1193ac5e7fccd219f7f5952dd",
        "689c7d0449259ff4568e0da52f3cc6675b942fca8c116ce44a8a2626faca926b");

    internal static readonly Library Yielding = new("Yielding",
        "de35358244b4b6c3ee880596ee1fc09b0d7a5928c5f481a360e2a3b6db3916d5",
        "e0cb401f559a50ee87b9c279e18593b43c004cd7c1bca99322e110b94d2e9872");
}
