using System.Globalization;
using System.Text;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

public sealed record TimberbornFireSimPersistenceSnapshot(
    int Width,
    int Height,
    int Depth,
    uint Tick,
    IReadOnlyList<ushort> Cells,
    IReadOnlyList<uint> TransportFields)
{
    public IReadOnlyList<uint> AtmosphericFields => TransportFields;
}

public sealed record TimberbornConsequencePersistenceSnapshot(
    IReadOnlyList<TimberbornBurnDamagePersistenceEntry> BurnDamageStates);

public sealed record TimberbornBurnDamagePersistenceEntry(
    string TargetKey,
    int DamageTaken,
    uint LastDamagedTick);

public readonly record struct TimberbornConsequenceRestoreSummary(
    int MatchedTargets, int UnmatchedTargets, int LegacyUnmatchedDamagedTargets);

public sealed record TimberbornWildfirePersistenceSnapshot(
    int PersistenceVersion,
    TimberbornFireSimPersistenceSnapshot? FireSim,
    TimberbornAshFieldSnapshot AshField,
    TimberbornBeaverFieldBehaviorSnapshot BeaverBehavior,
    TimberbornConsequencePersistenceSnapshot Consequences,
    TimberbornOwnedMaterialSnapshot? OwnedMaterial = null)
{
    public const int CurrentPersistenceVersion = 1;
    public const int OwnedMaterialPersistenceVersion = 2;

    public static readonly TimberbornWildfirePersistenceSnapshot Empty = new(
        CurrentPersistenceVersion,
        FireSim: null,
        new TimberbornAshFieldSnapshot(
            TimberbornAshFieldEntry.CurrentPersistenceVersion,
            Array.Empty<TimberbornAshFieldEntry>()),
        TimberbornBeaverFieldBehaviorSnapshot.Empty,
        new TimberbornConsequencePersistenceSnapshot(Array.Empty<TimberbornBurnDamagePersistenceEntry>()));
}

public interface ITimberbornFireSimPersistenceState
{
    TimberbornFireSimPersistenceSnapshot CaptureFireSimState();

    void RestoreFireSimState(TimberbornFireSimPersistenceSnapshot snapshot);
}

public static class TimberbornWildfirePersistenceCodec
{
    private const char Separator = '\t';
    private const string HeaderRecord = "WF";
    private const string OwnedPrefix = "OWNED\t";
    private const string FireSimRecord = "FIRE";
    private const string AshRecord = "ASH";
    private const string BeaverBehaviorRecord = "BEAVER";
    private const string BurnDamageRecord = "BURN";

    public static string Encode(TimberbornWildfirePersistenceSnapshot snapshot)
    {
        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        ValidateFirePayload(snapshot);
        List<string> fragments = new()
        {
            string.Join(Separator, HeaderRecord, snapshot.PersistenceVersion.ToString(CultureInfo.InvariantCulture)),
        };

        // Keep the large Base64 payload separate until the final string is allocated.
        if (snapshot.OwnedMaterial is { } owned)
        {
            fragments.Add("\n" + OwnedPrefix);
            fragments.Add(owned.Encode());
        }

        void AddRecord(string record)
        {
            fragments.Add("\n");
            fragments.Add(record);
        }

        if (snapshot.FireSim is { } fireSim)
        {
            AddRecord(string.Join(
                Separator,
                FireSimRecord,
                fireSim.Width.ToString(CultureInfo.InvariantCulture),
                fireSim.Height.ToString(CultureInfo.InvariantCulture),
                fireSim.Depth.ToString(CultureInfo.InvariantCulture),
                fireSim.Tick.ToString(CultureInfo.InvariantCulture),
                EncodeUInt16Array(fireSim.Cells),
                EncodeUInt32Array(fireSim.TransportFields)));
        }

        foreach (var entry in snapshot.AshField.Entries.OrderBy(static entry => entry.CellIndex))
        {
            AddRecord(string.Join(
                Separator,
                AshRecord,
                entry.CellIndex.ToString(CultureInfo.InvariantCulture),
                ((int)entry.Quality).ToString(CultureInfo.InvariantCulture),
                entry.Strength.ToString(CultureInfo.InvariantCulture),
                ((int)entry.SourceKind).ToString(CultureInfo.InvariantCulture),
                entry.CreatedTick.ToString(CultureInfo.InvariantCulture),
                entry.UpdatedTick.ToString(CultureInfo.InvariantCulture),
                entry.PersistenceVersion.ToString(CultureInfo.InvariantCulture),
                entry.CreatedDayNumber.ToString(CultureInfo.InvariantCulture),
                entry.UpdatedDayNumber.ToString(CultureInfo.InvariantCulture)));
        }

        foreach (var entry in snapshot.BeaverBehavior.Entries.OrderBy(static entry => entry.BeaverId, StringComparer.Ordinal))
        {
            AddRecord(string.Join(
                Separator,
                BeaverBehaviorRecord,
                EncodeString(entry.BeaverId),
                ((int)entry.LastVariant).ToString(CultureInfo.InvariantCulture),
                ((int)entry.LastAction).ToString(CultureInfo.InvariantCulture),
                entry.LastDecisionTick.ToString(CultureInfo.InvariantCulture),
                entry.ConsecutiveExposedSamples.ToString(CultureInfo.InvariantCulture),
                entry.IsExposed ? "1" : "0",
                entry.ConsecutiveFireHeatExposedSamples.ToString(CultureInfo.InvariantCulture),
                entry.PersistenceVersion.ToString(CultureInfo.InvariantCulture)));
        }

        foreach (var entry in snapshot.Consequences.BurnDamageStates.OrderBy(static entry => entry.TargetKey, StringComparer.Ordinal))
        {
            AddRecord(string.Join(
                Separator,
                BurnDamageRecord,
                EncodeString(entry.TargetKey),
                entry.DamageTaken.ToString(CultureInfo.InvariantCulture),
                entry.LastDamagedTick.ToString(CultureInfo.InvariantCulture)));
        }

        return string.Concat(fragments.ToArray());
    }

    public static TimberbornWildfirePersistenceSnapshot Decode(string? encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded))
        {
            throw new FormatException("Wildfire persistence payload is empty.");
        }

        var remaining = encoded.AsSpan().TrimStart('\n');
        int version = DecodeHeader(TakeLine(ref remaining));
        TimberbornOwnedMaterialSnapshot? owned = null;
        TimberbornFireSimPersistenceSnapshot? fireSim = null;
        List<TimberbornAshFieldEntry> ashEntries = new();
        List<TimberbornBeaverFieldBehaviorStateEntry> beaverBehaviorEntries = new();
        List<TimberbornBurnDamagePersistenceEntry> burnDamageEntries = new();

        while (!remaining.IsEmpty)
        {
            var line = TakeLine(ref remaining);
            if (line.StartsWith(OwnedPrefix.AsSpan(), StringComparison.Ordinal))
            {
                var payload = line[OwnedPrefix.Length..];
                if (version != TimberbornWildfirePersistenceSnapshot.OwnedMaterialPersistenceVersion ||
                    owned is not null || payload.IndexOf(Separator) >= 0)
                    throw new FormatException("Wildfire persistence record 'OWNED' is unsupported or malformed.");
                owned = TimberbornOwnedMaterialCodec.Decode(payload);
                continue;
            }

            var parts = line.ToString().Split(Separator);
            switch (parts[0])
            {
                case FireSimRecord when version == TimberbornWildfirePersistenceSnapshot.CurrentPersistenceVersion && parts.Length == 7 && fireSim is null:
                    fireSim = DecodeFireSim(parts);
                    break;
                case AshRecord when parts.Length is 8 or 10:
                    ashEntries.Add(DecodeAshEntry(parts));
                    break;
                case BeaverBehaviorRecord when parts.Length is 7 or 8 or 9:
                    beaverBehaviorEntries.Add(DecodeBeaverBehaviorEntry(parts));
                    break;
                case BurnDamageRecord when parts.Length == 4:
                    burnDamageEntries.Add(new TimberbornBurnDamagePersistenceEntry(
                        DecodeString(parts[1]),
                        ParseInt(parts[2]),
                        ParseUInt(parts[3])));
                    break;
                default:
                    throw new FormatException($"Wildfire persistence record '{parts[0]}' is unsupported or malformed.");
            }
        }

        var snapshot = new TimberbornWildfirePersistenceSnapshot(
            version,
            fireSim,
            new TimberbornAshFieldSnapshot(
                TimberbornAshFieldEntry.CurrentPersistenceVersion,
                ashEntries),
            new TimberbornBeaverFieldBehaviorSnapshot(
                TimberbornBeaverFieldBehaviorSnapshot.CurrentPersistenceVersion,
                beaverBehaviorEntries),
            new TimberbornConsequencePersistenceSnapshot(burnDamageEntries), owned);
        try { ValidateFirePayload(snapshot); }
        catch (ArgumentException exception) { throw new FormatException("Inconsistent complete owned-world association.", exception); }
        return snapshot;
    }

    // The OWNED line can contain tens of millions of characters. Slice it in place.
    private static ReadOnlySpan<char> TakeLine(ref ReadOnlySpan<char> remaining)
    {
        int end = remaining.IndexOf('\n');
        if (end < 0) end = remaining.Length;
        var line = remaining[..end].TrimEnd('\r');
        remaining = remaining[end..].TrimStart('\n');
        return line;
    }

    private static int DecodeHeader(ReadOnlySpan<char> line)
    {
        var header = line.ToString().Split(Separator);
        if (header.Length != 2 || header[0] != HeaderRecord)
            throw new FormatException("Wildfire persistence header or version is unsupported.");

        int version = ParseInt(header[1]);
        if (version is not (TimberbornWildfirePersistenceSnapshot.CurrentPersistenceVersion or
            TimberbornWildfirePersistenceSnapshot.OwnedMaterialPersistenceVersion))
            throw new FormatException("Wildfire persistence header or version is unsupported.");
        return version;
    }

    private static void ValidateFirePayload(TimberbornWildfirePersistenceSnapshot snapshot)
    {
        bool legacy = snapshot.PersistenceVersion == TimberbornWildfirePersistenceSnapshot.CurrentPersistenceVersion && snapshot.OwnedMaterial is null;
        bool owned = snapshot.PersistenceVersion == TimberbornWildfirePersistenceSnapshot.OwnedMaterialPersistenceVersion &&
            snapshot.OwnedMaterial is not null && snapshot.FireSim is null;
        snapshot.OwnedMaterial?.ValidateConsequences(snapshot.Consequences);
        if (!legacy && !owned) throw new FormatException("WF1 requires legacy fire state; WF2 requires one paired owned-material payload and forbids FIRE.");
    }

    public static TimberbornConsequencePersistenceSnapshot CaptureConsequences(
        TimberbornBurnDamageService? burnDamageService)
    {
        // Encoding owns canonical ordinal ordering; per-step captures need only the values.
        return new TimberbornConsequencePersistenceSnapshot(
            burnDamageService is null
                ? Array.Empty<TimberbornBurnDamagePersistenceEntry>()
                : burnDamageService.States.Values
                    .Select(static state => new TimberbornBurnDamagePersistenceEntry(
                        state.TargetKey.StableId,
                        state.DamageTaken,
                        state.LastDamagedTick))
                    .ToArray());
    }

    public static void RestoreAshState(
        TimberbornAshFieldService ash, TimberbornWildfirePersistenceSnapshot snapshot, int dayNumber)
    {
        // Saved entries retain decay history; transport alone owns current material.
        if (snapshot.OwnedMaterial is { } owned)
        {
            owned.RestoreAsh(ash, snapshot.AshField, dayNumber);
            return;
        }
        ash.RestoreSnapshot(snapshot.FireSim?.Tick ?? 0, snapshot.AshField, dayNumber);
        if (snapshot.FireSim?.TransportFields is { Count: > 0 } transport)
            ash.SyncFromTransportFields(snapshot.FireSim.Tick, transport, dayNumber);
    }

    public static TimberbornConsequenceRestoreSummary RestoreConsequences(
        TimberbornBurnDamageService? burnDamageService,
        TimberbornConsequencePersistenceSnapshot snapshot)
    {
        if (burnDamageService is null || snapshot is null)
        {
            return default;
        }

        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamagePersistenceEntry> savedStates =
            snapshot.BurnDamageStates
                .Where(static entry => !string.IsNullOrWhiteSpace(entry.TargetKey))
                .GroupBy(static entry => new TimberbornBurnDamageTargetKey(entry.TargetKey))
                .ToDictionary(static group => group.Key, static group => group.First());

        TimberbornBurnDamageStateSnapshot[] restoredSnapshots = burnDamageService.CaptureState()
            .Select(current => savedStates.TryGetValue(current.TargetKey, out TimberbornBurnDamagePersistenceEntry saved)
                ? current with
                {
                    DamageTaken = saved.DamageTaken,
                    LastDamagedTick = saved.LastDamagedTick,
                }
                : current)
            .ToArray();
        burnDamageService.RestoreState(restoredSnapshots);
        var currentKeys = restoredSnapshots.Select(static current => current.TargetKey).ToHashSet();
        var unmatched = savedStates.Where(pair => !currentKeys.Contains(pair.Key)).Select(static pair => pair.Value).ToArray();
        return new TimberbornConsequenceRestoreSummary(savedStates.Count - unmatched.Length, unmatched.Length,
            unmatched.Count(static entry => entry.DamageTaken > 0 && TimberbornBurnDamageIdentity.IsLegacyRuntimeHash(entry.TargetKey)));
    }

    private static TimberbornFireSimPersistenceSnapshot DecodeFireSim(IReadOnlyList<string> parts)
    {
        return new TimberbornFireSimPersistenceSnapshot(
            ParseInt(parts[1]),
            ParseInt(parts[2]),
            ParseInt(parts[3]),
            ParseUInt(parts[4]),
            DecodeUInt16Array(parts[5]),
            DecodeUInt32Array(parts[6]));
    }

    private static TimberbornAshFieldEntry DecodeAshEntry(IReadOnlyList<string> parts)
    {
        int persistenceVersion = ParseInt(parts[7]);
        if (persistenceVersion < 1 || persistenceVersion > TimberbornAshFieldEntry.CurrentPersistenceVersion)
        {
            throw new FormatException($"Wildfire ash persistence version {persistenceVersion} is unsupported.");
        }

        return new TimberbornAshFieldEntry(
            ParseInt(parts[1]),
            (WildfireAshQuality)ParseInt(parts[2]),
            ParseInt(parts[3]),
            (TimberbornAshSourceKind)ParseInt(parts[4]),
            ParseUInt(parts[5]),
            ParseUInt(parts[6]),
            persistenceVersion,
            CreatedDayNumber: parts.Count >= 10 ? ParseInt(parts[8]) : 0,
            UpdatedDayNumber: parts.Count >= 10 ? ParseInt(parts[9]) : 0);
    }

    private static TimberbornBeaverFieldBehaviorStateEntry DecodeBeaverBehaviorEntry(IReadOnlyList<string> parts)
    {
        bool hasLastAction = parts.Count >= 8;
        bool hasFireHeatSamples = parts.Count >= 9;
        TimberbornBeaverFieldBehaviorVariant variant =
            (TimberbornBeaverFieldBehaviorVariant)ParseInt(parts[2]);
        int exposedSamples = ParseInt(hasLastAction ? parts[5] : parts[4]);
        int fireHeatSamples = hasFireHeatSamples
            ? ParseInt(parts[7])
            : variant == TimberbornBeaverFieldBehaviorVariant.FireHeat
                ? exposedSamples
                : 0;

        int persistenceVersion = ParseInt(hasFireHeatSamples ? parts[8] : hasLastAction ? parts[7] : parts[6]);
        if (persistenceVersion != TimberbornBeaverFieldBehaviorStateEntry.CurrentPersistenceVersion)
        {
            throw new FormatException($"Wildfire beaver persistence version {persistenceVersion} is unsupported.");
        }

        return new TimberbornBeaverFieldBehaviorStateEntry(
            persistenceVersion,
            DecodeString(parts[1]),
            variant,
            hasLastAction
                ? (TimberbornBeaverFieldBehaviorAction)ParseInt(parts[3])
                : TimberbornBeaverFieldBehaviorAction.NoOp,
            ParseUInt(hasLastAction ? parts[4] : parts[3]),
            exposedSamples,
            fireHeatSamples,
            ParseInt(hasLastAction ? parts[6] : parts[5]) != 0);
    }

    private static string EncodeString(string value)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
    }

    private static string DecodeString(string value)
    {
        return Encoding.UTF8.GetString(Convert.FromBase64String(value));
    }

    private static string EncodeUInt16Array(IReadOnlyList<ushort> values)
    {
        byte[] bytes = values
            .SelectMany(static value => BitConverter.GetBytes(value))
            .ToArray();
        return Convert.ToBase64String(bytes);
    }

    private static ushort[] DecodeUInt16Array(string encoded)
    {
        byte[] bytes = Convert.FromBase64String(encoded);
        if (bytes.Length % sizeof(ushort) != 0)
        {
            throw new FormatException("Wildfire packed-cell payload is truncated.");
        }

        return Enumerable.Range(0, bytes.Length / sizeof(ushort))
            .Select(index => BitConverter.ToUInt16(bytes, index * sizeof(ushort)))
            .ToArray();
    }

    private static string EncodeUInt32Array(IReadOnlyList<uint> values)
    {
        byte[] bytes = values
            .SelectMany(static value => BitConverter.GetBytes(value))
            .ToArray();
        return Convert.ToBase64String(bytes);
    }

    private static uint[] DecodeUInt32Array(string encoded)
    {
        byte[] bytes = Convert.FromBase64String(encoded);
        if (bytes.Length % sizeof(uint) != 0)
        {
            throw new FormatException("Wildfire transport-field payload is truncated.");
        }

        return Enumerable.Range(0, bytes.Length / sizeof(uint))
            .Select(index => BitConverter.ToUInt32(bytes, index * sizeof(uint)))
            .ToArray();
    }

    private static int ParseInt(string value)
    {
        return int.Parse(value, CultureInfo.InvariantCulture);
    }

    private static uint ParseUInt(string value)
    {
        return uint.Parse(value, CultureInfo.InvariantCulture);
    }
}

public static class TimberbornWildfirePersistenceKeys
{
    public static readonly SingletonKey Singleton = new("WildfireRuntime");

    public static readonly PropertyKey<string> FreshPaths = new("FreshPathsV1");
    public static readonly PropertyKey<string> GroundScorch = new("GroundScorchV1");
    public static readonly PropertyKey<string> FlameContacts = new("FlameContacts");
    public static readonly PropertyKey<string> SmokeBaselines = new("SmokeBaselinesV1");
    public static readonly PropertyKey<int> FirePhaseTicks = new("FirePhaseTicks");
    public static readonly PropertyKey<string> Snapshot = new("Snapshot");
}
