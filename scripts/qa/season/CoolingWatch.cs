using System.Collections.Generic;
using System.IO;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Private Waterfalls replay. Sample the settled gameplay view at every dispatch,
// even when several finish in one frame. Never request a save during dispatch.
internal sealed class CoolingWatch(FireSafetyField field)
{
    private readonly List<(uint Tick, int Index, ushort Cell, uint Air)> rows = new();

    internal void Observe(uint tick)
    {
        var data = IncidentWatch.ReadField(field);
        var cells = data.Cells;
        var air = data.TransportFields;
        rows.Add((tick, -1, 0, 0)); // Preserve empty steps too.
        for (int i = 0, count = cells.Count; i < count; i++)
        {
            ushort cell = cells[i];
            uint transport = air[i];
            // Flame, heat, smoke or ash anywhere on the map.
            if ((cell & 0xe0f0) != 0 || (transport & 0xe38) != 0)
                rows.Add((tick, i, cell, transport));
        }
    }

    internal void Finish()
    {
        using var file = new BinaryWriter(File.Open(Path.Combine(GroveDrill.Directory, "cooling.bin"), FileMode.CreateNew));
        foreach (var row in rows)
        {
            file.Write(row.Tick);
            file.Write(row.Index);
            file.Write(row.Cell);
            file.Write(row.Air);
        }
    }
}
