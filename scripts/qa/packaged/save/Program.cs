using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

// Run against an extracted player package. No game process, game assemblies or save writes.
if (args.Length == 0)
{
    Console.Error.WriteLine("Pass one or more private .timber files.");
    return 2;
}

var package = Environment.GetEnvironmentVariable("WILDFIRE_QA_PACKAGE");
if (package is null || !Path.IsPathFullyQualified(package) ||
    !Matches(package, typeof(FireSimSnapshot)) || !Matches(package, typeof(TimberbornWildfirePersistenceCodec)))
{
    Console.Error.WriteLine("Assembly mismatch. Use an absolute WILDFIRE_QA_PACKAGE and rebuild the check.");
    return 2;
}

TimberbornBurnableCatalog catalog;
try
{
    catalog = PackageCatalog();
}
catch (Exception error)
{
    Console.Error.WriteLine($"Cannot read packaged fuel profiles ({error.GetType().Name})");
    return 2;
}

int failed = 0;
for (int i = 0; i < args.Length; i++)
{
    // Report by position. Neither a file name nor an exception message is safe to share.
    string stage = "open world";
    try
    {
        using var archive = ZipFile.OpenRead(args[i]);
        using var stream = archive.GetEntry("world.json")?.Open() ?? throw new InvalidDataException();
        using var document = JsonDocument.Parse(stream);
        var world = document.RootElement;
        var singletons = world.GetProperty("Singletons");
        int day = singletons.GetProperty("DayNightCycle").GetProperty("DayNumber").GetInt32();

        stage = "decode owned material";
        var runtime = singletons.GetProperty("WildfireRuntime");
        string? raw = runtime.GetProperty("Snapshot").GetString();
        var saved = TimberbornWildfirePersistenceCodec.Decode(raw);
        var simulation = saved.OwnedMaterial?.CaptureSimulation() ?? throw new InvalidDataException();
        stage = "round-trip snapshot";
        if (TimberbornWildfirePersistenceCodec.Encode(saved) != raw) throw new InvalidDataException();

        stage = "round-trip flame contacts";
        if (runtime.TryGetProperty("FlameContacts", out var contacts))
        {
            string encoded = contacts.GetString() ?? throw new InvalidDataException();
            var exposure = new FlameExposure();
            exposure.Restore(encoded);
            if (exposure.Encode() != encoded) throw new InvalidDataException();
        }

        stage = "compare retained fuel profiles";
        int checkedBodies = CheckProfiles(saved.OwnedMaterial.History, catalog);

        // Restore rebuilds transient source flags from transport. Compare the persisted
        // bytes first, then check that a second restore also keeps those flags stable.
        stage = "reconcile ash";
        var ash = Restore(saved, day);
        var resumed = saved with { AshField = ash };
        if (TimberbornWildfirePersistenceCodec.Encode(resumed) != raw ||
            !Restore(resumed, day).Entries.SequenceEqual(ash.Entries)) throw new InvalidDataException();

        stage = "read entity components";
        var components = new SavedComponents();
        foreach (var entity in world.GetProperty("Entities").EnumerateArray())
        {
            var state = entity.GetProperty("Components");
            stage = "read smoke controls";
            components.ReadControls(state);
            stage = "check supply limits";
            int bucket = components.ReadStock(state);
            stage = "check ash cargo";
            components.ReadHarvest(state);
            stage = "restore Warden progress";
            components.ReadWarden(state);
            stage = "check borrowed duty and returns";
            components.ReadDuty(state, bucket);
        }
        int burning = simulation.Cells.Count(PackedCell.HasBurningFuel);
        int smoke = simulation.TransportFields.Sum(p => (int)WildfireTransportFieldState.Unpack(p).Smoke);
        int worked = ash.Entries.Count(e => e.SourceKind == TimberbornAshSourceKind.WorkedSoil);
        Console.WriteLine($"Save {i + 1} tick={simulation.Tick} pending={simulation.PendingChanges.Length} " +
            $"burning={burning} smoke={smoke} ash={ash.Entries.Sum(e => e.Strength)} worked={worked} " +
            $"activeMist={components.Mist} fractionalFans={components.Fans} checkedBodies={checkedBodies}");
        Console.WriteLine($"Supplies {i + 1} gatherers={components.Gatherers} carriedAsh={components.CarriedAsh} " +
            $"storedAsh={components.StoredAsh} wardens={components.Wardens} " +
            $"borrowedJobs={components.BorrowedJobs} recoveries={components.Recoveries}");
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Save {i + 1} failed at {stage} ({error.GetType().Name})");
        failed++;
    }
}
return failed == 0 ? 0 : 1;

// The default resolver can find the checkout's blueprints even when we loaded
// a different release. Give the package parser only its own embedded files.
static TimberbornBurnableCatalog PackageCatalog()
{
    var assembly = typeof(TimberbornBurnableCatalog).Assembly;
    var root = Directory.CreateTempSubdirectory("wildfire-fuel-");
    try
    {
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.Contains(".Blueprints.", StringComparison.Ordinal) ||
                name.Contains(".Goods.", StringComparison.Ordinal) ||
                !name.EndsWith(".blueprint.json", StringComparison.Ordinal)) continue;
            if (Path.GetFileName(name) != name) throw new InvalidDataException();
            using var input = assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException();
            using var output = File.Open(Path.Combine(root.FullName, name), FileMode.CreateNew);
            input.CopyTo(output);
        }
        if (!root.EnumerateFiles().Any()) throw new InvalidDataException();
        return TimberbornBurnableCatalog.FromBlueprintRoot(root.FullName);
    }
    finally { root.Delete(recursive: true); }
}

static int CheckProfiles(TimberbornOwnedConsequenceSnapshot? history, TimberbornBurnableCatalog catalog)
{
    if (history?.NativeDefinitions is not { } definitions) throw new InvalidDataException();
    int checkedBodies = 0;
    for (int i = 0; i < history.Owners.Count; i++)
    {
        if (history.Owners[i].Retention != OwnedBodyRetention.RetainedBody) continue;
        // Legacy definitions omit retired owners, just as in native restore.
        var body = definitions.Definitions[definitions.HasInventoryDeclarations ? i : checkedBodies];
        if (catalog.Lookup(body.SpecId) != body.BodyProfile) throw new InvalidDataException();
        checkedBodies++;
    }
    return checkedBodies;
}

static bool Matches(string package, Type type)
{
    var loaded = type.Assembly.Location;
    var name = Path.GetFileName(loaded);
    var path = Path.Combine(package, "Scripts", name);
    if (!File.Exists(path)) return false;
    using var expected = File.OpenRead(path);
    using var actual = File.OpenRead(loaded);
    var digest = SHA256.HashData(actual);
    Console.WriteLine($"{name} {Convert.ToHexStringLower(digest)}");
    return SHA256.HashData(expected).SequenceEqual(digest);
}

static TimberbornAshFieldSnapshot Restore(TimberbornWildfirePersistenceSnapshot snapshot, int day)
{
    var field = new TimberbornAshFieldService();
    TimberbornWildfirePersistenceCodec.RestoreAshState(field, snapshot, day);
    return field.SaveSnapshot();
}
