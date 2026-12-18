using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireBell;

internal sealed class BucketPin : VisualElement
{
    private bool _full;
    private int _tip;
    private static readonly Color Gold = new Color32(255, 210, 114, 255);
    private static readonly Color Water = new Color32(94, 221, 251, 255);

    internal BucketPin()
    {
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.top = style.left = 0;
        style.width = 2 * BucketPinLayout.HalfWidth;
        style.height = 38;
        usageHints = UsageHints.DynamicTransform;
        generateVisualContent += Draw;
        name = "WildfireBucketEmpty";
    }

    internal void Place(BucketPinLayout point, float center)
    {
        style.translate = new Translate(center - BucketPinLayout.HalfWidth, point.Y - 40, 0);
        int tip = Math.Clamp((int)Math.Round(point.X - center), -14, 14);
        if (_full == point.Full && _tip == tip) return;
        _tip = tip;
        _full = point.Full;
        name = _full ? "WildfireBucketFull" : "WildfireBucketEmpty";
        MarkDirtyRepaint();
    }

    private void Draw(MeshGenerationContext context)
    {
        var pen = context.painter2D;
        pen.lineCap = LineCap.Round;
        pen.lineJoin = LineJoin.Round;
        pen.lineWidth = 2;
        pen.strokeColor = _full ? Water : Gold;
        pen.fillColor = new Color32(28, 39, 35, 255);
        pen.BeginPath();
        pen.MoveTo(new(11, 30));
        pen.BezierCurveTo(new(-5, 24), new(-1, 1), new(16, 1));
        pen.BezierCurveTo(new(33, 1), new(37, 24), new(21, 30));
        pen.LineTo(new(16 + _tip, 36));
        pen.ClosePath();
        pen.Fill();
        pen.Stroke();

        // The brim and handle stay gold. Fill the entire pail so a loaded
        // bucket is distinguishable by silhouette even without color.
        pen.strokeColor = Gold;
        pen.BeginPath();
        pen.MoveTo(new(9, 14));
        pen.BezierCurveTo(new(9, 4), new(23, 4), new(23, 14));
        pen.MoveTo(new(7, 14));
        pen.LineTo(new(25, 14));
        pen.Stroke();
        pen.BeginPath();
        pen.MoveTo(new(8, 14));
        pen.LineTo(new(10, 25));
        pen.LineTo(new(22, 25));
        pen.LineTo(new(24, 14));
        if (_full)
        {
            pen.fillColor = Water;
            pen.Fill();
        }
        pen.Stroke();
    }
}
