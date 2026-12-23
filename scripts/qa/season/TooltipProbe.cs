using System.IO;
using System.Reflection;
using Timberborn.TooltipSystem;
using UnityEngine.UIElements;

namespace Wildfire.Research;

internal static class TooltipProbe
{
    // A registered tooltip can still be hidden behind another element.
    internal static (bool Enabled, string Text) Hover(VisualElement row, ITooltipRegistrar tips)
    {
        if (row == null || row.worldBound.width <= 0)
            throw new InvalidDataException("Missing tooltip target");
        var target = row.panel?.Pick(row.worldBound.center);
        if (target == null || (target != row && !row.Contains(target)))
            throw new InvalidDataException("Tooltip target cannot receive a hover");

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var tooltip = tips.GetType().GetField("_tooltip", flags).GetValue(tips);
        using var enter = MouseEnterEvent.GetPooled();
        enter.target = row;
        row.SendEvent(enter);
        try
        {
            bool enabled = (bool)tooltip.GetType().GetField("_enabled", flags).GetValue(tooltip);
            if (!enabled) return (false, string.Empty);
            var content = (TooltipContent)tooltip.GetType().GetField("_tooltipContent", flags).GetValue(tooltip);
            return (true, content.BaseText);
        }
        finally
        {
            using var leave = MouseLeaveEvent.GetPooled();
            leave.target = row;
            row.SendEvent(leave);
        }
    }
}
