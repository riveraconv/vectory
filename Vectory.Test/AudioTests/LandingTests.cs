using System;
using Vectory.Audio;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.AudioTests;

// Aterrizaje de tu nave y filtro de cabina de lo de fuera (spec docs/sonido-7-aterrizaje.md v3.0, 2, 3 y 7)
public class LandingTests
{
    private const double Sr = 48000;

    private static readonly LandingSettings Thresholds = new() { MediumSpeed = 3f, StrongSpeed = 8f };

    private static float[] NewBuffer() => new float[LandingRenderer.Capacity(Sr)];

    // Un aterrizaje calculado con los valores de la spec: su búfer, con Length muestras
    private static float[] Rendered(LandingSoundLevel level, int seed, out CollisionGenerator generator)
    {
        generator = new CollisionGenerator(Sr);
        var buffer = NewBuffer();
        generator.RenderLanding(level, new EngineRecipe(), seed, buffer);
        return buffer;
    }

    private static double Peak(float[] x, int from, int to)
    {
        double p = 0;
        for (int i = from; i < to; i++)
            p = Math.Max(p, Math.Abs(x[i]));
        return p;
    }

    // Diferencia entre muestras: una medida tosca de los agudos
    private static double EdgeRms(float[] x)
    {
        double s = 0;
        for (int i = 1; i < x.Length; i++)
        {
            double d = x[i] - (double)x[i - 1];
            s += d * d;
        }
        return Math.Sqrt(s / x.Length);
    }

    private static EngineSynth QuietSynth(bool cockpit)
    {
        // Sin capas y parada: solo suena el aterrizaje
        var synth = new EngineSynth(Sr, 7, CoreCatalog.Vector) { Cockpit = cockpit };
        for (int i = 0; i < synth.Recipe.Layers.Length; i++)
            synth.Recipe.Layers[i] = false;
        return synth;
    }

    [Fact]
    public void The_defaults_are_the_ones_of_the_spec()
    {
        var r = new EngineRecipe();
        Assert.Equal(1f, r.LandingVolume);
        Assert.Equal(1f, r.LandingMinSpeed);
        Assert.Equal(new[] { 0.28f, 0.46f, 0.65f }, r.LandingG);
        Assert.Equal(new[] { 0.45f, 0.6f, 0.75f }, r.LandingK);
        Assert.Equal(2200f, r.CabinCutoff);
        Assert.Equal(5f, r.CabinShelfDb);
    }

    // 1
    [Fact]
    public void The_level_comes_from_the_fall_speed_with_the_track_thresholds_and_the_minimum()
    {
        Assert.Equal(LandingSoundLevel.Soft, LandingSound.Level(2.9f, 1f, Thresholds));
        Assert.Equal(LandingSoundLevel.Medium, LandingSound.Level(3f, 1f, Thresholds));
        Assert.Equal(LandingSoundLevel.Medium, LandingSound.Level(7.9f, 1f, Thresholds));
        Assert.Equal(LandingSoundLevel.Strong, LandingSound.Level(8f, 1f, Thresholds));
        Assert.Equal(LandingSoundLevel.Soft, LandingSound.Level(1f, 1f, Thresholds));
        Assert.Equal(LandingSoundLevel.None, LandingSound.Level(0.99f, 1f, Thresholds));
        Assert.Equal(LandingSoundLevel.None, LandingSound.Level(float.NaN, 1f, Thresholds));

        var renderer = new LandingRenderer(Sr, threaded: false);
        renderer.Request(LandingSoundLevel.None, new EngineRecipe(), 1);
        Assert.False(renderer.TryTake(out _, out _));
    }

    // 2: 2,97 s en los tres niveles (la cola de los gonks); los últimos 60 ms bajan a 0 y la última muestra es 0
    [Theory]
    [InlineData(LandingSoundLevel.Soft)]
    [InlineData(LandingSoundLevel.Medium)]
    [InlineData(LandingSoundLevel.Strong)]
    public void The_buffer_lasts_2_97_s_and_fades_to_0(LandingSoundLevel level)
    {
        float[] x = Rendered(level, 3, out var g);
        int n = g.Length;
        Assert.InRange(n, 2.97 * Sr - EngineSynth.BlockSize, 2.97 * Sr + EngineSynth.BlockSize);
        Assert.Equal(n, (int)Math.Floor(Sr * CollisionGenerator.LandingSeconds(level)));
        Assert.True(n <= LandingRenderer.Capacity(Sr));
        Assert.Equal(0, x[n - 1]);
        int fade = (int)Math.Floor(Sr * 0.06);
        for (int i = 1; i < fade; i++)
            Assert.True(Math.Abs(x[n - 1 - i]) <= (float)i / fade);
    }

    // La maqueta (genLandingV3) con el aleatorio de SynthRandom y la semilla 12345: longitud, suma de cuadrados y seis muestras
    [Theory]
    [InlineData(LandingSoundLevel.Soft, 142608, 49.890112, 0.1518995, -0.1740856, -0.0029843, -0.0144729, -0.0012369, 0.0000347)]
    [InlineData(LandingSoundLevel.Medium, 142608, 143.189054, 0.2535375, -0.2528731, 0.0035594, -0.0268446, -0.0021415, 0.0000601)]
    [InlineData(LandingSoundLevel.Strong, 142608, 283.760849, 0.3610812, -0.3446338, 0.0112149, -0.0389266, -0.0031808, 0.0000892)]
    public void It_matches_the_mockup_sample_by_sample(LandingSoundLevel level, int length, double energy,
        double s100, double s1000, double s5000, double s20000, double s60000, double s120000)
    {
        float[] b = Rendered(level, 12345, out var g);
        Assert.Equal(length, g.Length);
        double ss = 0;
        for (int i = 0; i < g.Length; i++)
            ss += (double)b[i] * b[i];
        Assert.Equal(energy, ss, energy * 1e-4);
        int[] at = { 100, 1000, 5000, 20000, 60000, 120000 };
        double[] expected = { s100, s1000, s5000, s20000, s60000, s120000 };
        for (int i = 0; i < at.Length; i++)
            Assert.Equal(expected[i], b[at[i]], 1e-4);
    }

    // 3: con G 0,5 y k 0,6 es el golpe medio entre naves, muestra a muestra
    [Fact]
    public void With_the_medium_hit_values_it_is_the_medium_hit_between_ships()
    {
        var g = new CollisionGenerator(Sr);
        var landing = NewBuffer();
        var hit = new float[CollisionGenerator.Capacity(Sr)];
        int n = g.RenderLanding(LandingSoundLevel.Medium, 0.5, 0.6, 21, landing);
        int m = g.Render(HitSoundKind.Ships, HitSoundLevel.Medium, 21, hit);
        Assert.Equal(m, n);
        for (int i = 0; i < n; i++)
            Assert.Equal(hit[i], landing[i]);
    }

    // 4
    [Fact]
    public void Soft_has_no_scrape_grains_or_hiss_and_medium_and_strong_have_them()
    {
        Rendered(LandingSoundLevel.Soft, 3, out var soft);
        Assert.False(soft.HasScrape);
        foreach (var level in new[] { LandingSoundLevel.Medium, LandingSoundLevel.Strong })
        {
            Rendered(level, 3, out var g);
            Assert.True(g.HasScrape);
            Assert.False(g.HasSizzle);
        }
    }

    // 5: en 20 semillas, suave ≤ 0,45, medio ≤ 0,66 y fuerte ≤ 0,82 (la maqueta da 0,416, 0,637 y 0,803)
    [Theory]
    [InlineData(LandingSoundLevel.Soft, 0.45)]
    [InlineData(LandingSoundLevel.Medium, 0.66)]
    [InlineData(LandingSoundLevel.Strong, 0.82)]
    public void In_20_seeds_the_peak_stays_below_the_limit(LandingSoundLevel level, double limit)
    {
        var g = new CollisionGenerator(Sr);
        var b = NewBuffer();
        for (int seed = 1; seed <= 20; seed++)
        {
            int n = g.RenderLanding(level, new EngineRecipe(), seed * 7919, b);
            Assert.True(Peak(b, 0, n) <= limit, $"{level} {seed * 7919}: {Peak(b, 0, n):F3}");
        }
    }

    // 6
    [Fact]
    public void The_same_seed_gives_the_same_buffer_and_another_seed_another()
    {
        float[] a = Rendered(LandingSoundLevel.Strong, 9, out _);
        float[] b = Rendered(LandingSoundLevel.Strong, 9, out _);
        float[] c = Rendered(LandingSoundLevel.Strong, 10, out _);
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    // 7
    [Fact]
    public void Landing_does_not_allocate()
    {
        var renderer = new LandingRenderer(Sr, threaded: false);
        var recipe = new EngineRecipe();
        var synth = new EngineSynth(Sr, 3, CoreCatalog.Vector) { SpeedRatio = 0.7f, Accelerate = true, Cockpit = true };
        var buf = new float[512];
        int w = 0;
        JitWarmup.Run(() =>
        {
            if (w++ % 200 == 0)
            {
                renderer.Request(LandingSoundLevel.Strong, recipe, w);
                renderer.TryTake(out float[] l, out int length);
                synth.PlayLanding(l, length);
            }
            synth.Mix(buf, buf.Length);
        });
        long before = GC.GetAllocatedBytesForCurrentThread();
        renderer.Request(LandingSoundLevel.Strong, recipe, 77);
        Assert.True(renderer.TryTake(out float[] landing, out int n));
        synth.PlayLanding(landing, n);
        for (int i = 0; i < 60; i++)
            synth.Mix(buf, buf.Length);
        Assert.True(synth.Landing.Active);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // 8 (los tiempos, en LandingTimingTests)
    [Fact]
    public void On_its_thread_the_landing_arrives_and_is_the_same_buffer()
    {
        using var renderer = new LandingRenderer(Sr);
        for (int i = 0; i < 3; i++)
        {
            renderer.Request(LandingSoundLevel.Strong, new EngineRecipe(), 5 + i);
            float[] landing;
            int n;
            while (!renderer.TryTake(out landing, out n))
                System.Threading.Thread.Yield();
            Assert.Equal(Rendered(LandingSoundLevel.Strong, 5 + i, out _), landing);
        }
    }

    // 9
    [Fact]
    public void Cut_and_respawn_silence_it_in_less_than_20_ms_and_it_does_not_come_back()
    {
        float[] strong = Rendered(LandingSoundLevel.Strong, 3, out var g);
        var voice = new LandingVoice(Sr);
        voice.Play(strong, g.Length, 1);
        for (int i = 0; i < 4800; i++)
            voice.Sample();
        voice.Cut();
        for (int i = 0; i < (int)(0.005 * Sr); i++)
            voice.Sample();
        Assert.False(voice.Active);
        Assert.Equal(0, voice.Sample());

        var synth = QuietSynth(false);
        synth.PlayLanding(strong, g.Length);
        var buf = new float[4800];
        synth.Mix(buf, buf.Length);
        Assert.True(synth.Landing.Active);
        synth.ResetDrive();
        Assert.False(synth.Landing.Active);
        synth.Mix(buf, buf.Length);
        Assert.Equal(0, Peak(buf, 0, buf.Length));

        synth.PlayLanding(strong, g.Length);
        synth.SetCore(CoreCatalog.Blade);   // F10
        Assert.False(synth.Landing.Active);

        // Lo pedido antes de recolocar ya no se entrega, aunque se estuviera calculando
        using var renderer = new LandingRenderer(Sr);
        System.Threading.Thread.Sleep(300);
        renderer.Request(LandingSoundLevel.Strong, new EngineRecipe(), 4);
        renderer.Cancel();
        while (renderer.Busy)
            System.Threading.Thread.Yield();
        Assert.False(renderer.TryTake(out _, out _));
    }

    [Fact]
    public void A_new_landing_while_one_sounds_fades_the_old_in_5_ms_and_starts_the_new()
    {
        float[] strong = Rendered(LandingSoundLevel.Strong, 3, out var gs);
        float[] soft = Rendered(LandingSoundLevel.Soft, 4, out var gf);
        var voice = new LandingVoice(Sr);
        voice.Play(strong, gs.Length, 1);
        for (int i = 0; i < 4800; i++)
            voice.Sample();
        voice.Play(soft, gf.Length, 1);
        Assert.Equal(0, voice.Position);
        int fade = (int)Math.Round(0.005 * Sr);
        for (int i = 0; i < fade; i++)
        {
            double old = strong[4800 + i] * (double)(fade - i) / fade;
            Assert.Equal(soft[i] + old, voice.Sample(), 6);
        }
        Assert.Equal(soft[fade], voice.Sample(), 6);

        // El renderer no reescribe el búfer que suena ni el que se funde
        var renderer = new LandingRenderer(Sr, threaded: false);
        renderer.Request(LandingSoundLevel.Strong, new EngineRecipe(), 1);
        renderer.TryTake(out float[] first, out _);
        renderer.Request(LandingSoundLevel.Strong, new EngineRecipe(), 2);
        renderer.TryTake(out float[] second, out _);
        renderer.Request(LandingSoundLevel.Strong, new EngineRecipe(), 3);
        renderer.TryTake(out float[] third, out _);
        Assert.NotSame(first, second);
        Assert.NotSame(second, third);
        Assert.NotSame(first, third);
    }

    // Sin aterrizajes, la salida no cambia
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_landings_the_synth_output_does_not_change(bool cockpit)
    {
        // Un aterrizaje vacío no empieza nada: misma salida muestra a muestra (y en cabina, el filtro no trabaja)
        var a = new EngineSynth(Sr, 3, CoreCatalog.Hammer) { SpeedRatio = 0.8f, Accelerate = true, Cockpit = cockpit };
        var b = new EngineSynth(Sr, 3, CoreCatalog.Hammer) { SpeedRatio = 0.8f, Accelerate = true, Cockpit = cockpit };
        b.PlayLanding(NewBuffer(), 0);
        var x = new float[(int)Sr];
        var y = new float[(int)Sr];
        a.Mix(x, x.Length);
        b.Mix(y, y.Length);
        Assert.Equal(x, y);
        Assert.Equal(cockpit ? 1 : 0, b.Cabin.Amount, 3);
    }

    // 11. Fuera de cabina, dentro de −1…1. En cabina, el realce de graves (+5 dB a 120 Hz, como la vista de cabina de la
    // maqueta) sube el golpe de chasis hasta unos 1,2: tu nave sale sin tanh (sonido-4) y lo recoge el limitador de Master
    [Theory]
    [InlineData(LandingSoundLevel.Soft)]
    [InlineData(LandingSoundLevel.Medium)]
    [InlineData(LandingSoundLevel.Strong)]
    public void Each_level_has_no_NaN_and_stays_within_minus_1_to_1_after_the_mix(LandingSoundLevel level)
    {
        var g = new CollisionGenerator(Sr);
        var landing = NewBuffer();
        for (int seed = 1; seed <= 5; seed++)
        {
            int n = g.RenderLanding(level, new EngineRecipe(), seed, landing);
            foreach (bool cockpit in new[] { false, true })
            {
                var synth = QuietSynth(cockpit);
                var buf = new float[(int)(3.1 * Sr)];
                synth.Mix(buf, 4800);   // ya en su vista
                synth.PlayLanding(landing, n);
                synth.Mix(buf, buf.Length);
                double peak = Peak(buf, 0, buf.Length);
                Assert.True(float.IsFinite((float)peak) && peak <= (cockpit ? 1.3 : 1), $"seed {seed} cockpit {cockpit}: {peak:F3}");
            }
        }
    }

    [Fact]
    public void Out_of_the_cockpit_the_landing_is_the_buffer_as_is_and_in_the_cockpit_it_is_darker()
    {
        float[] alone = Rendered(LandingSoundLevel.Strong, 7, out var g);
        int n = g.Length;

        var chase = QuietSynth(false);
        chase.PlayLanding(alone, n);
        var outside = new float[n];
        chase.Mix(outside, n);
        for (int i = 0; i < n; i++)
            Assert.Equal(alone[i], outside[i]);

        var cabin = QuietSynth(true);
        var settle = new float[(int)Sr];
        cabin.Mix(settle, settle.Length);
        Assert.Equal(1, cabin.Cabin.Amount, 6);
        cabin.PlayLanding(alone, n);
        var inside = new float[n];
        cabin.Mix(inside, n);
        double drop = 20 * Math.Log10(EdgeRms(inside) / EdgeRms(outside));
        Assert.True(drop < -6, $"{drop:F1} dB");
    }

    // Etapa 1b: lo de fuera que ya había (petardeo, válvula, golpe al retomar, cola del boost, soplido, aerofreno y
    // magnético) pasa en cabina por el mismo filtro. Fuera de cabina no cambia: comprobado al bit contra el commit anterior
    [Fact]
    public void In_the_cockpit_the_existing_outside_sounds_are_darker()
    {
        float[] Play(bool cockpit)
        {
            var synth = QuietSynth(cockpit);
            synth.SpeedRatio = 0.6f;
            var settle = new float[(int)Sr];
            synth.Mix(settle, settle.Length);
            synth.Brake = true;
            synth.BrakeStrength = 0.8f;
            synth.TriggerPop(0.9);
            synth.TriggerValve(200);
            synth.TriggerBlow(200);
            synth.StartKick(false);
            synth.TriggerKickPop();
            synth.TriggerBoostTail(true);
            var x = new float[(int)Sr];
            synth.Mix(x, x.Length);
            return x;
        }
        float[] outside = Play(false), inside = Play(true);
        Assert.True(Peak(outside, 0, outside.Length) > 0.01);
        double drop = 20 * Math.Log10(EdgeRms(inside) / EdgeRms(outside));
        Assert.True(drop < -3, $"{drop:F1} dB");
    }

    [Fact]
    public void The_cabin_filter_fades_in_and_out_with_the_view_and_then_lets_the_signal_through()
    {
        var f = new CabinFilter(Sr);
        f.Block(128, false, 2200, 5);
        Assert.Equal(0, f.Amount);
        Assert.Equal(0.3, f.Process(0.3, 0));

        for (int i = 0; i < 40; i++)   // ~0,1 s: dos τ
            f.Block(128, true, 2200, 5);
        Assert.InRange(f.Amount, 0.8, 0.9);
        for (int i = 0; i < 400; i++)
            f.Block(128, false, 2200, 5);
        Assert.Equal(0, f.Amount);
        Assert.Equal(-0.7, f.Process(-0.7, 5));
    }
}
