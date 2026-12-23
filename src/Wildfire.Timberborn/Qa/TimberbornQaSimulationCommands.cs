using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

public interface ITimberbornQaDeltaStimulus
{
    TimberbornQaDeltaStimulusResult QueueDeltaStimulus(string targetSelector);
}

public sealed record TimberbornQaDeltaStimulusResult(
    string TargetSelector,
    int CellIndex,
    int X,
    int Y,
    int Z,
    WildfireMaterialClass MaterialClass,
    uint CompanionTargetId,
    ushort InitialCell,
    byte SetHeat,
    int QueuedHeatChangeCount,
    byte? SetAsh = null,
    byte? SetAshContamination = null,
    int? QueuedAshChangeCount = null,
    string? BurnDamageTargetKey = null,
    string? BurnDamageSpecId = null,
    TimberbornBurnDamageTargetKind? BurnDamageTargetKind = null,
    int? BurnDamageRemainingCapacity = null,
    byte? BurnDamageProbeFuel = null,
    byte? BurnDamageSpendFuel = null,
    string? DirectTargetKind = null,
    string? DirectTargetStableId = null,
    int? DirectTargetScannedCellCount = null,
    string? TargetSource = null,
    int? RegisteredBurnDamageTargetCount = null,
    int? RegisteredCropBurnTargetCount = null,
    int? RegisteredCropBurnOwnedCellCount = null,
    int? SustainedHeatSetCell = null,
    int? SustainedHeatRequestedCycleCount = null,
    int? SustainedHeatCompletedCycleCount = null,
    int? SustainedHeatRemainingCycleCount = null,
    int? SustainedHeatQueuedCycleNumber = null,
    string? BeaverExposureTargetBeaverId = null,
    int? BeaverExposureTargetBeaverX = null,
    int? BeaverExposureTargetBeaverY = null,
    int? BeaverExposureTargetBeaverZ = null,
    int? BeaverExposureTargetCandidateCells = null,
    int? BeaverExposureTargetSampledBeavers = null,
    int? BeaverExposureTargetSkippedNoPositionApi = null,
    int? BeaverExposureTargetSkippedBoundedSampling = null,
    byte? SetSmoke = null,
    byte? SetSmokeContamination = null,
    int? QueuedSmokeChangeCount = null);

public interface ITimberbornQaBuildingBurnoutStimulus
{
    TimberbornQaBuildingBurnoutStimulusResult QueueBuildingBurnoutStimulus();
}

public sealed record TimberbornQaBuildingBurnoutStimulusTarget(
    int CellIndex,
    int X,
    int Y,
    int Z,
    int ScannedCellCount);

public sealed record TimberbornQaBuildingBurnoutStimulusResult(
    int CellIndex,
    int X,
    int Y,
    int Z,
    int ScannedCellCount,
    byte SetHeat,
    byte SetFuel,
    int QueuedFieldChangeCount);

public interface ITimberbornQaWaterSuppressionStimulus
{
    TimberbornQaWaterSuppressionStimulusResult QueueWaterSuppressionStimulus(string targetSelector);
}

public sealed record TimberbornQaWaterSuppressionStimulusResult(
    string TargetSelector,
    int CellIndex,
    int X,
    int Y,
    int Z,
    WildfireMaterialClass MaterialClass,
    uint CompanionTargetId,
    ushort InitialCell,
    byte SetWater,
    int QueuedWaterChangeCount,
    byte TargetSoilContamination = 0,
    bool IsAffectedCellContaminated = false,
    bool IsContaminatedSuppressionInput = false,
    bool IsBadwaterSuppressionInput = false);

public interface ITimberbornQaAshWaterStimulus
{
    TimberbornQaAshWaterStimulusResult QueueAshWaterStimulus(string target);
}

public sealed record TimberbornQaAshWaterStimulusResult(
    string Target,
    string AshQuality,
    int CellIndex,
    int X,
    int Y,
    int Z,
    WildfireMaterialClass MaterialClass,
    uint CompanionTargetId,
    ushort InitialCell,
    byte SetAsh,
    byte SetAshContamination,
    byte SetWater,
    int QueuedAshChangeCount,
    int QueuedWaterChangeCount,
    int ExpectedWaterTaintAttemptCount,
    bool ExpectedWaterTaint);

public static class TimberbornQaAshWaterStimulusTargets
{
    public const string Clean = "clean";
    public const string Tainted = "tainted";

    private static readonly HashSet<string> KnownTargets = new(StringComparer.OrdinalIgnoreCase)
    {
        Clean,
        Tainted,
    };

    public static bool IsKnownTarget(string target)
    {
        return KnownTargets.Contains(target);
    }

    public static string Normalize(string target)
    {
        string normalized = target.Trim().ToLowerInvariant();
        return IsKnownTarget(normalized)
            ? normalized
            : throw new ArgumentException("Ash-water QA target must be clean or tainted.", nameof(target));
    }
}

public interface ITimberbornQaBurnDurationStimulus
{
    TimberbornQaBurnDurationStimulusResult QueueBurnDurationStimulus(string target);
}

public interface ITimberbornQaFireSimParameterPresetSelector
{
    TimberbornQaFireSimParameterPresetResult SelectFireSimParameterPreset(string presetName);
}

public sealed record TimberbornQaFireSimParameterPresetResult(string Name, FireSimParameters Parameters);

public sealed record TimberbornQaBurnDurationStimulusResult(
    string Target,
    int CellIndex,
    int X,
    int Y,
    int Z,
    WildfireMaterialClass MaterialClass,
    uint CompanionTargetId,
    ushort InitialCell,
    byte InitialFuel,
    byte SetHeat,
    uint TimeoutTicks,
    int SustainedHeatTicks,
    int QueuedHeatChangeCount);

public sealed record TimberbornQaBurnDurationProofState(
    string Target,
    int CellIndex,
    int X,
    int Y,
    int Z,
    byte InitialFuel,
    uint QueuedTick,
    uint TimeoutTicks,
    int SustainedHeatTicks = 0,
    int SustainedHeatAppliedTicks = 0,
    bool SustainedHeatComplete = false,
    uint? BurnStartTick = null,
    uint? DepletionTick = null,
    uint? ElapsedBurnTicks = null,
    bool TimedOut = false,
    string Status = "queued")
{
    public static readonly TimberbornQaBurnDurationProofState Placeholder = new(
        "placeholder",
        -1,
        -1,
        -1,
        -1,
        0,
        0,
        0,
        Status: "placeholder");
}

public static class TimberbornQaBurnDurationStimulusTargets
{
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";
    public const uint DefaultTimeoutTicks = 64;

    private static readonly IReadOnlyDictionary<string, byte> InitialFuelByTarget =
        new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
        {
            [Low] = 4,
            [Medium] = 9,
            [High] = 15,
        };

    public static bool IsKnownTarget(string target)
    {
        return InitialFuelByTarget.ContainsKey(target);
    }

    public static byte InitialFuel(string target)
    {
        return InitialFuelByTarget.TryGetValue(target, out byte fuel)
            ? fuel
            : throw new ArgumentException("Burn-duration QA target must be low, medium, or high.", nameof(target));
    }

    public static TimberbornQaBurnDurationStimulusTarget SelectTarget(
        FireGrid grid,
        IReadOnlyList<TimberbornImportedFieldTarget> importedTargets,
        string target)
    {
        if (!IsKnownTarget(target))
        {
            throw new ArgumentException("Burn-duration QA target must be low, medium, or high.", nameof(target));
        }

        if (importedTargets is null)
        {
            throw new ArgumentNullException(nameof(importedTargets));
        }

        TimberbornImportedFieldTarget? selectedTarget = importedTargets
            .Where(static candidate => PackedCell.Terrain(candidate.InitialCell) == 1)
            .Where(static candidate => PackedCell.Flammability(candidate.InitialCell) > 0)
            .Where(static candidate => PackedCell.Fuel(candidate.InitialCell) > 0)
            .Where(candidate => IsTargetFuelBand(target, PackedCell.Fuel(candidate.InitialCell)))
            .OrderBy(static candidate => TargetPriority(candidate.MaterialClass))
            .ThenBy(static candidate => candidate.CellIndex)
            .Select(static candidate => (TimberbornImportedFieldTarget?)candidate)
            .FirstOrDefault();

        if (!selectedTarget.HasValue)
        {
            throw new InvalidOperationException(
                $"No imported burn-duration field target was found for fuel band '{target}'.");
        }
        TimberbornImportedFieldTarget selectedTargetValue = selectedTarget.Value;

        return new TimberbornQaBurnDurationStimulusTarget(
            target.ToLowerInvariant(),
            selectedTargetValue.CellIndex,
            selectedTargetValue.X,
            selectedTargetValue.Y,
            selectedTargetValue.Z,
            selectedTargetValue.MaterialClass,
            selectedTargetValue.CompanionTargetId,
            selectedTargetValue.InitialCell,
            (byte)PackedCell.Fuel(selectedTargetValue.InitialCell));
    }

    private static bool IsTargetFuelBand(string target, int fuel)
    {
        return target.ToLowerInvariant() switch
        {
            Low => fuel is > 0 and <= 4,
            Medium => fuel is >= 5 and <= 10,
            High => fuel >= 11,
            _ => false,
        };
    }

    private static int TargetPriority(WildfireMaterialClass materialClass)
    {
        return materialClass switch
        {
            WildfireMaterialClass.Tree => 0,
            WildfireMaterialClass.Vegetation => 1,
            WildfireMaterialClass.Crop => 2,
            WildfireMaterialClass.Storage => 3,
            WildfireMaterialClass.Building => 4,
            _ => 5,
        };
    }
}

public static class TimberbornQaFieldTargetSelectors
{
    public const string Default = "burnable";
    public const string Tree = "tree";
    public const string ContaminatedTree = "contaminated-tree";
    public const string TaintedAsh = "tainted-ash";
    public const string SelectedTree = "selected-tree";
    public const string CenterTree = "center-tree";
    public const string BeaverExposure = "beaver-exposure";
    public const string ToxicBeaverExposure = "toxic-beaver-exposure";
    public const string Vegetation = "vegetation";
    public const string Crop = "crop";
    public const string Bush = "bush";
    public const string Storage = "storage";
    public const string Building = "building";
    public const string Lodge = "lodge";
    public const string DistrictCenter = "district-center";
    public const string Infrastructure = "infrastructure";
    public const string Dynamite = "dynamite";
    public const string Detonator = "detonator";
    public const string Tunnel = "tunnel";
    public const string PathInfrastructure = "path-infrastructure";
    public const string PowerInfrastructure = "power-infrastructure";
    public const string WaterInfrastructure = "water-infrastructure";

    private static readonly HashSet<string> KnownSelectors = new(StringComparer.OrdinalIgnoreCase)
    {
        Default,
        Tree,
        ContaminatedTree,
        TaintedAsh,
        SelectedTree,
        CenterTree,
        BeaverExposure,
        ToxicBeaverExposure,
        Vegetation,
        Crop,
        Bush,
        Storage,
        Building,
        Lodge,
        DistrictCenter,
        Infrastructure,
        Dynamite,
        Detonator,
        Tunnel,
        PathInfrastructure,
        PowerInfrastructure,
        WaterInfrastructure,
    };

    public static bool IsKnown(string selector)
    {
        return KnownSelectors.Contains(selector);
    }

    public static string Normalize(string selector)
    {
        string normalized = selector.Trim().ToLowerInvariant();
        return IsKnown(normalized)
            ? normalized
            : throw new ArgumentException(
                $"QA field target selector must be one of: {string.Join(", ", KnownSelectors.OrderBy(static value => value))}.",
                nameof(selector));
    }

    public static bool Matches(WildfireMaterialClass materialClass, string selector) =>
        MatchesNormalized(materialClass, Normalize(selector));

    internal static bool MatchesNormalized(WildfireMaterialClass materialClass, string selector)
    {
        return selector switch
        {
            Default => true,
            Tree => materialClass == WildfireMaterialClass.Tree,
            ContaminatedTree => materialClass == WildfireMaterialClass.Tree,
            TaintedAsh => materialClass is WildfireMaterialClass.Tree or
                WildfireMaterialClass.Vegetation or
                WildfireMaterialClass.Crop,
            SelectedTree => materialClass == WildfireMaterialClass.Tree,
            CenterTree => materialClass == WildfireMaterialClass.Tree,
            BeaverExposure => false,
            ToxicBeaverExposure => false,
            Vegetation => materialClass == WildfireMaterialClass.Vegetation,
            Crop => materialClass == WildfireMaterialClass.Crop,
            Bush => materialClass is WildfireMaterialClass.Vegetation or WildfireMaterialClass.Crop,
            Storage => materialClass == WildfireMaterialClass.Storage,
            Building => materialClass == WildfireMaterialClass.Building,
            Lodge => materialClass == WildfireMaterialClass.Building,
            DistrictCenter => materialClass == WildfireMaterialClass.Building,
            Infrastructure => materialClass == WildfireMaterialClass.Infrastructure,
            Dynamite => false,
            Detonator => false,
            Tunnel => false,
            PathInfrastructure => materialClass == WildfireMaterialClass.Infrastructure,
            PowerInfrastructure => materialClass == WildfireMaterialClass.Infrastructure,
            WaterInfrastructure => materialClass == WildfireMaterialClass.Infrastructure,
            _ => false,
        };
    }

    public static bool IsBurnDamageProbeSelector(string selector)
    {
        return Normalize(selector) is Building or Lodge or Storage or DistrictCenter or Infrastructure or PathInfrastructure or
            PowerInfrastructure or WaterInfrastructure;
    }

    public static bool IsDirectConsequenceTargetSelector(string selector)
    {
        return Normalize(selector) is Dynamite or Detonator or Tunnel;
    }
}

public sealed record TimberbornQaBurnDurationStimulusTarget(
    string Target,
    int CellIndex,
    int X,
    int Y,
    int Z,
    WildfireMaterialClass MaterialClass,
    uint CompanionTargetId,
    ushort InitialCell,
    byte InitialFuel);

public interface ITimberbornQaBuildingBurnoutStimulusTargetProvider
{
    TimberbornQaBuildingBurnoutStimulusTarget FindTarget(FireGrid grid);
}

public sealed class NullTimberbornQaDeltaStimulus : ITimberbornQaDeltaStimulus
{
    public static readonly NullTimberbornQaDeltaStimulus Instance = new();

    private NullTimberbornQaDeltaStimulus()
    {
    }

    public TimberbornQaDeltaStimulusResult QueueDeltaStimulus(string targetSelector)
    {
        throw new InvalidOperationException("QA delta stimulus is unavailable until the Timberborn fire runtime is initialized.");
    }
}

public sealed class NullTimberbornQaBuildingBurnoutStimulus : ITimberbornQaBuildingBurnoutStimulus
{
    public static readonly NullTimberbornQaBuildingBurnoutStimulus Instance = new();

    private NullTimberbornQaBuildingBurnoutStimulus()
    {
    }

    public TimberbornQaBuildingBurnoutStimulusResult QueueBuildingBurnoutStimulus()
    {
        throw new InvalidOperationException(
            "QA building burnout stimulus is unavailable until the Timberborn fire runtime is initialized.");
    }
}

public sealed class NullTimberbornQaWaterSuppressionStimulus : ITimberbornQaWaterSuppressionStimulus
{
    public static readonly NullTimberbornQaWaterSuppressionStimulus Instance = new();

    private NullTimberbornQaWaterSuppressionStimulus()
    {
    }

    public TimberbornQaWaterSuppressionStimulusResult QueueWaterSuppressionStimulus(string targetSelector)
    {
        throw new InvalidOperationException(
            "QA water suppression stimulus is unavailable until the Timberborn fire runtime is initialized.");
    }
}

public sealed class NullTimberbornQaAshWaterStimulus : ITimberbornQaAshWaterStimulus
{
    public static readonly NullTimberbornQaAshWaterStimulus Instance = new();

    private NullTimberbornQaAshWaterStimulus()
    {
    }

    public TimberbornQaAshWaterStimulusResult QueueAshWaterStimulus(string target)
    {
        throw new InvalidOperationException(
            "QA ash-water stimulus is unavailable until the Timberborn fire runtime is initialized.");
    }
}

public sealed class NullTimberbornQaBurnDurationStimulus : ITimberbornQaBurnDurationStimulus
{
    public static readonly NullTimberbornQaBurnDurationStimulus Instance = new();

    private NullTimberbornQaBurnDurationStimulus()
    {
    }

    public TimberbornQaBurnDurationStimulusResult QueueBurnDurationStimulus(string target)
    {
        throw new InvalidOperationException(
            "QA burn-duration stimulus is unavailable until the Timberborn fire runtime is initialized.");
    }
}

public sealed class NullTimberbornQaFireSimParameterPresetSelector : ITimberbornQaFireSimParameterPresetSelector
{
    public static readonly NullTimberbornQaFireSimParameterPresetSelector Instance = new();

    private NullTimberbornQaFireSimParameterPresetSelector()
    {
    }

    public TimberbornQaFireSimParameterPresetResult SelectFireSimParameterPreset(string presetName)
    {
        throw new InvalidOperationException("QA fire sim parameter preset selection is unavailable.");
    }
}
