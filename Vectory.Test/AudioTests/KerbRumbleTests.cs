using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Sonido de los pianos (spec docs/circuito-suelo-pianos-barrera.md, 15.2; pruebas unitarias 20–27)
public class KerbRumbleTests
{
    private const double Sr = 48000;
    private const int Block = 256;
    private static readonly KerbRumbleSettings S = new();

    private static double Rms(float[] x, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++)
            sum += x[i] * (double)x[i];
        return Math.Sqrt(sum / Math.Max(1, to - from));
    }

    // Seconds de voz en bloques de 256, con hit fijo; devuelve el búfer mono
    private static float[] Run(KerbRumbleVoice voice, double vKmh, double hit, double seconds, double volume = 1, double fac = 1,
        double top = 396)
    {
        int n = (int)(Sr * seconds) / Block * Block;
        var out1 = new float[n];
        var tmp = new float[Block];
        for (int k = 0; k < n; k += Block)
        {
            voice.Update(vKmh, top, hit, fac, volume, 0, S);
            voice.Mix(tmp, 0, Block);
            Array.Copy(tmp, 0, out1, k, Block);
        }
        return out1;
    }

    // ---- 20. Ritmo ----

    [Fact]
    public void Rhythm_one_hit_per_2_5_m_plate()
    {
        var voice = new KerbRumbleVoice(Sr, 7);
        Run(voice, 300, 1, 3);
        Assert.InRange(voice.Plates, 3 * 33.33 - 1, 3 * 33.33 + 1);

        var faster = new KerbRumbleVoice(Sr, 7);
        Run(faster, 300, 1, 3, fac: 1.1);
        double expected = 110;   // 3 s × 36,7 golpes por segundo
        Assert.InRange(faster.Plates, expected - 1, expected + 1);
        Assert.Equal(33.333, KerbRumbleVoice.PlateRate(300, 1), 2);
        Assert.Equal(44, KerbRumbleVoice.PlateRate(396, 1), 0);
    }

    // ---- 21. Silencio ----

    [Fact]
    public void Silent_without_hit_and_below_20_kmh()
    {
        var voice = new KerbRumbleVoice(Sr, 7);
        float[] quiet = Run(voice, 300, 0, 1);
        Assert.Equal(0, Rms(quiet, 0, quiet.Length));
        Assert.False(voice.Active);
        Assert.Equal(0, voice.Plates);   // no se calcula

        float[] slow = Run(new KerbRumbleVoice(Sr, 7), 19, 1, 1);
        Assert.Equal(0, Rms(slow, 0, slow.Length));
    }

    // ---- 22. Pico ----

    [Theory]
    [InlineData(150)]
    [InlineData(300)]
    [InlineData(496)]
    public void Peak_stays_below_2_and_finite(double vKmh)
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            float[] full = Run(new KerbRumbleVoice(Sr, seed), vKmh, 1, 2);
            float[] chase = Run(new KerbRumbleVoice(Sr, seed), vKmh, 1, 2, volume: 0.45);
            double peak = 0, peakChase = 0;
            for (int i = 0; i < full.Length; i++)
            {
                Assert.False(float.IsNaN(full[i]));
                peak = Math.Max(peak, Math.Abs(full[i]));
                peakChase = Math.Max(peakChase, Math.Abs(chase[i]));
            }
            Assert.True(peak < 2.0, $"{vKmh} km/h, seed {seed}: {peak}");
            Assert.True(peakChase < 0.85, $"{vKmh} km/h, seed {seed}: {peakChase}");
        }
    }

    // ---- 23. Caída ----

    [Fact]
    public void Fall_follows_the_kerb_hit()
    {
        var voice = new KerbRumbleVoice(Sr, 7);
        float[] inside = Run(voice, 300, 1, 1);
        double rmsInside = Rms(inside, inside.Length / 2, inside.Length);

        // hit de 1 a 0 con τ 0,17 s, como KerbContact, paso a paso
        int n = (int)(Sr * 0.6) / Block * Block;
        var after = new float[n];
        var tmp = new float[Block];
        double hit = 1;
        for (int k = 0; k < n; k += Block)
        {
            hit += (0 - hit) * Math.Min(1, Block / Sr / 0.17);
            voice.Update(300, 396, hit, 1, 1, 0, S);
            voice.Mix(tmp, 0, Block);
            Array.Copy(tmp, 0, after, k, Block);
        }
        int at = (int)(Sr * 0.5);
        Assert.True(Rms(after, at - 2400, at + 2400) < rmsInside / 10);
    }

    // ---- 24. Lado ----

    [Theory]
    [InlineData(0.55)]
    [InlineData(-0.55)]
    public void Side_pans_towards_the_kerb(double pan)
    {
        var voice = new KerbRumbleVoice(Sr, 7);
        int n = (int)Sr;
        var l = new float[n];
        var r = new float[n];
        voice.Update(300, 396, 1, 1, 1, pan, S);
        voice.MixStereo(l, r, 0, n);
        double rl = Rms(l, n / 2, n), rr = Rms(r, n / 2, n);
        if (pan > 0)
            Assert.True(rr > rl);
        else
            Assert.True(rl > rr);
    }

    // ---- 25. Cabina ----

    [Fact]
    public void Cabin_volume_and_body_below_90_hz()
    {
        Assert.Equal(4.0, KerbRumbleVoice.Volume(1, S), 5);
        Assert.Equal(3.0, KerbRumbleVoice.Volume(0, S), 5);
        Assert.Equal(4, KerbRumbleVoice.CabinBody(1, S), 5);
        Assert.Equal(0, KerbRumbleVoice.CabinBody(0, S), 5);

        // +4 dB muy por debajo de 90 Hz: un tono de 20 Hz sube 10^(4/20)
        var shelf = new LowShelf(Sr);
        shelf.Set(S.CabinBodyHz, KerbRumbleVoice.CabinBody(1, S));
        double peak = 0;
        for (int i = 0; i < (int)Sr; i++)
        {
            double y = shelf.Process(Math.Sin(2 * Math.PI * 20 * i / Sr));
            if (i > Sr / 2)
                peak = Math.Max(peak, Math.Abs(y));
        }
        Assert.Equal(Math.Pow(10, 4 / 20.0), peak, 1);
    }

    // ---- 26. Semilla ----

    [Fact]
    public void Same_seed_same_buffer()
    {
        Assert.Equal(353361, KerbRumbleVoice.SeedFor(KerbRumbleVoice.VectorId, 1));
        Assert.Equal(353361, KerbRumbleVoice.SeedFor("", 1));
        Assert.Equal(KerbRumbleVoice.BladeId * 16 + 2, KerbRumbleVoice.SeedFor(Vectory.Ship.ShipCatalog.Ship02, 2));

        float[] a = Run(new KerbRumbleVoice(Sr, 353361), 300, 1, 0.5);
        float[] b = Run(new KerbRumbleVoice(Sr, 353361), 300, 1, 0.5);
        float[] c = Run(new KerbRumbleVoice(Sr, 353362), 300, 1, 0.5);
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);

        // Reset vuelve a empezar igual
        var voice = new KerbRumbleVoice(Sr, 353361);
        Run(voice, 250, 1, 0.3);
        voice.Reset();
        Assert.Equal(a, Run(voice, 300, 1, 0.5));
    }

    // ---- 27. Sin basura ----

    [Fact]
    public void Mix_does_not_allocate()
    {
        var voice = new KerbRumbleVoice(Sr, 7);
        var l = new float[Block];
        var r = new float[Block];
        voice.Update(300, 396, 1, 1, 1, 0.5, S);
        voice.MixStereo(l, r, 0, Block);
        voice.Mix(l, 0, Block);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 200; k++)
        {
            voice.Update(300 - k, 396, (k % 50) / 50.0, 1.05, 0.5, k % 2 == 0 ? 0.55 : -0.55, S);
            voice.MixStereo(l, r, 0, Block);
            voice.Mix(l, 0, Block);
        }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
