using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

internal enum BubbleSprite { Foam, Soap, Pop }

// Dense pink firefighting foam and translucent soap share a rim and highlights.
internal static class BubbleSprites
{
    internal static Sprite Create(BubbleSprite kind)
    {
        const int size = 96;
        bool soap = kind == BubbleSprite.Soap;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new Vector2(x + .5f, y + .5f) / (size / 2f) - Vector2.one;
            float radius = p.magnitude;
            if (kind == BubbleSprite.Pop)
            {
                // Leave a broken crown of bright droplets as the film ruptures.
                float angle = Mathf.Atan2(p.y, p.x);
                float arc = .76f + .065f * Mathf.Sin(3 * angle);
                float bead = Mathf.Cos(7 * angle + .55f * Mathf.Sin(4 * angle));
                float coverage = Mathf.Clamp01((bead - .53f) * 4) *
                    Mathf.Clamp01((.135f - Mathf.Abs(radius - arc)) * 24);
                pixels[y * size + x] = new Color(.87f, .98f, 1, coverage);
                continue;
            }
            float rim = Mathf.SmoothStep(0, 1, (radius - (soap ? .73f : .78f)) / .14f);
            float shine = Mathf.Clamp01(((soap ? .24f : .21f) - (p - new Vector2(-.36f, .48f)).magnitude) * 22);
            float sparkle = Mathf.Clamp01((.09f - (p - new Vector2(-.08f, .66f)).magnitude) * 30);
            Color shell = Color.Lerp(new Color(.46f, .93f, 1f), new Color(1f, .93f, .85f), (p.y + 1) / 2);
            if (!soap) shell = Color.Lerp(new Color(.93f, .22f, .46f), new Color(1, .74f, .83f), (p.y + 1) / 2);
            Color color = Color.Lerp(shell, Color.white, shine + sparkle + .28f * rim);
            float film = soap ? .24f + .68f * rim : .84f + .16f * rim;
            color.a = Mathf.Clamp01(film + shine + sparkle) * Mathf.Clamp01((.99f - radius) * 20);
            pixels[y * size + x] = color;
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
    }
}
