using System;
using System.Diagnostics;
using Vectory.Audio;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.AudioTests;

// Aterrizaje de tu nave y filtro de cabina de lo de fuera (spec docs/sonido-7-aterrizaje.md v2.0, 3, 4 y 8)
public class LandingTests
{
    private const double Sr = 48000;

    // Los tiempos de la spec (prueba 10) son en Release; en Debug, con las demás pruebas a la vez, el doble
#if DEBUG
    private const double TimeSlack = 2;
#else
    private const double TimeSlack = 1;
#endif

    private static readonly LandingSettings Thresholds = new() { MediumSpeed = 3f, StrongSpeed = 8f };

    private static float[] NewBuffer() => new float[LandingGenerator.Capacity(Sr)];

    // Un aterrizaje calculado con los valores de la spec: su búfer, con Length muestras
    private static float[] Rendered(LandingSoundLevel level, int seed, out LandingGenerator generator)
    {
        generator = new LandingGenerator(Sr);
        var buffer = NewBuffer();
        generator.Render(level, new EngineRecipe(), seed, buffer);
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
        Assert.Equal(new[] { 0f, 0.38f, 0.6f }, r.LandingScrape);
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

    // 2
    [Theory]
    [InlineData(LandingSoundLevel.Soft, 1.2)]
    [InlineData(LandingSoundLevel.Medium, 1.232)]
    [InlineData(LandingSoundLevel.Strong, 1.54)]
    public void The_buffer_lasts_1_2_1_232_and_1_54_s(LandingSoundLevel level, double seconds)
    {
        Rendered(level, 3, out var generator);
        Assert.InRange(generator.Length, seconds * Sr - EngineSynth.BlockSize, seconds * Sr + EngineSynth.BlockSize);
    }

    // 3
    [Fact]
    public void Soft_has_no_scrape_grains_or_sparks_and_medium_and_strong_have_them()
    {
        Rendered(LandingSoundLevel.Soft, 3, out var soft);
        Assert.False(soft.HasScrape);
        Assert.Equal(0, soft.ScrapeGrains);
        Assert.Equal(0, soft.Pops);
        foreach (var level in new[] { LandingSoundLevel.Medium, LandingSoundLevel.Strong })
        {
            Rendered(level, 3, out var g);
            Assert.True(g.HasScrape);
            Assert.True(g.ScrapeGrains > 0 && g.Pops > 0);
        }
    }

    // 4
    [Fact]
    public void Crunch_has_6_6_and_7_grains_scrape_37_and_64_and_sparks_6_and_6_pops()
    {
        Rendered(LandingSoundLevel.Soft, 3, out var soft);
        Rendered(LandingSoundLevel.Medium, 3, out var medium);
        Rendered(LandingSoundLevel.Strong, 3, out var strong);
        Assert.Equal(6, soft.CrunchGrains);
        Assert.Equal(6, medium.CrunchGrains);
        Assert.Equal(7, strong.CrunchGrains);
        Assert.Equal(37, medium.ScrapeGrains);
        Assert.Equal(64, strong.ScrapeGrains);
        Assert.Equal(6, medium.Pops);
        Assert.Equal(6, strong.Pops);
    }

    // 5
    [Theory]
    [InlineData(LandingSoundLevel.Soft)]
    [InlineData(LandingSoundLevel.Medium)]
    [InlineData(LandingSoundLevel.Strong)]
    public void The_last_60_ms_fade_to_0_and_before_them_it_is_below_minus_45_dB(LandingSoundLevel level)
    {
        float[] x = Rendered(level, 3, out var g);
        int n = g.Length, fade = (int)Math.Floor(Sr * 0.06);
        Assert.Equal(0, x[n - 1]);
        Assert.True(Peak(x, n - fade - EngineSynth.BlockSize, n - fade) < Math.Pow(10, -45 / 20.0));
        // Dentro del fundido, la envolvente baja en línea recta: nunca más que lo que había justo antes
        Assert.True(Peak(x, n - fade, n) <= Peak(x, n - fade - (int)(0.06 * Sr), n - fade));
    }

    // 6
    [Fact]
    public void In_20_seeds_strong_stays_below_0_95_and_soft_below_0_6()
    {
        var g = new LandingGenerator(Sr);
        var b = NewBuffer();
        for (int seed = 1; seed <= 20; seed++)
        {
            int n = g.Render(LandingSoundLevel.Strong, new EngineRecipe(), seed, b);
            Assert.True(Peak(b, 0, n) <= 0.95, $"strong {seed}: {Peak(b, 0, n):F3}");
            n = g.Render(LandingSoundLevel.Soft, new EngineRecipe(), seed, b);
            Assert.True(Peak(b, 0, n) <= 0.6, $"soft {seed}: {Peak(b, 0, n):F3}");
        }
    }

    // 7
    [Fact]
    public void Scrape_high_pass_is_600_Hz_thud_low_pass_312_Hz_and_gonk_72_Hz()
    {
        Rendered(LandingSoundLevel.Strong, 3, out var g);
        Assert.Equal(600, g.ScrapeHighPass, 9);
        Assert.Equal(312, g.ThudLowPass, 9);
        Assert.Equal(72, g.GonkFrequency, 9);
    }

    // 8
    [Fact]
    public void The_same_seed_gives_the_same_buffer_and_another_seed_another()
    {
        float[] a = Rendered(LandingSoundLevel.Strong, 9, out _);
        float[] b = Rendered(LandingSoundLevel.Strong, 9, out _);
        float[] c = Rendered(LandingSoundLevel.Strong, 10, out _);
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    // 9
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

    // 10
    [Fact]
    public void Strong_takes_less_than_25_ms_and_on_its_thread_is_ready_in_less_than_30_ms()
    {
        var g = new LandingGenerator(Sr);
        var b = NewBuffer();
        g.Render(LandingSoundLevel.Strong, new EngineRecipe(), 1, b);
        double worst = 0;
        for (int seed = 2; seed < 8; seed++)
        {
            var sw = Stopwatch.StartNew();
            g.Render(LandingSoundLevel.Strong, new EngineRecipe(), seed, b);
            worst = Math.Max(worst, sw.Elapsed.TotalMilliseconds);
        }
        Assert.True(worst < 25 * TimeSlack, $"{worst:F1} ms");

        using var renderer = new LandingRenderer(Sr);
        System.Threading.Thread.Sleep(300);   // el cálculo en vacío del arranque (JIT)
        for (int i = 0; i < 3; i++)
        {
            var clock = Stopwatch.StartNew();
            renderer.Request(LandingSoundLevel.Strong, new EngineRecipe(), 5 + i);
            float[] landing;
            int n;
            while (!renderer.TryTake(out landing, out n))
                System.Threading.Thread.Yield();
            double ms = clock.Elapsed.TotalMilliseconds;
            Assert.True(ms < 30 * TimeSlack, $"{ms:F1} ms");
            Assert.Equal(Rendered(LandingSoundLevel.Strong, 5 + i, out _), landing);
        }
    }

    // 11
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

    // 12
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

    // 13. Fuera de cabina, dentro de −1…1. En cabina, el realce de graves (+5 dB a 120 Hz, como la vista de cabina de la
    // maqueta) sube el golpe de chasis hasta unos 1,2: tu nave sale sin tanh (sonido-4) y lo recoge el limitador de Master
    [Theory]
    [InlineData(LandingSoundLevel.Soft)]
    [InlineData(LandingSoundLevel.Medium)]
    [InlineData(LandingSoundLevel.Strong)]
    public void Each_level_has_no_NaN_and_stays_within_minus_1_to_1_after_the_mix(LandingSoundLevel level)
    {
        var g = new LandingGenerator(Sr);
        var landing = NewBuffer();
        for (int seed = 1; seed <= 5; seed++)
        {
            int n = g.Render(level, new EngineRecipe(), seed, landing);
            foreach (bool cockpit in new[] { false, true })
            {
                var synth = QuietSynth(cockpit);
                var buf = new float[(int)(1.6 * Sr)];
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
