using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Núcleo 2 antigravedad (spec docs/sonido-4-nucleo2-firma.md, 2 y 11)
public class AntiGravTests
{
    private const double Sr = 44100;
    private const double Top = EngineRecipe.ReferenceTopKmh;
    private const int N = EngineSynth.BlockSize;

    public static TheoryData<double> Tops => new() { 396, 360, 430 };

    // Avanza el núcleo 2 unos segundos, bloque a bloque, con lo mismo; devuelve los bloques que ha hecho
    private static int Drive(AntiGravCore ag, double seconds, double v, bool gon, bool brake = false, double top = Top,
        double g = -1, EngineRecipe? r = null)
    {
        r ??= new EngineRecipe();
        int blocks = (int)Math.Round(seconds * Sr / N);
        for (int i = 0; i < blocks; i++)
            ag.Block(N, v, top, g >= 0 ? g : gon ? 1 : 0, gon, brake, 1, false, 1, r);
        return blocks;
    }

    private static double BlockSeconds => N / Sr;

    [Fact]
    public void Each_ship_has_its_chosen_voice()
    {
        Assert.Equal(AntiGravVoice.Kick, CoreCatalog.Vector.AntiGrav);
        Assert.Equal(AntiGravVoice.KickDouble, CoreCatalog.Blade.AntiGrav);
        Assert.Equal(AntiGravVoice.KickBody, CoreCatalog.Hammer.AntiGrav);
    }

    [Fact]
    public void The_default_settings_are_the_ones_of_the_spec()
    {
        var r = new EngineRecipe();
        Assert.Equal((40f, 0.25f, 1f, 0.25f), (r.AgIn, r.AgBrake, r.AgStop, r.AgPast));
        Assert.Equal((0.15f, 0.2f, 0.25f, 0.45f, 1.2f), (r.AgBackground, r.AgLiftVolume, r.AgDrop, r.AgDropRate, r.AgDropTime));
        Assert.Equal((2f, 6.5f, 17f, 40f), (r.AgLow, r.AgMid, r.AgHigh, r.AgFade));
        Assert.Equal((0.9f, 2, 25f, 0.6f, 0.5f), (r.AgDepth, r.AgSharp, r.AgWow, r.AgBright, r.AgOctave));
    }

    [Fact]
    public void The_shape_is_a_raised_cosine_squared_with_mean_0_375()
    {
        Assert.Equal(1, AntiGravMath.Shape(0, 2), 12);
        Assert.Equal(0, AntiGravMath.Shape(0.5, 2), 12);
        Assert.Equal(0.25, AntiGravMath.Shape(0.25, 2), 12);
        Assert.Equal(0.375, AntiGravMath.ShapeMean(2), 12);
        for (int p = 1; p <= 8; p++)
        {
            double sum = 0;
            for (int i = 0; i < 20000; i++)
                sum += AntiGravMath.Shape(i / 20000.0, p);
            Assert.Equal(sum / 20000, AntiGravMath.ShapeMean(p), 6);
        }
    }

    // 11 · Ciclos
    [Theory]
    [MemberData(nameof(Tops))]
    public void The_cycles_go_from_2_to_6_5_at_200_and_17_where_the_fade_starts(double top)
    {
        var r = new EngineRecipe();
        double k = top / Top, from = top - 40 * k;
        Assert.Equal(2.0, AntiGravMath.BaseRate(0, top, r), 6);
        Assert.Equal(6.5, AntiGravMath.BaseRate(200 * k, top, r), 6);
        Assert.Equal(17.0, AntiGravMath.BaseRate(from, top, r), 6);
        Assert.Equal(from, AntiGravMath.FadeStart(top, r), 6);
        double last = -1;
        for (double v = 0; v <= from; v += 1)
        {
            double a = AntiGravMath.BaseRate(v, top, r);
            Assert.True(a >= last, $"v={v}");
            last = a;
        }
    }

    // 11 · Difuminado
    [Theory]
    [MemberData(nameof(Tops))]
    public void The_volume_is_whole_before_the_fade_zero_at_top_and_above(double top)
    {
        var r = new EngineRecipe();
        double from = AntiGravMath.FadeStart(top, r);
        Assert.Equal(1, AntiGravMath.TopFade(from - 1, top, r));
        Assert.Equal(1, AntiGravMath.TopFade(0, top, r));
        Assert.Equal(0, AntiGravMath.TopFade(top, top, r));
        Assert.Equal(0, AntiGravMath.TopFade(top * 1.25, top, r));   // con el boost, por encima de la punta

        // En el sintetizador, con el boost por encima de la punta, apagado
        var ag = new AntiGravCore(CoreCatalog.Vector, Sr, 1);
        Drive(ag, 1, top * 1.2, true, top: top);
        Assert.True(ag.Gain < 1e-4, $"gain={ag.Gain}");
    }

    // 11 · Soltar
    [Fact]
    public void Lifting_drops_the_revs_in_about_a_second_and_pressing_brings_them_back_fast()
    {
        var ag = new AntiGravCore(CoreCatalog.Vector, Sr, 1);
        Drive(ag, 2, 250, true);
        Assert.True(ag.Drop < 1e-3);

        double t = 0, half = -1, most = -1;
        while (t < 2)
        {
            Drive(ag, BlockSeconds, 250, false);
            t += BlockSeconds;
            if (half < 0 && ag.Drop >= 0.5)
                half = t;
            if (most < 0 && ag.Drop >= 0.9)
                most = t;
        }
        Assert.InRange(half, 0.30, 0.37);
        Assert.InRange(most, 1.05, 1.16);

        t = 0;
        while (ag.Drop > 0.05 && t < 1)
        {
            Drive(ag, BlockSeconds, 250, true);
            t += BlockSeconds;
        }
        Assert.True(t < 0.4, $"t={t}");
    }

    [Fact]
    public void Lifted_the_pitch_is_25_percent_lower_and_the_cycles_45_percent_slower()
    {
        var r = new EngineRecipe();
        var on = new AntiGravCore(CoreCatalog.Vector, Sr, 1);
        var off = new AntiGravCore(CoreCatalog.Vector, Sr, 1);
        Drive(on, 8, 250, true);
        Drive(off, 8, 250, false);
        Assert.Equal(0.5, on.PitchRate, 3);
        Assert.Equal(0.5 * 0.75, off.PitchRate, 3);
        Assert.Equal(AntiGravMath.BaseRate(250, Top, r), on.CycleRate, 3);
        Assert.Equal(AntiGravMath.BaseRate(250, Top, r) * 0.55, off.CycleRate, 3);
    }

    // 11 · Frenar
    [Fact]
    public void Braking_lowers_pitch_and_cycles_25_percent()
    {
        var r = new EngineRecipe();
        var ag = new AntiGravCore(CoreCatalog.Vector, Sr, 1);
        Drive(ag, 5, 250, true, brake: true);
        Assert.Equal(0.5 * 0.75, ag.PitchRate, 3);
        Assert.Equal(AntiGravMath.BaseRate(250, Top, r) * 0.75, ag.CycleRate, 3);

        // Parado con el freno pisado no frena las vueltas
        var still = new AntiGravCore(CoreCatalog.Vector, Sr, 1);
        Drive(still, 5, 0, true, brake: true);
        Assert.True(still.Braking < 1e-3);
    }

    // 11 · Parado
    [Fact]
    public void Stopping_dead_fades_out_in_about_a_second_instead_of_cutting()
    {
        var ag = new AntiGravCore(CoreCatalog.Vector, Sr, 1);
        Drive(ag, 3, 120, true);
        double before = ag.Gain;
        Assert.True(ag.In > 0.999);

        Drive(ag, BlockSeconds, 0, true);
        Assert.True(ag.Gain > 0.5 * before, $"un bloque: {ag.Gain / before}");
        Drive(ag, 0.3 - BlockSeconds, 0, true);
        Assert.True(ag.In > 0.3, $"0,3 s: {ag.In}");
        Assert.True(ag.Gain > 0.2 * before);
        Drive(ag, 0.8, 0, true);
        Assert.True(ag.In < 0.05, $"1,1 s: {ag.In}");
        // Mientras se apaga sigue bajando de tono
        Assert.True(ag.PitchRate < 0.5 * 0.8);
    }

    [Fact]
    public void At_standstill_it_does_not_sound()
    {
        var synth = new EngineSynth(Sr, 3);
        Array.Fill(synth.Recipe.Layers, false);
        synth.Recipe.Layers[EngineLayer.AntiGrav] = true;
        synth.Accelerate = true;
        var output = new float[(int)Sr];
        synth.Mix(output, output.Length);
        Assert.All(output, x => Assert.Equal(0f, x));
    }

    [Fact]
    public void Lifted_it_stays_in_the_background_at_35_percent()
    {
        var r = new EngineRecipe();
        double gas = AntiGravMath.Gain(1, 250, Top, 1, 1, 1, false, r);
        double lift = AntiGravMath.Gain(1, 250, Top, 0, 1, 1, false, r);
        Assert.Equal(0.35, lift / gas, 6);
        Assert.Equal(2.8, gas, 6);
        Assert.Equal(0.9, AntiGravMath.Gain(1, 250, Top, 1, 1, 1, true, r) / gas, 6);
    }

    [Theory]
    [MemberData(nameof(EngineSynthTests.Ships), MemberType = typeof(EngineSynthTests))]
    public void Each_ship_sounds_finite_and_audible_while_driving(string ship)
    {
        var synth = new EngineSynth(Sr, 3, CoreCatalog.For(ship));
        Array.Fill(synth.Recipe.Layers, false);
        synth.Recipe.Layers[EngineLayer.AntiGrav] = true;
        synth.SpeedRatio = 0.6f;
        synth.Accelerate = true;
        var output = new float[(int)Sr];
        synth.Mix(output, output.Length);
        synth.Mix(output, output.Length);
        double sum = 0;
        foreach (float x in output)
        {
            Assert.True(float.IsFinite(x));
            sum += x * x;
        }
        Assert.True(Math.Sqrt(sum / output.Length) > 0.02, ship);
    }

    // F10: otra nave rehace su voz
    [Fact]
    public void Changing_ship_changes_the_voice()
    {
        var synth = new EngineSynth(Sr, 3);
        synth.SetCore(CoreCatalog.Hammer);
        Assert.Same(CoreCatalog.Hammer, synth.AntiGrav.Core);
    }

    [Fact]
    public void Respawn_clears_drop_and_braking()
    {
        var synth = new EngineSynth(Sr, 3);
        synth.SpeedRatio = 0.6f;
        synth.Brake = true;
        var output = new float[(int)Sr];
        synth.Mix(output, output.Length);
        Assert.True(synth.AntiGrav.Drop > 0.5 && synth.AntiGrav.Braking > 0.5);
        synth.ResetDrive();
        Assert.Equal((0.0, 0.0), (synth.AntiGrav.Drop, synth.AntiGrav.Braking));
    }

    // 11 · Sin basura
    [Theory]
    [MemberData(nameof(EngineSynthTests.Ships), MemberType = typeof(EngineSynthTests))]
    public void Mixing_with_the_new_layer_does_not_allocate(string ship)
    {
        var synth = new EngineSynth(Sr, 3, CoreCatalog.For(ship));
        synth.SpeedRatio = 0.6f;
        synth.Accelerate = true;
        var output = new float[1024];
        synth.Mix(output, output.Length);
        int w = 0;
        JitWarmup.Run(() => { w++; synth.Accelerate = w % 50 < 25; synth.Brake = w % 70 > 60; synth.Mix(output, output.Length); });
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            synth.Accelerate = i % 50 < 25;
            synth.Brake = i % 70 > 60;
            synth.Mix(output, output.Length);
        }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
