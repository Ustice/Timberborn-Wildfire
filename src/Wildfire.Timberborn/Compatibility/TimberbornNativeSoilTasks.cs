using System.Linq.Expressions;
using System.Reflection;
using Timberborn.Multithreading;
using Timberborn.Common;
using Timberborn.TickSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Compatibility;

/// <summary>Constructs the installed native tasks against their original, current authority arrays.</summary>
internal sealed class TimberbornNativeSoilTasks
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    internal readonly IParallelizer Parallelizer;
    internal readonly int Height;
    internal readonly float SpreadingRate, Maximum;
    internal readonly Func<IParallelizerSingleTask> Preparation;
    internal readonly Func<IParallelizerLoopTask> Counting, Publication;
    internal readonly Func<float[]> Candidates, PreviousCandidates;
    internal readonly Func<ReadOnlyArray<bool>> Barriers;
    private readonly Func<TickOnlyArray<float>> _candidateStorage, _levelStorage;

    internal TimberbornNativeSoilTasks(object simulator)
    {
        var sim = Expression.Constant(simulator);
        _candidateStorage = Expression.Lambda<Func<TickOnlyArray<float>>>(Field(sim, "_contaminationCandidates")).Compile();
        _levelStorage = Expression.Lambda<Func<TickOnlyArray<float>>>(Field(sim, "_contaminationLevels")).Compile();
        var starter = Field(sim, "_soilContaminationSimulationTaskStarter");
        Parallelizer = Read<IParallelizer>(Field(starter, "_parallelizer"));
        Height = Read<Vector3Int>(Field(starter, "_mapSize")).y;
        SpreadingRate = Read<float>(Field(starter, "_contaminationSpreadingRate"));
        Maximum = Read<float>(Field(starter, "_maximumSoilContamination"));
        var values = new Dictionary<string, Expression>();
        foreach (var name in new[] { "contaminationCandidates", "lastTickContaminationCandidates", "contaminationLevels", "contaminationsChangedLastTick" })
            values[name] = Expression.Call(Field(sim, "_" + name), "GetArray", Type.EmptyTypes);
        Candidates = Expression.Lambda<Func<float[]>>(values["contaminationCandidates"]).Compile();
        PreviousCandidates = Expression.Lambda<Func<float[]>>(values["lastTickContaminationCandidates"]).Compile();
        foreach (var name in new[] { "waterColumnRetriever", "ceilingRetriever", "stride", "verticalStride", "maximumSoilContamination",
            "regularSpreadCost", "diagonalSpreadCost", "contaminationDecayRate", "contaminationSpreadingRate", "minimumWaterContamination",
            "contaminationScaler", "verticalCostModifier", "contaminationThreshold", "contaminationPositiveEqualizationRate", "contaminationNegativeEqualizationRate" })
            values[name] = Field(starter, "_" + name);
        values["xMapSize"] = Expression.Property(Field(starter, "_mapSize"), "x");
        AddMap(values, sim, "_threadSafeWaterMap", "waterColumnCounts", "ColumnCounts", "waterColumns", "WaterColumns");
        AddMap(values, sim, "_threadSafeColumnTerrainMap", "terrainColumnCounts", "ColumnCounts", "terrainColumns", "TerrainColumns");
        AddMap(values, sim, "_soilBarrierMap", "contaminationBarriers", "ContaminationBarriers", "aboveMoistureBarriers", "AboveMoistureBarriers");
        Barriers = Expression.Lambda<Func<ReadOnlyArray<bool>>>(values["contaminationBarriers"]).Compile();
        var assembly = simulator.GetType().Assembly;
        Preparation = Factory<IParallelizerSingleTask>(assembly, "ContaminationDataPreparationTask", values);
        Counting = Factory<IParallelizerLoopTask>(assembly, "ContaminationCandidatesCountingTask", values);
        Publication = Factory<IParallelizerLoopTask>(assembly, "ContaminationsUpdateTask", values);
    }

    internal (float Candidate, float Level) ReadAtRest(int column) =>
        (_candidateStorage().GetReadOnlySpan()[column], _levelStorage().GetReadOnlySpan()[column]);

    private static void AddMap(Dictionary<string, Expression> values, Expression sim, string field,
        string first, string firstProperty, string second, string secondProperty)
    {
        var map = Field(sim, field);
        values[first] = Expression.Property(map, firstProperty);
        values[second] = Expression.Property(map, secondProperty);
    }

    // Compiled once on the main thread. Reflection and expression compilation never run in worker rows.
    private static Func<T> Factory<T>(Assembly assembly, string name, IReadOnlyDictionary<string, Expression> values)
    {
        var type = assembly.GetType("Timberborn.SoilContaminationSystem." + name, true)!;
        var constructor = type.GetConstructors().Single();
        var arguments = constructor.GetParameters().Select(parameter =>
        {
            var value = values[parameter.Name!];
            if (value.Type == parameter.ParameterType) return value;
            // The native counting/publication tasks wrap their float arrays in ReadOnlyArray<float>.
            var wrapper = parameter.ParameterType.GetConstructor(new[] { value.Type }) ??
                throw new NotSupportedException("Native soil task parameter contract changed.");
            return (Expression)Expression.New(wrapper, value);
        });
        return Expression.Lambda<Func<T>>(Expression.Convert(Expression.New(constructor, arguments), typeof(T))).Compile();
    }

    private static MemberExpression Field(Expression owner, string name) => Expression.Field(owner,
        owner.Type.GetField(name, Fields) ?? throw new NotSupportedException("Native soil field contract changed: " + name));
    private static T Read<T>(Expression value) => Expression.Lambda<Func<T>>(value).Compile()();
}
