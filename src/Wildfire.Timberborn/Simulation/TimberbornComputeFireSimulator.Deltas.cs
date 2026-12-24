using System.Runtime.InteropServices;
using UnityEngine;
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
        var raw = ReadDeltaWords();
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

    private GpuCellDelta[] ReadDeltaWords()
    {
        uint[] counter = new uint[1];
        ComputeBuffer.CopyCount(_deltas, _deltaCounter, 0);
        _deltaCounter.GetData(counter);
        uint rawDeltaCount = counter[0];

        if (rawDeltaCount > _deltas.count)
        {
            throw new InvalidOperationException(
                $"GPU delta counter returned {rawDeltaCount}, but buffer capacity is {_deltas.count}.");
        }

        int deltaCount = checked((int)rawDeltaCount);
        _logSink.StepInfo($"wildfire_timberborn_gpu_readback_counter tick={_step.CurrentTick} delta_count={deltaCount}");
        if (deltaCount == 0) return Array.Empty<GpuCellDelta>();
        var words = new GpuCellDelta[deltaCount];
        _deltas.GetData(words, 0, 0, deltaCount);
        return words;
    }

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
