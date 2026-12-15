using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// One shared sprite, reused throughout the wash. Advance with Wet Fur so
// pausing or changing game speed keeps the suds in step with the shower.
internal sealed class BubbleCloud
{
    private readonly GameObject root;
    private readonly Sprite? ownedSprite;
    private readonly Transform[] bubbles = new Transform[21];
    internal static Sprite CreateSprite()
    {
        const int size = 96;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new Vector2(x + .5f, y + .5f) / (size / 2f) - Vector2.one;
            float radius = p.magnitude;
            float rim = Mathf.SmoothStep(0, 1, (radius - .78f) / .14f);
            float shine = Mathf.Clamp01((.21f - (p - new Vector2(-.36f, .48f)).magnitude) * 22);
            float sparkle = Mathf.Clamp01((.09f - (p - new Vector2(-.08f, .66f)).magnitude) * 30);
            Color shell = Color.Lerp(new Color(.46f, .93f, 1f), new Color(1f, .93f, .85f), (p.y + 1) / 2);
            Color color = Color.Lerp(shell, Color.white, shine + sparkle + .28f * rim);
            color.a = Mathf.Clamp01(.13f + .58f * rim + shine + sparkle) * Mathf.Clamp01((.99f - radius) * 20);
            pixels[y * size + x] = color;
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
    }

    internal BubbleCloud(string name, Sprite? sprite = null)
    {
        root = new GameObject(name) { hideFlags = HideFlags.DontSave };
        if (sprite is null) sprite = ownedSprite = CreateSprite();
        for (int i = 0; i < bubbles.Length; i++)
        {
            var bubble = new GameObject("Bubble") { hideFlags = HideFlags.DontSave };
            bubble.AddComponent<SpriteRenderer>().sprite = sprite;
            bubble.transform.SetParent(root.transform, false);
            bubbles[i] = bubble.transform;
        }
    }

    public void Show(Vector3 position, float progress, Quaternion facing)
    {
        root.SetActive(true);
        root.transform.position = position;
        for (int i = 0; i < bubbles.Length; i++)
        {
            float t = Mathf.Repeat(progress * 1.9f + i * .618f, 1);
            float angle = i * 2.4f + t * .75f;
            float radius = .22f + .12f * t;
            var bubble = bubbles[i];
            bubble.localPosition = new Vector3(Mathf.Sin(angle) * radius, .22f + t * .72f, Mathf.Cos(angle) * radius);
            bubble.rotation = facing;
            float diameter = .056f + .09f * Mathf.Repeat(i * .37f, 1);
            bubble.localScale = Vector3.one * diameter * Mathf.Clamp01(Mathf.Min(t, 1 - t) * 9);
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
        if (ownedSprite)
        {
            UnityEngine.Object.Destroy(ownedSprite!.texture);
            UnityEngine.Object.Destroy(ownedSprite);
        }
    }
}
