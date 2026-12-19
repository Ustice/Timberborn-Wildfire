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
        var random = new Random(312);
        var samples = new float[Rate * 11 + Rate / 3];
        float flicker = 0, warmth = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            flicker += .31f * (Noise(random) - flicker);
            warmth += .047f * (flicker - warmth);
            samples[i] = .05f * flicker + .1f * warmth;
        }
        // Small dry fractures overlap in quick, uneven runs. Each fracture
        // excites a much shorter, brighter edge than its woody tail.
        for (int i = 0; i < samples.Length; i += random.Next(270, 3400))
        {
            int count = random.Next(3, 22);
            float energy = .061f + .29f * MathF.Pow((float)random.NextDouble(), 2);
            int cursor = i;
            for (int j = 0; j < count; j++)
            {
                Fracture(samples, cursor, random, energy * (.35f + Math.Abs(Noise(random))), random.Next(58, 330));
                cursor += random.Next(12, 490);
            }
        }
        return Loop(samples);
    }

    private static void Fracture(float[] samples, int start, Random random, float gain, int length)
    {
        float edge = 0, body = 0;
        float cutoff = .35f + .39f * Math.Abs(Noise(random));
        for (int i = 0; i < length && start + i < samples.Length; i++)
        {
            float tail = 1 - (float)i / length;
            edge += cutoff * (Noise(random) - edge);
            body += .21f * (edge - body);
            samples[start + i] += gain * tail * tail * (1.34f * body + tail * (edge - body));
        }
    }

    internal static float[] Roar()
    {
        var random = new Random(927);
        var samples = new float[Rate * 14];
        // Turbulent low end with a changing, much faster flutter over it.
        float a = 0, b = 0, bass = 0, rumble = 0, flutter = 0, eddy = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float n = Noise(random);
            a += .038f * (n - a);
            b += .032f * (a - b);
            bass += .029f * (b - bass);
            rumble += .012f * (bass - rumble);
            flutter += .004f * (Noise(random) - flutter);
            eddy += .00033f * (Noise(random) - eddy);
            float gain = Math.Clamp(2.4f + 52 * eddy + 13 * flutter, 1, 4);
            samples[i] = gain * (bass - rumble + .055f * (a - b));
        }
        return Loop(samples);
    }

    internal static float[] Gust()
    {
        var random = new Random(134);
        var samples = new float[Rate * 17];
        // Wind feeds short flare-ups, each with its own trailing sparks.
        for (int start = 0; start < samples.Length; start += random.Next(Rate / 4, Rate * 2))
        {
            int length = random.Next(Rate / 3, Rate * 2);
            float gain = .4f + .5f * Math.Abs(Noise(random));
            float high = 0, mid = 0, low = 0;
            int next = 0;
            for (int i = 0; i < length && start + i < samples.Length; i++)
            {
                float age = (float)i / length;
                float envelope = gain * Math.Min(age * 14, 1) * (1 - age);
                high += .67f * (Noise(random) - high);
                mid += .08f * (high - mid);
                low += .043f * (mid - low);
                samples[start + i] += envelope * (.075f * (high - mid) + 1.5f * low);
                if (i < next) continue;
                Fracture(samples, start + i, random, .36f * envelope, random.Next(54, 340));
                next = i + random.Next(30, 360);
            }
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
