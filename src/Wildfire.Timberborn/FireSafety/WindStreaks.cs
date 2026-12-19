using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

// A map-wide wind direction, not a forecast of how air will move around
// each roof. Keep this independent of both the field texture and its clock.
internal sealed class WindStreaks : VisualElement
{
    private Vector2 _direction;
    private float _next, _strength, _phase;

    internal WindStreaks()
    {
        name = "WildfireWindStreaks";
        pickingMode = PickingMode.Ignore;
        style.position = Position.Absolute;
        style.left = style.top = style.right = style.bottom = 0;
        style.display = DisplayStyle.None;
        generateVisualContent += Draw;
    }

    internal void Hide()
    {
        style.display = DisplayStyle.None;
        _next = 0;
    }

    internal void Advance(FireSimWind wind)
    {
        float now = Time.unscaledTime;
        if (now < _next) return;
        var camera = Camera.main;
        var view = camera ? camera.transform.InverseTransformDirection(wind.DirectionX, 0, wind.DirectionY) : default;
        var direction = new Vector2(view.x, -view.y);
        if (wind.Strength <= 0 || direction.sqrMagnitude < .0001f)
        {
            Hide();
            _next = now + .2f;
            return;
        }
        _strength = Mathf.Clamp01(wind.Strength);
        _direction = direction.normalized;
        if (_next != 0) _phase = Mathf.Repeat(_phase + Mathf.Min(.15f, now - _next + .05f) * (.33f + _strength * .7f), 1);
        _next = now + .05f;
        style.display = DisplayStyle.Flex;
        MarkDirtyRepaint();
    }

    private void Draw(MeshGenerationContext context)
    {
        var size = contentRect.size;
        var pen = context.painter2D;
        pen.lineCap = LineCap.Round;
        var side = new Vector2(-_direction.y, _direction.x);
        for (int i = 1; i <= 25; i++)
        {
            float age = Mathf.Repeat(_phase + i * .618f, 1);
            float opacity = Mathf.Sin(Mathf.PI * age) * (.29f + .24f * _strength);
            var origin = new Vector2(size.x * Mathf.Repeat(i * .755f, 1), size.y * Mathf.Repeat(i * .57f, 1));
            var head = origin + _direction * (age - .5f) * 136;
            float length = 18 + 30 * _strength;
            for (int j = 0; j < 3; j++)
            {
                pen.strokeColor = new Color(1f, .90f, .63f, opacity * (1 - j * .31f));
                pen.lineWidth = 2.2f - j * .5f;
                pen.BeginPath();
                pen.MoveTo(Point(j));
                pen.LineTo(Point(j + 1));
                pen.Stroke();
            }
            Vector2 Point(int step) => head - _direction * (length * step / 3)
                + side * (2 * Mathf.Sin(4 * age + i - step * .65f));
        }
    }
}
