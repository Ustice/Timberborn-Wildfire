using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

// Match FireSim.compute's WriteVisualField on the first frame of a save
// and when sampling a settled cell for a resident.
internal static class TimberbornVisualFieldProjection
{
    internal static Vector4[] Restore(uint[] cells, uint[] transport, FireSimParameters parameters)
    {
        var fields = new Vector4[cells.Length];
        for (int i = 0; i < fields.Length; i++)
        {
            var cell = (ushort)(cells[i] & 0xffffu);
            var air = i < transport.Length
                ? WildfireTransportFieldState.Unpack(transport[i])
                : WildfireTransportFieldState.Empty;
            fields[i] = Project(cell, air, parameters);
        }
        return fields;
    }

    internal static Vector4 Project(
        ushort cell,
        WildfireTransportFieldState atmospheric,
        FireSimParameters parameters)
    {
        float fuel = PackedCell.Fuel(cell) / 15f;
        float heat = PackedCell.Heat(cell) / 15f;
        bool terrain = PackedCell.Terrain(cell) == 1;
        bool burning = PackedCell.BurningLevel(cell) > 0;
        bool ashCandidate = terrain && PackedCell.Fuel(cell) <= 2 && PackedCell.Heat(cell) > 0;

        float fire = burning
            ? Saturate(parameters.VisualFireBaseIntensity + (heat * parameters.VisualFireHeatWeight))
            : 0f;
        float smoke = atmospheric.Smoke / 7f;
        float ash = atmospheric.Ash / 7f;
        // BuildVisualSample includes hot fuel in visibility even when the
        // transported smoke channel has already moved to another cell.
        float localSmoke = terrain && fuel > 0f && heat > 0f
            ? Saturate(parameters.VisualSmokeBaseIntensity + (heat * parameters.VisualSmokeHeatWeight))
            : 0f;
        float cellAsh = ashCandidate
            ? Saturate(parameters.AshPresentationBaseIntensity + ((1f - fuel) * parameters.AshPresentationFuelWeight) + (heat * parameters.AshPresentationHeatWeight))
            : 0f;
        float cellVisibility = MathF.Max(
            heat * parameters.VisualVisibilityHeatWeight,
            MathF.Max(fire, MathF.Max(localSmoke * parameters.VisualVisibilitySmokeWeight,
                cellAsh * parameters.AshPresentationVisibilityWeight)));
        float visibility = MathF.Max(
            cellVisibility,
            MathF.Max(smoke * parameters.VisualVisibilitySmokeWeight, ash * parameters.AshPresentationVisibilityWeight));

        return new Vector4(fire, smoke, ash, visibility);
    }

    private static float Saturate(float value)
    {
        return Math.Clamp(value, 0f, 1f);
    }
}
