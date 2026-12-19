using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

internal enum BubbleSprite { Foam, Soap, Pop }

// The Warden spray uses a lighter film than the smaller shower bubbles.
internal sealed class BubbleCloud
{
    private readonly GameObject root;
    private readonly Sprite ownedSprite;
    private readonly Transform[] bubbles = new Transform[21];
    internal static Sprite CreateSprite(BubbleSprite kind)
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
            Color color = Color.Lerp(shell, Color.white, shine + sparkle + .28f * rim);
            float film = soap ? .24f + .68f * rim : .13f + .58f * rim;
            color.a = Mathf.Clamp01(film + shine + sparkle) * Mathf.Clamp01((.99f - radius) * 20);
            pixels[y * size + x] = color;
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
    }

    internal BubbleCloud(string name)
    {
        root = new GameObject(name) { hideFlags = HideFlags.DontSave };
        var sprite = ownedSprite = CreateSprite(BubbleSprite.Foam);
        for (int i = 0; i < bubbles.Length; i++)
        {
            var bubble = new GameObject("Bubble") { hideFlags = HideFlags.DontSave };
            bubble.AddComponent<SpriteRenderer>().sprite = sprite;
            bubble.transform.SetParent(root.transform, false);
            bubbles[i] = bubble.transform;
        }
    }

    // Stagger the shells across the impact. Each drifts out and pops at
    // its own height while the spray continues to land in the same place.
    internal void Impact(Vector3 position, float progress, Quaternion facing)
    {
        root.SetActive(true);
        root.transform.position = position;
        for (int i = 0; i < bubbles.Length; i++)
        {
            var bubble = bubbles[i];
            float t = Mathf.Clamp01((progress - i * .019f) * 1.65f);
            float angle = i * 2.4f;
            float radius = (.08f + .51f * Mathf.Repeat(i * .61f, 1)) * Mathf.Sqrt(t);
            float rise = .25f + .55f * Mathf.Repeat(i * .27f, 1);
            bubble.localPosition = new Vector3(Mathf.Sin(angle) * radius, .07f + rise * t, Mathf.Cos(angle) * radius);
            bubble.rotation = facing;
            float diameter = .18f + .24f * Mathf.Repeat(i * .37f, 1);
            bubble.localScale = Vector3.one * diameter * Mathf.Clamp01(Mathf.Min(t, 1 - t) * 6);
        }
    }

    public void Hide() => root.SetActive(false);

    public void Destroy()
    {
        UnityEngine.Object.Destroy(root);
        UnityEngine.Object.Destroy(ownedSprite.texture);
        UnityEngine.Object.Destroy(ownedSprite);
    }
}
