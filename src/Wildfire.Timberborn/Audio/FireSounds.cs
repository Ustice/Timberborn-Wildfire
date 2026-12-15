namespace Wildfire.Timberborn.Audio;

// Short original mono effects. Generate once when a world loads, never on a
// game tick or audio callback. Keep all randomness local to the sound design.
internal static class FireSounds
{
    internal const int Rate = 24000;

    // Independent periods keep the same loud snap from always coinciding
    // with the same swell. All three generators are pure managed work.
    internal static float[] Crackle()
    {
        var noise = new Random(312);
        var samples = new float[Rate * 7 + Rate / 3];
        float dark = 0, bright = 0, hiss = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float n = Noise(noise);
            dark += .11f * (n - dark);
            bright += .74f * (n - bright);
            hiss += .002f * (n - hiss);
            samples[i] = (bright - dark) * (.048f + .85f * Math.Abs(hiss));
        }

        // Small clusters of cooling embers, then occasional longer wood pops.
        for (int i = 0; i < samples.Length; i += noise.Next(480, 6900))
        {
            int count = noise.Next(1, 6);
            for (int j = 0; j < count; j++)
            {
                int offset = i + j * noise.Next(160, 810);
                float gain = .10f + .24f * Math.Abs(Noise(noise));
                Snap(samples, offset, noise, gain, noise.Next(50, 270));
            }
        }
        for (int i = 900; i < samples.Length; i += noise.Next(5600, 21000))
            Snap(samples, i, noise, .55f, noise.Next(450, 1250));
        return Loop(samples);
    }

    private static void Snap(float[] samples, int start, Random noise, float gain, int length)
    {
        float filter = 0, phase = 0;
        float pitch = 2 * MathF.PI / Rate * noise.Next(650, 3600);
        for (int i = 0; i < length && start + i < samples.Length; i++)
        {
            float t = (float)i / length;
            float envelope = gain * Math.Min(1f, i / 5f) * (1 - t) * (1 - t);
            filter += .83f * (Noise(noise) - filter);
            phase += pitch * (1 - .45f * t);
            samples[start + i] += envelope * (filter + .36f * MathF.Sin(phase));
        }
    }

    internal static float[] Roar()
    {
        var noise = new Random(927);
        var samples = new float[Rate * 9];
        float body = 0, bass = 0, rumble = 0, surge = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float n = Noise(noise);
            body += .13f * (n - body);
            bass += .064f * (body - bass);
            rumble += .015f * (bass - rumble);
            surge += .0008f * (Noise(noise) - surge);
            samples[i] = (bass - rumble) * Math.Clamp(1.32f + 26f * surge, .65f, 2f);
        }
        return Loop(samples);
    }

    internal static float[] Gust()
    {
        var noise = new Random(134);
        var samples = new float[Rate * 12];
        float air = 0, high = 0, low = 0, swell = 0, target = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            // Roll off the highs as the gust passes. The simulation's wind
            // sets the overall gain, including silence on a calm day.
            if (i % (Rate / 2) == 0) target = Math.Abs(Noise(noise));
            swell += .00014f * (target - swell);
            air += (.16f + .36f * swell) * (Noise(noise) - air);
            high += .33f * (air - high);
            low += .095f * (high - low);
            samples[i] = (high - low) * (.14f + 1.05f * swell * swell);
        }
        return Loop(samples);
    }

    private static float[] Loop(float[] samples)
    {
        const int overlap = Rate / 6;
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
