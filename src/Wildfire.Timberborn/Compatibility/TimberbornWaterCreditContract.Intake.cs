using System.Reflection;
using Timberborn.WaterBuildings;
using Timberborn.WaterSystem;

namespace Wildfire.Timberborn.Compatibility;

internal sealed partial class TimberbornWaterCreditContract
{
    private readonly FieldInfo _inputWaterService, _inputMap, _inputCreditService, _serviceChanges;
    private readonly Type _waterServiceType, _mapType;
    internal float WaterUnit { get; }
    // Transient identities for one synchronous operation, never saved or used to claim a quantity.
    internal readonly record struct CleanIntake(WaterInput Input, IWaterService Service,
        IThreadSafeWaterMap Map, TimberbornWaterCreditContract Contract)
    {
        // WaterInput.DemandCleanWaterAmount prefetches whole requests and suppresses small
        // top-ups. Use its verified service directly. The native task credits the difference
        // between two float depths, so round the request up by one relative float step.
        // Only settled credit can ever be spent. Any excess stays in the native intake.
        internal bool RequestShortfall(float clean)
        {
            float depth = Map.WaterDepth(Input.Coordinates);
            if (!float.IsFinite(depth) || depth <= 0 || clean >= Contract.WaterUnit) return false;
            const float relativeStep = 1f / (1 << 23);
            float missing = Contract.WaterUnit - clean;
            Service.RemoveCleanWater(Input.Coordinates, missing + Math.Max(depth, Contract.WaterUnit) * relativeStep);
            return true;
        }
    }

    private static float ReadNativeWaterUnit()
    {
        var converter = Type.GetType("Timberborn.WaterWorkshops.WaterGoodToWaterAmountConverter, Timberborn.WaterWorkshops", true)!;
        var method = converter.GetMethod("GetWaterAmount", BindingFlags.Public | BindingFlags.Static)!;
        var specType = method.GetParameters().Single().ParameterType.GenericTypeArguments.Single();
        if (specType.FullName != "Timberborn.Goods.GoodAmountSpec") throw new NotSupportedException("Unexpected native Water converter.");
        var spec = Activator.CreateInstance(specType)!;
        specType.GetProperty("Id")!.SetValue(spec, "Water");
        specType.GetProperty("Amount")!.SetValue(spec, 1);
        var amounts = Array.CreateInstance(specType, 1); amounts.SetValue(spec, 0);
        var quantum = (float)method.Invoke(null, new object[] { amounts })!;
        return float.IsFinite(quantum) && quantum > 0 ? quantum : throw new NotSupportedException("Invalid native Water quantum.");
    }
    internal WaterAmountChange SettledRemoval(WaterInputService service, WaterInput input) =>
        ((IWaterRemovalService)_removal.GetValue(service)!).GetWaterChangeUnsafe(input.Coordinates);

    internal (float Clean, float Dirty) Buffer(WaterInput input) => ((float)_clean.GetValue(input)!, (float)_dirty.GetValue(input)!);
    internal bool TryCaptureCleanIntake(WaterInput input, WaterInputService creditService, out CleanIntake intake)
    {
        intake = default;
        if (_inputWaterService.GetValue(input) is not IWaterService service || service.GetType() != _waterServiceType ||
            _inputMap.GetValue(input) is not IThreadSafeWaterMap map || map.GetType() != _mapType) return false;
        var candidate = new CleanIntake(input, service, map, this);
        if (!MatchesCleanIntake(candidate, creditService) ||
            (!input.IsUnderwater && Buffer(input).Clean < WaterUnit)) return false;
        intake = candidate;
        return true;
    }
    internal bool MatchesCleanIntake(CleanIntake intake, WaterInputService creditService)
    {
        if (!ReferenceEquals(intake.Contract, this) || !Fixed(intake.Input) || !KnownService(creditService) ||
            !ReferenceEquals(_inputCreditService.GetValue(intake.Input), creditService) ||
            !ReferenceEquals(_inputWaterService.GetValue(intake.Input), intake.Service) ||
            !ReferenceEquals(_inputMap.GetValue(intake.Input), intake.Map) ||
            !ReferenceEquals(_serviceChanges.GetValue(intake.Service), _removal.GetValue(creditService)) || !ValidBuffer(intake.Input)) return false;
        // The credited buffer remains owned after its withdrawal drains the native column.
        // Availability gates capture, not post-debit identity: spending the last full unit is valid.
        // Current contaminated water remains outside this clean-only prototype policy.
        float contamination = intake.Input.ContaminationPercentage;
        return float.IsFinite(contamination) && contamination == 0;
    }
}
