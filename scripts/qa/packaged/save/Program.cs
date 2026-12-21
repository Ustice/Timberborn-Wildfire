using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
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
        string? raw = singletons.GetProperty("WildfireRuntime").GetProperty("Snapshot").GetString();
        var saved = TimberbornWildfirePersistenceCodec.Decode(raw);
        var simulation = saved.OwnedMaterial?.CaptureSimulation() ?? throw new InvalidDataException();
        stage = "round-trip snapshot";
        if (TimberbornWildfirePersistenceCodec.Encode(saved) != raw) throw new InvalidDataException();

        // Restore rebuilds transient source flags from transport. Compare the persisted
        // bytes first, then check that a second restore also keeps those flags stable.
        stage = "reconcile ash";
        var ash = Restore(saved, day);
        var resumed = saved with { AshField = ash };
        if (TimberbornWildfirePersistenceCodec.Encode(resumed) != raw ||
            !Restore(resumed, day).Entries.SequenceEqual(ash.Entries)) throw new InvalidDataException();

        stage = "read smoke controls";
        var (mist, fans) = Controls(world.GetProperty("Entities"));
        int burning = simulation.Cells.Count(PackedCell.HasBurningFuel);
        int smoke = simulation.TransportFields.Sum(p => (int)WildfireTransportFieldState.Unpack(p).Smoke);
        int worked = ash.Entries.Count(e => e.SourceKind == TimberbornAshSourceKind.WorkedSoil);
        Console.WriteLine($"Save {i + 1} tick={simulation.Tick} pending={simulation.PendingChanges.Length} " +
            $"burning={burning} smoke={smoke} ash={ash.Entries.Sum(e => e.Strength)} worked={worked} " +
            $"activeMist={mist} fractionalFans={fans}");
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Save {i + 1} failed at {stage} ({error.GetType().Name})");
        failed++;
    }
}
return failed == 0 ? 0 : 1;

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

// These building values live outside the simulator payload. Exercise the same
// packed value constructors as the live components, without creating Unity objects.
static (int Mist, int Fans) Controls(JsonElement entities)
{
    int mist = 0, fans = 0;
    foreach (var entity in entities.EnumerateArray())
    {
        var state = entity.GetProperty("Components");
        if (state.TryGetProperty("Wildfire.MistTower", out var tower) &&
            tower.TryGetProperty("Droplets", out var cloud) && new MistCurtain(cloud.GetInt32()).Active)
            mist++;
        if (state.TryGetProperty("Wildfire.SmokeFan", out var fan) &&
            fan.TryGetProperty("Fraction", out var drive) && new FanDraft(drive.GetInt32()).Remainder != 0)
            fans++;
    }
    return (mist, fans);
}
