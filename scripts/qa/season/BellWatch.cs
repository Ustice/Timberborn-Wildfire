using System.IO;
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
    private long revision = -1;

    internal void Observe(FireBellPreparationFragment panel, long age, float dayProgress, float speed)
    {
        if (age > 100) return;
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
        if (++captures <= 6)
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"bell-{captures}.png"));
    }
}
