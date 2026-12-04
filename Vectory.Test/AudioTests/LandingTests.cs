using System;
using Vectory.Audio;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.AudioTests;

// Aterrizaje de tu nave y filtro de cabina de lo de fuera (spec docs/sonido-7-aterrizaje.md, 3, 4 y 8)
public class LandingTests
{
    private const double Sr = 48000;

    private static readonly LandingSettings Thresholds = new() { MediumSpeed = 3f, StrongSpeed = 8f };

    private static LandingVoice Started(LandingSoundLevel level, EngineRecipe? recipe = null, int seed = 5)
    {
        var voice = new LandingVoice(Sr, seed, seed);
        voice.Start(level, recipe ?? new EngineRecipe());
        return voice;
    }

    // La voz sola, en bloques de 128 como el sintetizador; parts recoge el pico de cada parte
    private static float[] Render(LandingVoice voice, double seconds, double[]? parts = null)
    {
        var output = new float[(int)(seconds * Sr)];
        for (int offset = 0; offset < output.Length; offset += EngineSynth.BlockSize)
        {
            int n = Math.Min(EngineSynth.BlockSize, output.Length - offset);
            voice.Block(n);
            for (int i = 0; i < n; i++)
            {
                output[offset + i] = (float)voice.Sample();
                if (parts != null)
                {
                    parts[0] = Math.Max(parts[0], Math.Abs(voice.LastMass));
                    parts[1] = Math.Max(parts[1], Math.Abs(voice.LastCrash));
                    parts[2] = Math.Max(parts[2], Math.Abs(voice.LastDebris));
                    parts[3] = Math.Max(parts[3], Math.Abs(voice.LastScrape));
                    parts[4] = Math.Max(parts[4], Math.Abs(voice.LastSparks));
                }
            }
        }
        return output;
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
        Assert.Equal(new[] { 0, 26, 50 }, r.LandingSparks);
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

        var voice = new LandingVoice(Sr, 1, 1);
        voice.Start(LandingSoundLevel.None, new EngineRecipe());
        Assert.False(voice.Active);
    }

    // 2
    [Fact]
    public void Soft_plays_mass_crash_and_debris_only_and_medium_and_strong_play_all_five()
    {
        var soft = new double[5];
        Render(Started(LandingSoundLevel.Soft), 1, soft);
        Assert.True(soft[0] > 0.01 && soft[1] > 0.01 && soft[2] > 0.001);
        Assert.Equal(0, soft[3]);
        Assert.Equal(0, soft[4]);

        foreach (var level in new[] { LandingSoundLevel.Medium, LandingSoundLevel.Strong })
        {
            var parts = new double[5];
            Render(Started(level), 1.2, parts);
            for (int p = 0; p < 5; p++)
                Assert.True(parts[p] > 0.001, $"{level}: part {p}");
        }
    }

    // 3
    [Fact]
    public void Strong_is_below_minus_60_dB_and_free_before_1_2_s_and_soft_before_0_8_s()
    {
        var strong = Started(LandingSoundLevel.Strong);
        float[] s = Render(strong, 1.2);
        Assert.False(strong.Active);
        Assert.True(Peak(s, (int)(1.1 * Sr), s.Length) < 0.001);

        var soft = Started(LandingSoundLevel.Soft);
        float[] x = Render(soft, 0.9);
        Assert.True(Peak(x, (int)(0.8 * Sr), x.Length) < 0.001);
        Assert.False(soft.Active);
        Assert.True(soft.Lifetime < 0.9);
    }

    // 4
    [Fact]
    public void Debris_has_7_8_and_9_clicks()
    {
        Assert.Equal(7, Started(LandingSoundLevel.Soft).DebrisCount);
        Assert.Equal(8, Started(LandingSoundLevel.Medium).DebrisCount);
        Assert.Equal(9, Started(LandingSoundLevel.Strong).DebrisCount);
    }

    // 5
    [Theory]
    [InlineData(LandingSoundLevel.Medium, 0.38)]
    [InlineData(LandingSoundLevel.Strong, 0.6)]
    public void The_scrape_band_glides_from_2050_to_1681_Hz_and_is_silent_from_0_97_sc(LandingSoundLevel level, double sc)
    {
        var voice = Started(level);
        Assert.Equal(sc, voice.ScrapeDuration, 6);
        voice.Block(EngineSynth.BlockSize);
        Assert.Equal(2050, voice.ScrapeFrequency(1), 6);
        Render(voice, 0.01 + sc + 0.01);
        Assert.Equal(2050 * 0.82, voice.ScrapeFrequency(1), 6);
        Assert.Equal(1681, voice.ScrapeFrequency(1), 0);

        // La curva tiene 600 puntos: el primero por encima de 0,97 ya vale 0 (y lo que sigue), y entre ellos va en línea recta
        int first = (int)Math.Ceiling(0.97 * (LandingVoice.CurvePoints - 1));
        double x0 = (double)first / (LandingVoice.CurvePoints - 1) * voice.ScrapeDuration + 1e-9;
        for (double x = x0; x < sc + 0.1; x += 0.001)
            Assert.Equal(0, voice.ScrapeCurve(x));
        Assert.True(voice.ScrapeCurve(0.5 * sc) > 0);
        Assert.Equal(0, voice.ScrapeCurve(0));
    }

    // 6
    [Fact]
    public void Sparks_have_26_and_50_clicks_and_their_volume_does_not_follow_G()
    {
        Assert.Equal(0, Started(LandingSoundLevel.Soft).SparkCount);
        Assert.Equal(26, Started(LandingSoundLevel.Medium).SparkCount);
        Assert.Equal(50, Started(LandingSoundLevel.Strong).SparkCount);

        var louder = new EngineRecipe();
        louder.LandingG[1] = 1.2f;
        var a = Started(LandingSoundLevel.Medium);
        var b = Started(LandingSoundLevel.Medium, louder);
        bool heard = false;
        for (int block = 0; block < 300; block++)
        {
            a.Block(EngineSynth.BlockSize);
            b.Block(EngineSynth.BlockSize);
            for (int i = 0; i < EngineSynth.BlockSize; i++)
            {
                a.Sample();
                b.Sample();
                Assert.Equal(a.LastSparks, b.LastSparks);
                heard |= a.LastSparks != 0;
            }
        }
        Assert.True(heard);
    }

    // 7
    [Fact]
    public void The_saturation_clips_its_input_to_minus_1_to_1()
    {
        Assert.Equal(Math.Tanh(2.5), LandingSound.Saturate(3));
        Assert.Equal(Math.Tanh(2.5), LandingSound.Saturate(1));
        Assert.Equal(-Math.Tanh(2.5), LandingSound.Saturate(-7));
        Assert.Equal(Math.Tanh(1.25), LandingSound.Saturate(0.5), 12);
    }

    // 8
    [Fact]
    public void The_same_seed_gives_the_same_output_and_the_noise_seed_only_changes_the_noises()
    {
        float[] a = Render(Started(LandingSoundLevel.Strong, seed: 9), 1);
        float[] b = Render(Started(LandingSoundLevel.Strong, seed: 9), 1);
        Assert.Equal(a, b);

        // Otro canal: mismos sorteos (chasquidos y temblor del roce), otros ruidos
        var left = new LandingVoice(Sr, 9, 9);
        var right = new LandingVoice(Sr, 9, EngineSynth.NoiseSeed(9, 1));
        left.Start(LandingSoundLevel.Strong, new EngineRecipe());
        right.Start(LandingSoundLevel.Strong, new EngineRecipe());
        for (int i = 0; i < LandingVoice.CurvePoints; i++)
            Assert.Equal(left.CurvePoint(i), right.CurvePoint(i));
        Assert.NotEqual(Render(left, 0.5), Render(right, 0.5));
    }

    // 9
    [Fact]
    public void Cut_and_respawn_silence_it_in_less_than_20_ms_and_it_does_not_come_back()
    {
        var voice = Started(LandingSoundLevel.Strong);
        Render(voice, 0.1);
        voice.Cut();
        float[] x = Render(voice, 0.5);
        Assert.False(voice.Active);
        Assert.Equal(0, Peak(x, (int)(0.02 * Sr), x.Length));

        var synth = QuietSynth(false);
        synth.TriggerLanding(LandingSoundLevel.Strong);
        var buf = new float[4800];
        synth.Mix(buf, buf.Length);
        Assert.True(synth.Landing.Active);
        synth.ResetDrive();
        Assert.False(synth.Landing.Active);
        synth.Mix(buf, buf.Length);
        Assert.Equal(0, Peak(buf, 0, buf.Length));

        synth.TriggerLanding(LandingSoundLevel.Medium);
        synth.SetCore(CoreCatalog.Blade);   // F10
        Assert.False(synth.Landing.Active);
    }

    [Fact]
    public void A_new_landing_while_one_sounds_starts_again()
    {
        var voice = Started(LandingSoundLevel.Strong);
        Render(voice, 0.3);
        voice.Start(LandingSoundLevel.Soft, new EngineRecipe());
        Assert.True(voice.Active);
        Assert.Equal(LandingSoundLevel.Soft, voice.Level);
        Assert.Equal(0, voice.Time);
        Assert.Equal(0, voice.ScrapeDuration);
    }

    // 10
    [Fact]
    public void Mixing_with_a_landing_sounding_does_not_allocate()
    {
        var synth = new EngineSynth(Sr, 3, CoreCatalog.Vector) { SpeedRatio = 0.7f, Accelerate = true, Cockpit = true };
        var buf = new float[512];
        int w = 0;
        JitWarmup.Run(() => { if (w++ % 200 == 0) synth.TriggerLanding(LandingSoundLevel.Strong); synth.Mix(buf, buf.Length); });
        synth.TriggerLanding(LandingSoundLevel.Strong);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
            synth.Mix(buf, buf.Length);
        Assert.True(synth.Landing.Active);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // 11
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_landings_the_synth_output_does_not_change(bool cockpit)
    {
        // Un aterrizaje por debajo del mínimo no empieza nada: misma salida muestra a muestra (y en cabina, el filtro no trabaja)
        var a = new EngineSynth(Sr, 3, CoreCatalog.Hammer) { SpeedRatio = 0.8f, Accelerate = true, Cockpit = cockpit };
        var b = new EngineSynth(Sr, 3, CoreCatalog.Hammer) { SpeedRatio = 0.8f, Accelerate = true, Cockpit = cockpit };
        b.TriggerLanding(LandingSoundLevel.None);
        var x = new float[(int)Sr];
        var y = new float[(int)Sr];
        a.Mix(x, x.Length);
        b.Mix(y, y.Length);
        Assert.Equal(x, y);
        Assert.Equal(cockpit ? 1 : 0, b.Cabin.Amount, 3);
    }

    // 12. Tu nave sale sin tanh (sonido-4): lo que pase de 1 lo recoge el limitador de Master. Como en la maqueta (antes de
    // su master 0,8 y su compresor), en medio y fuerte el roce, las chispas y el crash juntos pasan de 1: hasta unos +3 dB
    [Theory]
    [InlineData(LandingSoundLevel.Soft, 0.5)]
    [InlineData(LandingSoundLevel.Medium, 1.5)]
    [InlineData(LandingSoundLevel.Strong, 1.5)]
    public void Each_level_has_no_NaN_and_its_peak_stays_as_in_the_mockup(LandingSoundLevel level, double peak)
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            float[] alone = Render(Started(level, seed: seed), 1.2);
            foreach (float v in alone)
                Assert.True(float.IsFinite(v) && Math.Abs(v) <= peak);
        }

        foreach (bool cockpit in new[] { false, true })
        {
            var synth = QuietSynth(cockpit);
            var buf = new float[(int)(1.2 * Sr)];
            synth.Mix(buf, 4800);   // ya en su vista
            synth.TriggerLanding(level);
            synth.Mix(buf, buf.Length);
            foreach (float v in buf)
                Assert.True(float.IsFinite(v) && Math.Abs(v) <= peak);
        }
    }

    [Fact]
    public void Out_of_the_cockpit_the_landing_is_the_voice_as_is_and_in_the_cockpit_it_is_darker()
    {
        var voice = Started(LandingSoundLevel.Strong, seed: 7);
        float[] alone = Render(voice, 1);

        var chase = QuietSynth(false);
        chase.TriggerLanding(LandingSoundLevel.Strong);
        var outside = new float[alone.Length];
        chase.Mix(outside, outside.Length);
        Assert.Equal(alone, outside);

        var cabin = QuietSynth(true);
        var settle = new float[(int)Sr];
        cabin.Mix(settle, settle.Length);
        Assert.Equal(1, cabin.Cabin.Amount, 6);
        cabin.TriggerLanding(LandingSoundLevel.Strong);
        var inside = new float[alone.Length];
        cabin.Mix(inside, inside.Length);
        double drop = 20 * Math.Log10(EdgeRms(inside) / EdgeRms(outside));
        Assert.True(drop < -6, $"{drop:F1} dB");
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
