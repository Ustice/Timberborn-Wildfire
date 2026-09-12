using System.Reflection;
using System.Security.Cryptography;
using Timberborn.MapIndexSystem;
using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Compatibility;

internal readonly record struct TimberbornNativeWaterTaintReceipt(Vector3Int Coordinates,
    TimberbornWaterColumnState Before, TimberbornWaterColumnState After);

/// <summary>Version-bound native water mutation. The caller owns any paired GPU ash-removal receipt.</summary>
internal sealed class TimberbornNativeWaterTaint
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly IThreadSafeWaterMap _water;
    private readonly MapIndexService _indices;
    private readonly ITickableSingletonService _ticks;
    private readonly NativeResourceCoordinator _guard;
    private readonly object _simulator, _storage;
    private readonly FieldInfo _columnsField, _countsField;
    private readonly TickOnlyArray<byte> _counts;
    private readonly TimberbornWaterColumnTaint _columns;
    private readonly int _thread = Environment.CurrentManagedThreadId;

    internal TimberbornNativeWaterTaint(IThreadSafeWaterMap water, MapIndexService indices,
        ITickableSingletonService ticks, NativeResourceCoordinator guard)
    {
        RequireSupported();
        _water = water; _indices = indices; _ticks = ticks; _guard = guard;
        var assembly = typeof(IWaterService).Assembly;
        var mapType = assembly.GetType("Timberborn.WaterSystem.ThreadSafeWaterMap", true)!;
        var simulatorType = assembly.GetType("Timberborn.WaterSystem.WaterSimulator", true)!;
        if (water.GetType() != mapType || !ReferenceEquals(Field(mapType, "_mapIndexService").GetValue(water), indices))
            throw new NotSupportedException("Water taint requires the exact current native map and index service.");
        _simulator = Field(mapType, "_waterSimulator").GetValue(water)!;
        if (_simulator.GetType() != simulatorType)
            throw new NotSupportedException("Water taint requires the exact native simulator.");
        _columnsField = Field(simulatorType, "_waterColumns");
        _countsField = Field(simulatorType, "_columnCounts");
        _storage = _columnsField.GetValue(_simulator)!;
        _counts = (TickOnlyArray<byte>)_countsField.GetValue(_simulator)!;
        _columns = TimberbornWaterColumnTaint.Create(_storage);
    }

    internal TimberbornNativeWaterTaintReceipt Apply(Vector3Int coordinates, float contaminationVolume)
    {
        var prepared = _guard.CaptureAtRest(() =>
        {
            int index = Resolve(coordinates);
            var before = _columns.Read(index);
            return (Index: index, Before: before, Commit: _columns.Prepare(index, contaminationVolume));
        });
        TimberbornNativeWaterTaintReceipt receipt = default;
        _guard.TransferInventory(() =>
        {
            if (Resolve(coordinates) != prepared.Index)
                throw new InvalidOperationException("Native water column moved after taint preparation.");
            prepared.Commit();
            // Publish the real native authoritative columns through the native cache update path.
            ((ITickableSingleton)_water).Tick();
            var after = _columns.Read(prepared.Index);
            if (after.Depth != prepared.Before.Depth || after.Overflow != prepared.Before.Overflow ||
                _water.ColumnContamination(coordinates) != after.Contamination)
                throw new InvalidOperationException("Native taint did not preserve water volume and publish exact contamination.");
            receipt = new(coordinates, prepared.Before, after);
        });
        return receipt;
    }

    internal TimberbornWaterColumnState Read(Vector3Int coordinates) =>
        _guard.CaptureAtRest(() => _columns.Read(Resolve(coordinates)));

    /// <summary>Prepare under the caller's read scope; invoke once inside its paired GPU/native mutation scope.</summary>
    internal Func<byte, float> PrepareUnitsDuringScope(Vector3Int coordinates, float volumePerUnit, byte limit)
    {
        if (limit is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(limit));
        int index = Resolve(coordinates);
        var before = _columns.Read(index);
        var writes = Enumerable.Range(1, limit).Select(units => _columns.PrepareSaturating(index, volumePerUnit * units)).ToArray();
        bool attempted = false;
        return units =>
        {
            if (attempted || units > limit) throw new InvalidOperationException("Native water dose receipt is invalid or already committed.");
            attempted = true;
            if (units == 0) return 0;
            if (Resolve(coordinates) != index) throw new InvalidOperationException("Native water column moved before paired delivery.");
            writes[units - 1]();
            ((ITickableSingleton)_water).Tick();
            var after = _columns.Read(index);
            if (after.Depth != before.Depth || after.Overflow != before.Overflow ||
                _water.ColumnContamination(coordinates) != after.Contamination)
                throw new InvalidOperationException("Paired native water dose failed volume or publication readback.");
            return (after.Contamination - before.Contamination) * before.Volume;
        };
    }

    private int Resolve(Vector3Int coordinates)
    {
        if (Environment.CurrentManagedThreadId != _thread || _ticks.IsStartingParallelTick || !_ticks.ParalleTicklIsFinished)
            throw new InvalidOperationException("Native water taint requires the settled owning thread.");
        if (!ReferenceEquals(_storage, _columnsField.GetValue(_simulator)) ||
            !ReferenceEquals(_counts, _countsField.GetValue(_simulator)))
            throw new InvalidOperationException("Native water authority changed after binding.");
        int index = _indices.CellToIndex(new Vector2Int(coordinates.x, coordinates.y));
        var counts = _counts.GetSpan();
        if (index < 0 || index >= counts.Length)
            throw new ArgumentOutOfRangeException(nameof(coordinates));
        for (int level = 0; level < counts[index]; level++)
        {
            int selected = index + level * _indices.VerticalStride;
            var column = _columns.Read(selected);
            if (coordinates.z >= column.Floor && coordinates.z < column.Ceiling &&
                coordinates.z < column.Floor + column.Depth)
                return selected;
        }
        throw new InvalidOperationException("Native water taint requires an underwater cell in an existing column.");
    }

    private static FieldInfo Field(Type type, string name)
    {
        var field = type.GetField(name, Fields);
        return field?.DeclaringType == type ? field : throw new NotSupportedException($"Missing native water field {type.Name}.{name}.");
    }

    private static void RequireSupported()
    {
        var directory = Path.GetDirectoryName(typeof(IWaterService).Assembly.Location)!;
        foreach (var pair in Fingerprints)
        {
            using var stream = File.OpenRead(Path.Combine(directory, pair.Key));
            using var sha = SHA256.Create();
            if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != pair.Value)
                throw new NotSupportedException("Native water taint requires its verified Timberborn assembly versions.");
        }
    }

    private static readonly IReadOnlyDictionary<string, string> Fingerprints = new Dictionary<string, string>
    {
        ["Timberborn.WaterSystem.dll"] = "0680fd336e1d33ac7107b8a4f7d5e47f0535cd0d998c6654086ade44d8bebe20",
        ["Timberborn.TickSystem.dll"] = "5df66413408a54fc616343668600f114fd33056fafe0bf4b2465be084c55cb9d",
        ["Timberborn.MapIndexSystem.dll"] = "98835422a1ece2779495dfd3751ec5346734bdf279393f63da4f76828483220e",
    };
}
