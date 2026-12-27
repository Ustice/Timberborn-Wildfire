using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// Smoke and steam use the same billboard shader. Keep its material inputs,
// draw size and smoothing rates together so initialization and live fades agree.
internal static class FireEffectTuning
{
    private const int PuffsPerCell = 8;
    internal const uint CloudVerticesPerCell = 6 * PuffsPerCell;

    private const float SmokeRadius = 1.38f;
    private const float SmokeHeightOffset = 3.55f;
    private const float SmokeMaxOpacity = 0.74f;
    private const float SteamColorRed = 0.92f;
    private const float SteamColorGreen = 0.98f;
    private const float SteamColorBlue = 1.0f;
    private const float SteamRadius = 1.18f;
    private const float SteamHeightOffset = 0.08f;
    private const float SteamMaxHeight = 2.85f;
    private const float SteamMaxOpacity = 0.72f;

    private const float FireUpSpeed = 4f;
    internal const float FireDownSpeed = 2f;
    private const float SmokeUpSpeed = 2.8f;
    private const float SmokeDownSpeed = 0.72f;
    private const float SteamUpSpeed = 3.10f;
    private const float SteamDownSpeed = 0.70f;

    internal static float SlowestDecay => Math.Min(FireDownSpeed, Math.Min(SmokeDownSpeed, SteamDownSpeed));

    internal static float SmokeOpacity(float scale) => Math.Clamp(SmokeMaxOpacity * scale, 0f, 1f);
    internal static float SteamOpacity(float scale) => Math.Clamp(SteamMaxOpacity * scale, 0f, 1f);

    internal static void BindSmoke(float scale, Action<string, float> setFloat, Action<string, Color> setColor)
    {
        setColor("_BaseColor", new Color(.34f, .35f, .34f));
        setColor("_ContamColor", new Color(.35f, .05f, .10f));
        setFloat("_Radius", SmokeRadius);
        setFloat("_HeightOffset", SmokeHeightOffset);
        setFloat("_MaxOpacity", SmokeOpacity(scale));
        setFloat("_IsSteam", 0f);
        setFloat("_PuffsPerCell", PuffsPerCell);
    }

    internal static void BindSteam(float scale, Action<string, float> setFloat, Action<string, Color> setColor)
    {
        setColor("_BaseColor", new Color(SteamColorRed, SteamColorGreen, SteamColorBlue));
        setFloat("_Radius", SteamRadius);
        setFloat("_HeightOffset", SteamHeightOffset);
        setFloat("_MaxSteamHeight", SteamMaxHeight);
        setFloat("_MaxOpacity", SteamOpacity(scale));
        setFloat("_IsSteam", 1f);
        setFloat("_PuffsPerCell", PuffsPerCell);
    }

    internal static void BindSmoothing(Action<string, float> setFloat)
    {
        setFloat("_FireUpSpeed", FireUpSpeed);
        setFloat("_FireDownSpeed", FireDownSpeed);
        setFloat("_SmokeUpSpeed", SmokeUpSpeed);
        setFloat("_SmokeDownSpeed", SmokeDownSpeed);
        setFloat("_SteamUpSpeed", SteamUpSpeed);
        setFloat("_SteamDownSpeed", SteamDownSpeed);
    }

    internal static void Log(ITimberbornFireLogSink log)
    {
        log.Info(
            "wildfire_timberborn_gpu_indirect_renderer_smoke_tuning " +
            $"puffs_per_cell={PuffsPerCell} " +
            $"radius={SmokeRadius:F2} " +
            $"height_offset={SmokeHeightOffset:F2} " +
            $"max_opacity={SmokeMaxOpacity:F2} " +
            $"up_speed={SmokeUpSpeed:F2} " +
            $"down_speed={SmokeDownSpeed:F2}");
        log.Info(
            "wildfire_timberborn_gpu_indirect_renderer_steam_tuning " +
            "field_source=atmospheric_fields clean=true contaminated=false " +
            $"puffs_per_cell={PuffsPerCell} " +
            $"base_color={SteamColorRed:F2},{SteamColorGreen:F2},{SteamColorBlue:F2} " +
            $"radius={SteamRadius:F2} " +
            $"height_offset={SteamHeightOffset:F2} " +
            $"max_height={SteamMaxHeight:F2} " +
            $"max_opacity={SteamMaxOpacity:F2} " +
            $"up_speed={SteamUpSpeed:F2} " +
            $"down_speed={SteamDownSpeed:F2}");
    }
}
