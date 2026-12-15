using System;
using UnityEngine;

namespace Wildfire.UnityBatchmode
{
    // Independent check of the GPU protocol. Reconstruct from the original
    // upload and ordered records alone, then read all five planes for comparison.
    internal sealed class ChangedFieldReplay
    {
        private readonly uint[] cells, air, companions, targets, slots;

        internal ChangedFieldReplay(ComputeBuffer fire, ComputeBuffer atmosphere,
            ComputeBuffer materials, MaterialHandoffFixtureBuffers owners)
        {
            cells = Read(fire);
            air = Read(atmosphere);
            companions = Read(materials);
            targets = owners.ReadTargets();
            slots = owners.ReadSlots();
        }

        internal void Verify(int tick, CellDeltaGpu[] records, uint[] header, uint[] receipts,
            ComputeBuffer fire, ComputeBuffer atmosphere, ComputeBuffer materials,
            MaterialHandoffFixtureBuffers owners)
        {
            bool pending = header.Length != 0;
            foreach (var record in records)
            {
                if (record.Index == uint.MaxValue)
                {
                    if (!pending || record.TargetId != header[0] || (record.OldCell | record.NewCell | record.SlotId) != 0)
                        throw new InvalidOperationException("Invalid transfer marker at tick " + tick);
                    pending = false;
                    if (header[1] == 1) Transfer(receipts);
                    continue;
                }
                int i = checked((int)record.Index);
                if (targets[i] != record.TargetId || slots[i] != record.SlotId ||
                    (cells[i] | (air[i] << 16)) != record.OldCell || record.OldCell == record.NewCell)
                    throw new InvalidOperationException($"Invalid change at tick {tick}, cell {i}");
                cells[i] = record.NewCell & 0xffffu;
                air[i] = record.NewCell >> 16;
            }
            if (pending) throw new InvalidOperationException("Missing transfer marker at tick " + tick);
            Check(tick, "fire", cells, Read(fire));
            Check(tick, "air", air, Read(atmosphere));
            Check(tick, "companion", companions, Read(materials));
            Check(tick, "target", targets, owners.ReadTargets());
            Check(tick, "slot", slots, owners.ReadSlots());
            Debug.Log("wildfire_shader_replay_verified tick=" + tick);
        }

        private void Transfer(uint[] receipts)
        {
            for (int offset = 0; offset < receipts.Length; offset += 10)
            {
                int i = checked((int)receipts[offset]);
                if (targets[i] != receipts[offset + 1] || slots[i] != receipts[offset + 2] ||
                    cells[i] != receipts[offset + 3] || companions[i] != receipts[offset + 4])
                    throw new InvalidOperationException("Stale material record at " + i);
                targets[i] = receipts[offset + 5];
                slots[i] = receipts[offset + 6];
                cells[i] = receipts[offset + 7];
                companions[i] = receipts[offset + 8];
            }
        }

        private static uint[] Read(ComputeBuffer buffer)
        {
            var words = new uint[buffer.count];
            buffer.GetData(words);
            return words;
        }

        private static void Check(int tick, string plane, uint[] expected, uint[] actual)
        {
            for (int i = 0; i < expected.Length; i++)
                if (expected[i] != actual[i])
                    throw new InvalidOperationException($"Replay differs at tick {tick}, {plane}[{i}] {expected[i]} vs {actual[i]}");
        }
    }
}
