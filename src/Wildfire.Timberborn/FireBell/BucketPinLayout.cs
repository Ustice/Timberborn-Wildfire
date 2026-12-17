namespace Wildfire.Timberborn.FireBell;

// Workers can occupy the exact same point. Keep the pails in screen order
// and split the displacement between the two sides of each group.
internal readonly record struct BucketPinLayout(float X, float Y, bool Full)
{
    internal const float Spacing = 37;

    internal static void Spread(Span<BucketPinLayout> pins, Span<float> centers)
    {
        // At most one brigade. No sorting or scratch storage for a lone worker.
        if (pins.Length == 0) return;
        if (pins.Length == 1) { centers[0] = pins[0].X; return; }
        Span<float> left = stackalloc float[pins.Length];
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

        // Both passes keep every pair far enough apart. Average their
        // results so a runner on either side moves the same distance.
        for (int i = 0; i < pins.Length; i++)
        {
            centers[i] = pins[i].X;
            for (int j = 0; j < i; j++)
            {
                float gap = Gap(pins[i], pins[j]);
                if (gap > 0) centers[i] = Math.Max(centers[i], centers[j] + gap);
            }
        }
        for (int i = pins.Length - 1; i >= 0; i--)
        {
            left[i] = pins[i].X;
            for (int j = i + 1; j < pins.Length; j++)
            {
                float gap = Gap(pins[i], pins[j]);
                if (gap > 0) left[i] = Math.Min(left[i], left[j] - gap);
            }
            centers[i] = (centers[i] + left[i]) / 2;
        }
    }

    private static float Gap(BucketPinLayout a, BucketPinLayout b)
    {
        float dy = a.Y - b.Y;
        return MathF.Sqrt(Math.Max(0, Spacing * Spacing - dy * dy));
    }
}
