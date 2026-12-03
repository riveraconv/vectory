using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Cola del boost de tu nave (spec docs/sonido-6-cola-boost.md, 3, 4 y 8)
public class BoostTailTests
{
    private const double Sr = 48000;

    // La cola sola, en bloques de 128 como el sintetizador
    private static float[] Render(BoostTail tail, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        for (int offset = 0; offset < output.Length; offset += EngineSynth.BlockSize)
        {
            int n = Math.Min(EngineSynth.BlockSize, output.Length - offset);
            tail.Block(n);
            for (int i = 0; i < n; i++)
                output[offset + i] = (float)tail.Sample();
        }
        return output;
    }

    private static double RmsDb(float[] x, int from, int count)
    {
        double s = 0;
        for (int i = from; i < from + count; i++)
            s += x[i] * (double)x[i];
        return 10 * Math.Log10(s / count + 1e-30);
    }

    private static BoostTail Started(ShipCore core, bool full, double rate = 1, EngineRecipe? recipe = null)
    {
        var tail = new BoostTail(Sr, 5, 5);
        tail.Start(core, rate, 1, full, recipe ?? new EngineRecipe());
        return tail;
    }

    public static TheoryData<string> Ships => new() { "ship_01", "ship_02", "ship_03" };

    [Fact]
    public void Each_ship_has_its_chosen_tail_and_the_defaults_are_the_ones_of_the_spec()
    {
        Assert.Equal(BoostTailVoice.AirWake, CoreCatalog.Vector.Tail);         // V3
        Assert.Equal(BoostTailVoice.Afterburner, CoreCatalog.Blade.Tail);      // B1
        Assert.Equal(BoostTailVoice.HeavyTurbine, CoreCatalog.Hammer.Tail);    // H3
        var r = new EngineRecipe();
        Assert.Equal(1f, r.TailVolume);
        Assert.True(r.TailShortOnCancel);
        Assert.Equal((0.5f, 0.55f, 0.75f), (r.TailShortDuration, r.TailShortDepth, r.TailShortVolume));
        Assert.Equal(new[] { 1.6f, 1.5f, 2.1f }, r.TailDur);
        Assert.Equal(new[] { 2.3f, 0.95f, 1.53f }, r.TailLevel);
    }

    [Fact]
    public void The_synth_plays_a_full_tail_at_the_end_and_a_short_one_on_cancel_unless_disabled()
    {
        var synth = new EngineSynth(Sr, 3, CoreCatalog.Vector);
        Assert.False(synth.Tail.Active);

        synth.TriggerBoostTail(true);
        Assert.True(synth.Tail.Active);
        Assert.Equal(1.6, synth.Tail.Duration, 6);
        Assert.Equal(1, synth.Tail.Depth);
        Assert.Equal(2.3, synth.Tail.Amplitude, 6);

        synth.TriggerBoostTail(false);
        Assert.True(synth.Tail.Active);
        Assert.Equal(0.8, synth.Tail.Duration, 6);
        Assert.Equal(0.55, synth.Tail.Depth, 6);
        Assert.Equal(2.3 * 0.75, synth.Tail.Amplitude, 6);

        var quiet = new EngineSynth(Sr, 3, CoreCatalog.Vector);
        quiet.Recipe.TailShortOnCancel = false;
        quiet.TriggerBoostTail(false);
        Assert.False(quiet.Tail.Active);
        quiet.TriggerBoostTail(true);
        Assert.True(quiet.Tail.Active);
    }

    [Fact]
    public void The_note_is_the_ship_f0_times_the_core_pitch_target_and_stays_fixed()
    {
        var synth = new EngineSynth(Sr, 3, CoreCatalog.Hammer) { SpeedRatio = 1, Accelerate = true, BoostActive = true };
        var buf = new float[(int)Sr];
        synth.Mix(buf, buf.Length);
        synth.TriggerBoostTail(true);
        double f0 = synth.Tail.StartFrequency;
        Assert.True(f0 > 247 * 0.95 && f0 < 247 * 1.1, $"f0 {f0}");

        synth.BoostActive = false;
        synth.Accelerate = false;
        synth.SpeedRatio = 0;
        synth.Mix(buf, buf.Length);
        Assert.Equal(f0, synth.Tail.StartFrequency);
    }

    [Fact]
    public void The_full_vector_tail_is_below_minus_60_db_when_removed_and_the_short_one_lasts_half()
    {
        BoostTail tail = Started(CoreCatalog.Vector, true);
        Assert.Equal(3.84, tail.Lifetime, 6);
        float[] x = Render(tail, 3.84 - 0.005);
        Assert.True(tail.Active);
        int window = (int)(0.05 * Sr);
        double peak = RmsDb(x, (int)(0.05 * Sr), window);
        double end = RmsDb(x, x.Length - window, window);
        Assert.True(end < -60, $"final {end:F1} dB (pico {peak:F1} dB)");
        Render(tail, 0.01);
        Assert.False(tail.Active);

        BoostTail shortTail = Started(CoreCatalog.Vector, false);
        Assert.Equal(1.92, shortTail.Lifetime, 6);
        Render(shortTail, 1.92 - 0.005);
        Assert.True(shortTail.Active);
        Render(shortTail, 0.01);
        Assert.False(shortTail.Active);
    }

    [Fact]
    public void The_v3_high_band_glides_from_5_f0_to_1_3_f0_in_1_1_d_and_less_when_short()
    {
        double f0 = 270;
        BoostTail tail = Started(CoreCatalog.Vector, true);
        Render(tail, 128 / Sr);   // el primer bloque, a mitad de bloque (1,3 ms): apenas ha bajado
        Assert.Equal(5 * f0, tail.FrequencyA, 5 * f0 * 0.002);
        Render(tail, 1.1 * 1.6);
        Assert.Equal(1.3 * f0, tail.FrequencyA, 6);
        Assert.Equal(0.28 * f0, tail.FrequencyB, 6);

        BoostTail shortTail = Started(CoreCatalog.Vector, false);
        Render(shortTail, 1.1 * 0.8 + 0.01);
        Assert.Equal(5 * f0 * Math.Pow(0.26, 0.55), shortTail.FrequencyA, 3);   // 0,55 va en float
    }

    [Fact]
    public void The_b1_crackle_gain_goes_from_0_2_to_1_2_and_the_same_seed_gives_the_same_buffer()
    {
        BoostTail tail = Started(CoreCatalog.Blade, true);
        double d = tail.Duration;
        Assert.Equal(0.2, tail.CrackleGain(0), 9);
        Assert.Equal(1.2, tail.CrackleGain(0.6 * d), 9);
        Assert.Equal(0.7, tail.CrackleGain(0.3 * d), 9);
        Assert.True(tail.CrackleGain(0.6 * d + d / 4) < 1.2 * 0.37);

        // 0,4 % de 3 s de muestras: unos 576 chasquidos
        Assert.InRange(tail.CrackleCount, 450, 700);
        var same = new BoostTail(Sr, 5, 99);
        var other = new BoostTail(Sr, 6, 5);
        Assert.Equal(tail.CrackleCount, same.CrackleCount);
        bool differs = other.CrackleCount != tail.CrackleCount;
        for (int i = 0; i < tail.CrackleCount; i++)
        {
            Assert.Equal(tail.CrackleTime(i), same.CrackleTime(i));
            Assert.Equal(tail.CrackleValue(i), same.CrackleValue(i));
            Assert.InRange(Math.Abs(tail.CrackleValue(i)), 0, 1);
            if (!differs && i < other.CrackleCount && other.CrackleTime(i) != tail.CrackleTime(i))
                differs = true;
        }
        Assert.True(differs);
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void Cut_and_respawn_silence_the_tail_within_20_ms_and_it_does_not_come_back(string ship)
    {
        ShipCore core = CoreCatalog.For(ship);
        BoostTail tail = Started(core, true);
        Render(tail, 0.3);
        tail.Cut();
        Render(tail, 0.02);
        Assert.False(tail.Active);
        float[] after = Render(tail, 1);
        Assert.All(after, v => Assert.Equal(0f, v));

        var synth = new EngineSynth(Sr, 3, core);
        synth.TriggerBoostTail(true);
        synth.Mix(new float[(int)(0.3 * Sr)], (int)(0.3 * Sr));
        synth.ResetDrive();
        Assert.False(synth.Tail.Active);

        synth.TriggerBoostTail(true);
        synth.SetCore(core == CoreCatalog.Vector ? CoreCatalog.Blade : CoreCatalog.Vector);
        Assert.False(synth.Tail.Active);
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void Mix_with_a_tail_sounding_does_not_allocate(string ship)
    {
        var synth = new EngineSynth(Sr, 3, CoreCatalog.For(ship)) { SpeedRatio = 0.9f, Accelerate = true };
        var buf = new float[EngineSynth.BlockSize * 2];
        int w = 0;
        JitWarmup.Run(() => { if (w++ % 300 == 0) synth.TriggerBoostTail(w % 600 == 1); synth.Mix(buf, buf.Length); });
        synth.TriggerBoostTail(true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
            synth.Mix(buf, buf.Length);
        Assert.True(synth.Tail.Active);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void Without_a_tail_the_synth_output_does_not_change(string ship)
    {
        // Una cola que ni empieza (cancelación con la cola corta apagada) no toca nada: misma salida muestra a muestra
        var a = new EngineSynth(Sr, 3, CoreCatalog.For(ship)) { SpeedRatio = 0.8f, Accelerate = true, BoostActive = true };
        var b = new EngineSynth(Sr, 3, CoreCatalog.For(ship)) { SpeedRatio = 0.8f, Accelerate = true, BoostActive = true };
        b.Recipe.TailShortOnCancel = false;
        var x = new float[(int)Sr];
        var y = new float[(int)Sr];
        a.Mix(x, x.Length);
        b.Mix(y, y.Length);
        a.BoostActive = b.BoostActive = false;
        b.TriggerBoostTail(false);
        a.Mix(x, x.Length);
        b.Mix(y, y.Length);
        Assert.Equal(x, y);
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void The_three_tails_stay_finite_and_within_one_from_rate_0_8_to_1_2(string ship)
    {
        foreach (double rate in new[] { 0.8, 1.0, 1.2 })
        {
            foreach (bool full in new[] { true, false })
            {
                BoostTail tail = Started(CoreCatalog.For(ship), full, rate);
                float[] x = Render(tail, tail.Lifetime + 0.01);
                double peak = 0;
                foreach (float v in x)
                {
                    Assert.True(float.IsFinite(v));
                    peak = Math.Max(peak, Math.Abs(v));
                }
                Assert.True(peak <= 1, $"{ship} rate {rate} full {full}: pico {peak:F3}");
                Assert.True(peak > 0.01, $"{ship} rate {rate} full {full}: casi callada ({peak:F4})");
            }
        }
    }
}
