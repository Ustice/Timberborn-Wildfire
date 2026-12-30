using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

public sealed partial class TimberbornComputeFireSimulator : IFireSimFieldDeltaBackend
{
    private const string ChangedInputsKernel = "ApplyChangedFields";
    bool IFireSimFieldDeltaBackend.ReportsInputs => _inputKernelName == ChangedInputsKernel;
    private const string ChangedFieldsKernel = "SimulateChangedFields";
    bool IFireSimFieldDeltaBackend.ReportsTransport => _simulationKernelName == ChangedFieldsKernel;

    CellDelta[] IFireSimStepBackend.ReadDeltas(uint tick)
    {
        FireSimFieldPatch unused = default;
        return ReadChanges(tick, ref unused);
    }

    CellDelta[] IFireSimFieldDeltaBackend.ReadDeltas(uint tick, ref FireSimFieldPatch patch) =>
        ReadChanges(tick, ref patch);

    private CellDelta[] ReadChanges(uint tick, ref FireSimFieldPatch patch)
    {
        _logSink.StepInfo($"wildfire_timberborn_gpu_readback_started tick={tick}");
        long started = StepClock.Now;
        var raw = _handoffRead?.Value.Deltas ?? ReadDeltaWords();
        int count = 0;
        foreach (var delta in raw)
        {
            if (delta.Index == uint.MaxValue)
            {
                if (_inputKernelName != ChangedInputsKernel || delta.OldCell != 0 || delta.NewCell != 0 || delta.SlotId != 0)
                    throw new InvalidOperationException("Malformed material transfer marker.");
                if (patch.Enabled) patch.Transfer(delta.TargetId);
                continue;
            }
            if (patch.Enabled)
                patch.Apply(checked((int)delta.Index), delta.OldCell, delta.NewCell, delta.TargetId, delta.SlotId);
            if (delta.ChangesFire) count++;
        }
        // Smoke alone must not cause damage, alarms or fire listener events.
        var result = count == 0 ? Array.Empty<CellDelta>() : new CellDelta[count];
        int next = 0;
        foreach (var delta in raw)
            if (delta.ChangesFire)
                result[next++] = new(checked((int)delta.Index), (ushort)(delta.OldCell & 0xffffu),
                    (ushort)(delta.NewCell & 0xffffu), delta.TargetId, delta.SlotId);
        long completed = StepClock.Now;
        _logSink.StepInfo(
            $"wildfire_timberborn_gpu_readback_completed tick={tick} delta_count={count} " +
            $"elapsed_ms={StepClock.FormatMs(started, completed)}");
#if WILDFIRE_STAGE_TRACE
        _logSink.Info($"wildfire_field_updates tick={tick} records={raw.Length} fire={count} patched={patch.Enabled}");
#endif
        return result;
    }

    private static bool CanBatchReadbacks =>
        Application.platform == RuntimePlatform.OSXPlayer && SystemInfo.supportsAsyncGPUReadback;

    private (GpuCellDelta[] Deltas, uint[] Materials) ReadHandoff(int count)
    {
        // Include the header row. The host request bounds the read, even
        // when the receipt itself is malformed or the shader rejects it.
        int bytes = checked((count + 1) * FireSimMaterialHandoffProtocol.ReceiptStrideBytes);
        var request = AsyncGPUReadback.Request(_materialHandoff!.Receipts, bytes, 0);
        GpuCellDelta[] deltas;
        try { deltas = ReadDeltaWords(); }
        finally { request.WaitForCompletion(); }
        var materials = request.hasError ? _materialHandoff.ReadRows(count) : request.GetData<uint>().ToArray();
        return (deltas, materials);
    }

    private GpuCellDelta[] ReadDeltaWords()
    {
        ComputeBuffer.CopyCount(_deltas, _deltaCounter, 0);
        int capacity = _deltas.count;
        var (reported, prefix) = ReadDeltaBatch(capacity);
        int count = CheckedDeltaCount(reported, capacity);
        var words = count == 0 ? Array.Empty<GpuCellDelta>() : new GpuCellDelta[count];
        if (count > prefix.Length) _deltas.GetData(words, 0, 0, count);
        else if (count > 0) NativeArray<GpuCellDelta>.Copy(prefix, words, count);
        _logSink.StepInfo($"wildfire_timberborn_gpu_readback_counter tick={_step.CurrentTick} delta_count={count}");
        return words;
    }

    // A spreading fire can change over a thousand cells per step. Prefetch up
    // to 40 KiB alongside the count to avoid a second wait on those steps.
    // The counter still decides how many records to copy, including overflow.
    internal static int DeltaPrefixBytes(int capacity) => Math.Min(2048, capacity) * DeltaStrideBytes;

    // Finish both requests before decoding or swapping, even if the second fails.
    private (uint Count, NativeArray<GpuCellDelta> Prefix) ReadDeltaBatch(int capacity)
    {
        if (CanBatchReadbacks)
        {
            int bytes = DeltaPrefixBytes(capacity);
            var counter = AsyncGPUReadback.Request(_deltaCounter);
            AsyncGPUReadbackRequest rows;
            try
            {
                rows = AsyncGPUReadback.Request(_deltas, bytes, 0);
                rows.WaitForCompletion();
            }
            finally { counter.WaitForCompletion(); }
            if (!counter.hasError && !rows.hasError)
                return (counter.GetData<uint>()[0], rows.GetData<GpuCellDelta>());
        }

        // Unsupported devices and failed requests read the same buffers
        // synchronously while this step still owns them.
        var value = new uint[1];
        _deltaCounter.GetData(value);
        return (value[0], default);
    }

    internal static int CheckedDeltaCount(uint count, int capacity) =>
        count <= capacity ? (int)count : throw new InvalidOperationException(
            $"GPU delta counter returned {count}, but buffer capacity is {capacity}.");

    [StructLayout(LayoutKind.Sequential)]
    private struct GpuCellDelta
    {
        public uint Index;
        public uint OldCell;
        public uint NewCell;
        public uint TargetId;
        public uint SlotId;

        public readonly bool ChangesFire => ((OldCell ^ NewCell) & 0xffffu) != 0;
    }
}
