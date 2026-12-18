namespace Wildfire.Timberborn.FireBell;

// Workers can occupy the exact same point. Keep the pails in screen order
// and split the displacement between the two sides of each group.
internal readonly record struct BucketPinLayout(float X, float Y, bool Full)
{
    internal const float HalfWidth = 16;
    internal const float Spacing = 37;

    internal static bool TrySpread(Span<BucketPinLayout> pins, Span<float> centers, float width)
    {
        // At most one brigade. No sorting or scratch storage for a lone worker.
        if (pins.Length == 0) return true;
        // The overlay can report zero or NaN during its first layout.
        if (!(width >= 2 * HalfWidth + (pins.Length - 1) * Spacing)) return false;
        if (pins.Length == 1)
        {
            centers[0] = Math.Clamp(pins[0].X, HalfWidth, width - HalfWidth);
            return true;
        }
        for (int i = 0; i < pins.Length; i++)
        {
            var pin = pins[i];
            int j = i;
            while (j > 0 && pins[j - 1].X > pin.X)
            {
                pins[j] = pins[j - 1];
                j--;
            }
            pins[j] = pin;
        }

        // Track the group's outer limits alongside the centered layout.
        // Clipping each center separately would stack pins at the edge.
        Span<float> left = stackalloc float[pins.Length];
        Span<float> minimum = stackalloc float[pins.Length];
        Span<float> maximum = stackalloc float[pins.Length];
        for (int i = 0; i < pins.Length; i++)
        {
            minimum[i] = HalfWidth;
            centers[i] = pins[i].X;
            for (int j = 0; j < i; j++)
            {
                float gap = Gap(pins[i], pins[j]);
                if (gap == 0) continue;
                centers[i] = Math.Max(centers[i], centers[j] + gap);
                minimum[i] = Math.Max(minimum[i], minimum[j] + gap);
            }
        }
        for (int i = pins.Length - 1; i >= 0; i--)
        {
            maximum[i] = width - HalfWidth;
            left[i] = pins[i].X;
            for (int j = i + 1; j < pins.Length; j++)
            {
                float gap = Gap(pins[i], pins[j]);
                if (gap == 0) continue;
                left[i] = Math.Min(left[i], left[j] - gap);
                maximum[i] = Math.Min(maximum[i], maximum[j] - gap);
            }
            // Center the group on the workers when both sides have room.
            centers[i] = Math.Clamp((centers[i] + left[i]) / 2, minimum[i], maximum[i]);
        }
        return true;
    }

    private static float Gap(BucketPinLayout a, BucketPinLayout b)
    {
        float dy = a.Y - b.Y;
        return MathF.Sqrt(Math.Max(0, Spacing * Spacing - dy * dy));
    }
}
