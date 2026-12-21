using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

// The camera may stop short at a map edge. Outline the actual cell that
// blocked the walk, including a head-height hazard over a clear path.
internal sealed class ApproachOutline : VisualElement
{
    private Vector3 _target;
    private float _until;

    internal ApproachOutline()
    {
        name = "WildfireBlockedTile";
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.top = style.bottom = style.left = style.right = 0;
        generateVisualContent += Draw;
    }

    internal void Focus(WildfireCamera camera, Vector3 target)
    {
        _target = target;
        _until = Time.unscaledTime + 5;
        camera.AddMapMarker(this);
        camera.Focus(target);
        Track(camera);
    }

    internal void Track(WildfireCamera camera)
    {
        if (parent == null) return;
        if (Time.unscaledTime >= _until || !camera.IsVisible(_target)) RemoveFromHierarchy();
        else MarkDirtyRepaint();
    }

    private void Draw(MeshGenerationContext context)
    {
        var camera = Camera.main;
        if (!camera) return;
        var size = contentRect.size;
        Span<Vector2> corners = stackalloc Vector2[4];
        for (int i = 0; i < 4; ++i)
        {
            var offset = new Vector3(i < 2 ? -.5f : .5f, .05f, i is 0 or 3 ? -.5f : .5f);
            var point = camera.WorldToViewportPoint(_target + offset);
            if (point.z < camera.nearClipPlane) return;
            corners[i] = new Vector2(size.x * point.x, size.y * (1 - point.y));
        }

        var pen = context.painter2D;
        pen.lineJoin = LineJoin.Round;
        pen.BeginPath();
        pen.MoveTo(corners[0]);
        for (int i = 1; i < corners.Length; ++i) pen.LineTo(corners[i]);
        pen.ClosePath();
        pen.strokeColor = new Color32(49, 25, 18, 245);
        pen.lineWidth = 5;
        pen.Stroke();
        pen.strokeColor = new Color32(255, 220, 118, 255);
        pen.lineWidth = 2.5f;
        pen.Stroke();
    }
}
