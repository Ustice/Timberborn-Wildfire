using System.IO;
using Timberborn.WaterSystem;
using Wildfire.Timberborn.FireSafety;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Research;

// Observe the actual selected panel before a volunteer leaves and through the first pours.
internal sealed class BellWatch
{
    private static readonly FieldInfo Status = typeof(FireBellPreparationFragment)
        .GetField("_status", BindingFlags.NonPublic | BindingFlags.Instance);
    private string previous;
    private int captures;
    private bool capturedReturn;
    private long revision = -1;

    internal static void CheckBank(FireBellMobilization response, IThreadSafeWaterMap water, FireSafetyField field, Vector3Int input)
    {
        var shore = typeof(FireBellMobilization).GetField("_shore", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(response);
        var safe = shore.GetType().GetMethod("IsSafeAccess", BindingFlags.Instance | BindingFlags.NonPublic);
        int banks = 0;
        foreach (var offset in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
        {
            var point = new Vector3(input.x + .5f, input.z + 1, input.y + .5f) + offset;
            if ((bool)safe.Invoke(shore, new object[] { input, point }) && field.SafePosition(point)) banks++;
        }
        float depth = water.CellIsUnderwater(input) ? water.WaterDepth(input) : 0;
        Debug.Log(System.FormattableString.Invariant($"BELL_BANK depth={depth:R} banks={banks}"));
    }

    internal void Observe(FireBellPreparationFragment panel, long age, float dayProgress, float speed)
    {
        if (age < 0 || age > 100) return;
        int update = Mathf.RoundToInt(dayProgress * 768);
        if (revision != age)
        {
            Debug.Log($"BELL_CLOCK age={age} update={update} speed={speed}");
            revision = age;
        }
        if (Status.GetValue(panel) is not Label { panel: not null } label || string.IsNullOrEmpty(label.text)) return;
        string message = label.text.Replace("\n", " / ");
        if (message == previous) return;
        previous = message;
        Debug.Log($"BELL_PANEL age={age} update={update} text={message}");
        if (!capturedReturn && (message.Contains(" with water)") || message.Contains("returning with water") || message.Contains("unused water back") || message.Contains("Returning unused water.")))
        {
            capturedReturn = true;
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "unused-water.png"));
            return;
        }
        if (FrameWatch.SeasonViews && ++captures <= 6)
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"bell-{captures}.png"));
    }
}
