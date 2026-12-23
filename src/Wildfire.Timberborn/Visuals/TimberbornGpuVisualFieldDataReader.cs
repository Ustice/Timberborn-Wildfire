using System.Buffers;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Visuals;

public interface ITimberbornGpuVisualFieldDataReader
{
    IReadOnlyList<TimberbornGpuVisualFieldSample> ReadSamples(
        TimberbornGpuVisualFieldSurfaceBinding binding,
        IReadOnlyList<int> cellIndices,
        uint? tick);

    TimberbornSmokeHeightTelemetry ReadSmokeHeightTelemetry(
        TimberbornGpuVisualFieldSurfaceBinding binding,
        uint? tick);
}

public sealed class TimberbornComputeBufferVisualFieldDataReader : ITimberbornGpuVisualFieldDataReader
{
    public IReadOnlyList<TimberbornGpuVisualFieldSample> ReadSamples(
        TimberbornGpuVisualFieldSurfaceBinding binding,
        IReadOnlyList<int> cellIndices,
        uint? tick)
    {
        if (binding.VisualFieldsBuffer is not ComputeBuffer computeBuffer)
        {
            throw new InvalidOperationException(
                "The Timberborn GPU visual-field surface is not backed by a Unity ComputeBuffer.");
        }

        ComputeBuffer? atmosphericBuffer = binding.TransportFieldsBuffer as ComputeBuffer;

        return ReadBatch(cellIndices, tick,
            (values, start, count) => computeBuffer.GetData(values, 0, start, count),
            atmosphericBuffer is null ? null :
                (values, start, count) => atmosphericBuffer.GetData(values, 0, start, count));
    }

    public TimberbornSmokeHeightTelemetry ReadSmokeHeightTelemetry(
        TimberbornGpuVisualFieldSurfaceBinding binding,
        uint? tick)
    {
        if (binding.TransportFieldsBuffer is not ComputeBuffer atmosphericBuffer)
        {
            return TimberbornSmokeHeightTelemetry.Empty with { Tick = tick };
        }

        uint[] atmosphericFields = new uint[binding.CellCount];
        atmosphericBuffer.GetData(atmosphericFields);
        uint[]? materialFields = ReadMaterialFields(binding);
        return SummarizeSmokeHeight(binding, atmosphericFields, materialFields, tick);
    }

    // A bounded inspection can span disjoint cells. Read their enclosing range once
    // per channel buffer, avoiding a synchronous GPU fence for every individual cell.
    // Do not cache across calls: bindings swap and native actors move between samples.
    internal static IReadOnlyList<TimberbornGpuVisualFieldSample> ReadBatch(
        IReadOnlyList<int> cellIndices, uint? tick,
        Action<TimberbornVisualFieldValues[], int, int> readVisual, Action<uint[], int, int>? readTransport)
    {
        if (cellIndices.Count == 0) return Array.Empty<TimberbornGpuVisualFieldSample>();
        int first = cellIndices.Min();
        int count = checked(cellIndices.Max() - first + 1);
        // Scratch storage is pooled, but every requested value is overwritten by a
        // fresh read. Returned samples own their values and never expose these arrays.
        var visual = ArrayPool<TimberbornVisualFieldValues>.Shared.Rent(count);
        uint[]? transport = null;
        try
        {
            if (readTransport is not null) transport = ArrayPool<uint>.Shared.Rent(count);
            readVisual(visual, first, count);
            if (transport is not null) readTransport!(transport, first, count);
            var samples = new TimberbornGpuVisualFieldSample[cellIndices.Count];
            for (int i = 0; i < samples.Length; i++)
            {
                int index = cellIndices[i];
                int offset = index - first;
                TimberbornVisualFieldValues value = visual[offset];
                var atmospheric = WildfireTransportFieldState.Unpack(transport?[offset] ?? 0u);
                samples[i] = value.Read(atmospheric).At(index, tick);
            }
            return samples;
        }
        finally
        {
            ArrayPool<TimberbornVisualFieldValues>.Shared.Return(visual);
            if (transport is not null) ArrayPool<uint>.Shared.Return(transport);
        }
    }

    private static uint[]? ReadMaterialFields(TimberbornGpuVisualFieldSurfaceBinding binding)
    {
        if (binding.MaterialFieldsBuffer is not ComputeBuffer materialBuffer)
        {
            return null;
        }

        uint[] materialFields = new uint[binding.CellCount];
        materialBuffer.GetData(materialFields);
        return materialFields;
    }

    private static TimberbornSmokeHeightTelemetry SummarizeSmokeHeight(
        TimberbornGpuVisualFieldSurfaceBinding binding,
        IReadOnlyList<uint> atmosphericFields,
        IReadOnlyList<uint>? materialFields,
        uint? tick)
    {
        int layerSize = binding.Width * binding.Height;
        int smokeCells = 0;
        int groundContactSmokeCells = 0;
        int absoluteGroundSmokeCells = 0;
        int nearBottomSmokeCells = 0;
        int lowestSmokeZ = int.MaxValue;
        int highestSmokeZ = -1;
        int peakSmoke = 0;
        int smokeCellsAtLowestZ = 0;
        int contaminatedSmokeCells = 0;
        List<int> sourceSmokeIndices = new();
        List<int> nonSourceSmokeIndices = new();
        int nonSourceGroundContactSmokeCells = 0;

        Enumerable.Range(0, atmosphericFields.Count)
            .Select(index => (Index: index, Atmospheric: WildfireTransportFieldState.Unpack(atmosphericFields[index])))
            .Where(static sample => sample.Atmospheric.Smoke > 0)
            .ToList()
            .ForEach(sample =>
            {
                int z = sample.Index / layerSize;
                int smoke = sample.Atmospheric.Smoke;
                smokeCells++;
                absoluteGroundSmokeCells += z == 0 ? 1 : 0;
                nearBottomSmokeCells += z <= 2 ? 1 : 0;
                contaminatedSmokeCells += sample.Atmospheric.SmokeContamination > 0 ? 1 : 0;
                groundContactSmokeCells += IsGroundContactSmoke(sample.Index, z, layerSize, materialFields) ? 1 : 0;
                if (sample.Atmospheric.Source)
                {
                    sourceSmokeIndices.Add(sample.Index);
                }
                else
                {
                    nonSourceSmokeIndices.Add(sample.Index);
                    nonSourceGroundContactSmokeCells += IsGroundContactSmoke(sample.Index, z, layerSize, materialFields) ? 1 : 0;
                }

                peakSmoke = Math.Max(peakSmoke, smoke);
                highestSmokeZ = Math.Max(highestSmokeZ, z);
                if (z < lowestSmokeZ)
                {
                    lowestSmokeZ = z;
                    smokeCellsAtLowestZ = 1;
                }
                else if (z == lowestSmokeZ)
                {
                    smokeCellsAtLowestZ++;
                }
            });

        return new TimberbornSmokeHeightTelemetry(
            tick,
            smokeCells,
            groundContactSmokeCells,
            absoluteGroundSmokeCells,
            nearBottomSmokeCells,
            lowestSmokeZ == int.MaxValue ? -1 : lowestSmokeZ,
            highestSmokeZ,
            peakSmoke,
            smokeCellsAtLowestZ,
            contaminatedSmokeCells,
            sourceSmokeIndices.Count,
            nonSourceSmokeIndices.Count,
            nonSourceGroundContactSmokeCells,
            MaxSmokeDistance(nonSourceSmokeIndices, sourceSmokeIndices, binding.Width, binding.Height));
    }

    private static int MaxSmokeDistance(
        IReadOnlyList<int> nonSourceSmokeIndices,
        IReadOnlyList<int> sourceSmokeIndices,
        int width,
        int height)
    {
        if (nonSourceSmokeIndices.Count == 0 || sourceSmokeIndices.Count == 0)
        {
            return -1;
        }

        int layerSize = width * height;
        (int X, int Y, int Z)[] sources = sourceSmokeIndices
            .Select(index => ToCoordinate(index, width, layerSize))
            .ToArray();
        return nonSourceSmokeIndices
            .Select(index =>
            {
                (int x, int y, int z) = ToCoordinate(index, width, layerSize);
                return sources
                    .Select(source => Math.Abs(x - source.X) + Math.Abs(y - source.Y) + Math.Abs(z - source.Z))
                    .Min();
            })
            .Max();
    }

    private static (int X, int Y, int Z) ToCoordinate(int index, int width, int layerSize)
    {
        int z = index / layerSize;
        int layerIndex = index - (z * layerSize);
        return (layerIndex % width, layerIndex / width, z);
    }

    private static bool IsGroundContactSmoke(int index, int z, int layerSize, IReadOnlyList<uint>? materialFields)
    {
        if (materialFields is null)
        {
            return z == 0;
        }

        return IsNonEmptyMaterial(materialFields[index]) ||
            z == 0 ||
            IsNonEmptyMaterial(materialFields[index - layerSize]);
    }

    private static bool IsNonEmptyMaterial(uint packedMaterial)
    {
        return WildfireMaterialFieldState.Unpack(packedMaterial).MaterialClass != WildfireMaterialClass.Empty;
    }
}

public sealed class NullTimberbornGpuVisualFieldDataReader : ITimberbornGpuVisualFieldDataReader
{
    public static readonly NullTimberbornGpuVisualFieldDataReader Instance = new();

    private NullTimberbornGpuVisualFieldDataReader()
    {
    }

    public IReadOnlyList<TimberbornGpuVisualFieldSample> ReadSamples(
        TimberbornGpuVisualFieldSurfaceBinding binding,
        IReadOnlyList<int> cellIndices,
        uint? tick)
    {
        return cellIndices
            .Select(cellIndex => new TimberbornGpuVisualFieldSample(
                cellIndex,
                tick,
                Fire: 0f,
                Smoke: 0f,
                SmokeContamination: 0f,
                Ash: 0f,
                AshContamination: 0f,
                Source: false,
                Visibility: 0f))
            .ToArray();
    }

    public TimberbornSmokeHeightTelemetry ReadSmokeHeightTelemetry(
        TimberbornGpuVisualFieldSurfaceBinding binding,
        uint? tick)
    {
        return TimberbornSmokeHeightTelemetry.Empty with { Tick = tick };
    }
}

// Exact float4 payload written by FireSim.compute; independent of Unity object types.
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
internal readonly record struct TimberbornVisualFieldValues(float Fire, float Smoke, float Ash, float Visibility)
{
    internal VisualFieldReading Read(WildfireTransportFieldState air) =>
        new(Fire, Smoke, Ash, Visibility, air.Steam / 7f, air.Smoke / 7f,
            air.SmokeContamination / 7f, air.AshContamination / 7f, air.Source);
}

// Resident sampling already knows the cell and committed tick. Keep its channels
// inline and attach the address only when returning a public inspection result.
internal readonly record struct VisualFieldReading(
    float Fire, float Smoke, float Ash, float Visibility, float Steam, float AtmosphericSmoke,
    float SmokeContamination, float AshContamination, bool Source)
{
    internal TimberbornGpuVisualFieldSample At(int index, uint? tick) =>
        new(index, tick, Fire, Smoke, Ash, Visibility, Steam, AtmosphericSmoke,
            SmokeContamination, AshContamination, Source);

    internal static VisualFieldReading From(TimberbornGpuVisualFieldSample sample) =>
        new(sample.Fire, sample.Smoke, sample.Ash, sample.Visibility, sample.Steam,
            sample.AtmosphericSmoke, sample.SmokeContamination, sample.AshContamination, sample.Source);
}
