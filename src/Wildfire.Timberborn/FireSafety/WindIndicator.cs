using Timberborn.Localization;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Timberborn.FireSafety;

// UI Toolkit uses downward-positive Y. The burn preview describes the same
// camera-relative octant in upward-positive view space.
internal sealed class WindIndicator : VisualElement
{
    private readonly Label _label = FirePanel.Text();
    private readonly VisualElement _arrow = new() { pickingMode = PickingMode.Ignore };
    private BurnWind? _last;

    internal WindIndicator()
    {
        name = "WildfireWind";
        pickingMode = _label.pickingMode = PickingMode.Ignore;
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
        style.justifyContent = Justify.Center;
        style.marginTop = 3;
        _arrow.style.width = _arrow.style.height = 22;
        _arrow.style.marginRight = 5;
        _arrow.generateVisualContent += DrawArrow;
        Add(_arrow);
        Add(_label);
    }

    internal void Present(BurnWind wind, ILoc loc)
    {
        if (_last == wind) return;
        _last = wind;
        _label.text = wind.Percent == 0 ? loc.T("Wildfire.Burn.NoWind") : loc.T("Wildfire.Burn.Wind", wind.Percent);
        _arrow.style.display = wind.Octant.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
        if (wind.Octant is int octant)
            _arrow.style.rotate = new Rotate(new Angle(-45f * octant, AngleUnit.Degree));
    }

    private static void DrawArrow(MeshGenerationContext context)
    {
        var pen = context.painter2D;
        pen.strokeColor = new Color32(237, 194, 111, 255);
        pen.lineWidth = 2.5f;
        pen.lineCap = LineCap.Round;
        pen.lineJoin = LineJoin.Round;
        pen.BeginPath();
        pen.MoveTo(new Vector2(2, 11));
        pen.LineTo(new Vector2(20, 11));
        pen.MoveTo(new Vector2(13, 5));
        pen.LineTo(new Vector2(20, 11));
        pen.LineTo(new Vector2(13, 17));
        pen.Stroke();
    }
}
