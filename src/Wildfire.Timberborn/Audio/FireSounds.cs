namespace Wildfire.Timberborn.Audio;

// Short original mono effects. Generate once when a world loads, never on a
// game tick or audio callback. Keep all randomness local to the sound design.
internal static class FireSounds
{
    internal const int Rate = 24000;

    internal static float[] Grove()
    {
        var noise = new Random(312);
        var samples = new float[Rate * 6];
        float low = 0, air = 0, ember = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double angle = i * (2 * Math.PI / samples.Length);
            float n = Noise(noise);
            low += .052f * (n - low);
            air += .34f * (n - air);
            float gust = .76f + .15f * (float)Math.Sin(3 * angle) + .09f * (float)Math.Sin(7 * angle);
            if (noise.Next(1250) == 0) ember = .1f + .25f * Math.Abs(n);
            samples[i] = (low * 1.32f + air * .089f) * gust + n * ember;
            ember *= .972f;
        }
        // A short equal-power splice into the start of the next cycle.
        const int overlap = Rate / 12;
        int length = samples.Length - overlap;
        for (int i = 0; i < overlap; i++)
        {
            double phase = Math.PI * .5 * i / overlap;
            samples[i] = (float)(Math.Sin(phase) * samples[i] + Math.Cos(phase) * samples[length + i]);
        }
        Array.Resize(ref samples, length);
        return samples;
    }

    internal static float[] Spray()
    {
        var source = new Random(435);
        var samples = new float[Rate * 3 / 4];
        float jet = 0, impact = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / samples.Length;
            float n = Noise(source);
            jet += .58f * (n - jet);
            impact += .115f * (n - impact);
            float hiss = (n - jet) * .36f * Math.Max(0, 1 - 1.5f * t);
            float splash = impact * .94f * Math.Clamp((t - .22f) * 9, 0, 1);
            samples[i] = (hiss + splash) * Math.Min(t * 60, 1) * Math.Min(1, (1 - t) * 2.5f);
        }
        return samples;
    }

    internal static float[] Cough()
    {
        var source = new Random(728);
        var samples = new float[Rate * 3 / 5];
        Pulse(0, .20f, 309, 1);
        Pulse(.265f, .26f, 264, .65f);
        return samples;

        void Pulse(float start, float length, float pitch, float gain)
        {
            float phase = 0, breath = 0;
            for (int i = 0; i < (int)(length * Rate); i++)
            {
                float t = i / (length * Rate);
                float n = Noise(source);
                breath += .42f * (n - breath);
                phase += 2 * MathF.PI * pitch * (1.33f - .63f * t + .12f * n) / Rate;
                float throat = MathF.Sin(phase) + .45f * MathF.Sin(2 * phase) + .35f * MathF.Sin(4 * phase);
                float envelope = Math.Min(1, t * 28) * (1 - t) * (1 - t);
                samples[(int)(start * Rate) + i] = gain * envelope * (.64f * breath + .19f * throat);
            }
        }
    }

    private static float Noise(Random source) => (float)(2 * source.NextDouble() - 1);
}
