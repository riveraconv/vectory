using System;
using Vectory.Audio;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.AudioTests;

// Núcleo «soplo» de tu nave (spec docs/sonido-3-motores-naves.md, 13: pruebas 1–6, más pausa y recolocación de 10)
public class EngineCoreTests
{
    private const double Sr = 44100;
    private const double Top = EngineRecipe.ReferenceTopKmh;
    private static readonly EngineRecipe Recipe = new();

    [Fact]
    public void Each_ship_has_its_core()
    {
        Assert.Same(CoreCatalog.Vector, CoreCatalog.For(ShipCatalog.Ship01));
        Assert.Same(CoreCatalog.Blade, CoreCatalog.For(ShipCatalog.Ship02));
        Assert.Same(CoreCatalog.Hammer, CoreCatalog.For(ShipCatalog.Ship03));
        Assert.Same(CoreCatalog.Vector, CoreCatalog.For("unknown"));
        Assert.Equal((270.0, 392.0, 247.0), (CoreCatalog.Vector.F0, CoreCatalog.Blade.F0, CoreCatalog.Hammer.F0));
        Assert.Equal(0.45, CoreCatalog.Hammer.Tone);
    }

    // 1
    [Fact]
    public void The_pitch_rate_goes_from_rest_to_one_and_dips_six_percent()
    {
        Assert.Equal(1 / 1.23, CoreMath.PitchRate(0, Top, 0, 0, Recipe), 4);
        Assert.Equal(1, CoreMath.PitchRate(Top, Top, 1, 0, Recipe), 6);
        Assert.Equal(0.94, CoreMath.RevDip(1, Top, Top, 0.06), 6);

        // En el sintetizador: en punta sin gas, el tono sin gas × 0,94
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = 1f };
        Run(synth, 3);
        Assert.Equal(CoreMath.PitchRate(Top, Top, 0, 0, Recipe) * 0.94, synth.Rate, 3);
        synth.Accelerate = true;
        Run(synth, 4);
        Assert.Equal(1, synth.Rate, 3);
    }

    // 2, ampliada (decisión del usuario): todo lo continuo, del 90 % a la punta, hasta la mitad
    [Theory]
    [InlineData(0, 1)]
    [InlineData(356.4, 1)]
    [InlineData(376.2, 0.75)]
    [InlineData(396, 0.5)]
    [InlineData(496, 0.5)]
    public void The_sound_fades_from_90_percent_to_the_top(double v, double expected)
    {
        Assert.Equal(expected, CoreMath.HighFade(v, Top, Recipe), 4);
    }

    [Theory]
    [InlineData(0.0, 0.5)]
    [InlineData(0.5, 0.75)]
    [InlineData(1.0, 1.0)]
    public void The_boost_lifts_the_top_fade(double b, double expected)
    {
        Assert.Equal(expected, CoreMath.TopFade(496, Top, b, Recipe), 6);
        Assert.Equal(1, CoreMath.TopFade(300, Top, b, Recipe), 6);
    }

    [Fact]
    public void Thresholds_scale_with_the_top_speed_of_each_ship()
    {
        double blade = Top * 1.04;
        Assert.Equal(1, CoreMath.HighFade(356.4 * 1.04, blade, Recipe), 6);
        Assert.Equal(0.5, CoreMath.HighFade(blade, blade, Recipe), 4);
        Assert.Equal(2.2, CoreMath.WobbleRate(200 * 1.04, blade, Recipe), 6);
        Assert.Equal(1 / 1.23, CoreMath.PitchRate(0, blade, 0, 0, Recipe), 4);
        Assert.Equal(1, CoreMath.PitchRate(blade, blade, 1, 0, Recipe), 6);
    }

    // 3
    [Fact]
    public void The_wobble_is_faster_slow_and_deeper_at_the_top()
    {
        Assert.Equal(3.6, CoreMath.WobbleRate(0, Top, Recipe), 5);
        Assert.Equal(2.2, CoreMath.WobbleRate(200, Top, Recipe), 6);
        Assert.Equal(2.2, CoreMath.WobbleRate(450, Top, Recipe), 6);
        Assert.Equal(1, CoreMath.WobbleDepth(0, Top, Recipe), 6);
        Assert.Equal(1, CoreMath.WobbleDepth(200, Top, Recipe), 6);
        Assert.Equal(1.6, CoreMath.WobbleDepth(Top, Top, Recipe), 5);
        Assert.Equal(0.4 * 0.16 * 1.6, CoreMath.WobbleGain(1.6, Recipe), 6);
        Assert.Equal(0.4 * 9 * 1.6, CoreMath.WobbleCents(1.6, Recipe), 5);
    }

    // 4
    [Fact]
    public void Two_bands_with_the_same_amp_and_different_q_sound_alike()
    {
        double narrow = BandRms(270, 14), wide = BandRms(270, 4);
        double db = 20 * Math.Log10(narrow / wide);
        Assert.InRange(db, -3, 3);
    }

    // 5
    [Fact]
    public void The_three_cores_are_finite_bounded_and_audible()
    {
        foreach (ShipCore core in new[] { CoreCatalog.Vector, CoreCatalog.Blade, CoreCatalog.Hammer })
        {
            foreach (bool gas in new[] { false, true })
            {
                for (double v = 0; v <= 496.01; v += 124)
                {
                    var synth = new EngineSynth(Sr, 11, core) { SpeedRatio = (float)(v / Top), Accelerate = gas };
                    Run(synth, 0.3);   // asentar suavizados y filtros
                    AssertFiniteBoundedAudible(Run(synth, 0.3), $"{core.Name} v={v} gas={gas}");
                }
            }
        }
    }

    // 6
    [Fact]
    public void Same_seed_and_inputs_give_the_same_output()
    {
        float[] a = Run(new EngineSynth(Sr, 7, CoreCatalog.Hammer) { SpeedRatio = 0.7f, Accelerate = true }, 1);
        float[] b = Run(new EngineSynth(Sr, 7, CoreCatalog.Hammer) { SpeedRatio = 0.7f, Accelerate = true }, 1);
        Assert.Equal(a, b);
        Assert.Contains(a, x => x != 0f);
    }

    [Fact]
    public void The_tone_is_normalized_to_peak_one()
    {
        Assert.Equal(0.857, BlowCore.ToneNorm, 3);
    }


    [Fact]
    public void Gas_and_boost_follow_their_own_times()
    {
        var synth = new EngineSynth(Sr, 1) { Accelerate = true };
        Run(synth, 0.18);
        Assert.InRange(synth.Throttle, 0.6, 0.66);   // 1 − e^−1 a los 0,18 s
        synth.Accelerate = false;
        Run(synth, 0.5);
        Assert.InRange(synth.Throttle, 0.2, 0.26);   // × e^−1 a los 0,5 s
        synth.BoostActive = true;
        Run(synth, 0.15);
        Assert.InRange(synth.Boost, 0.6, 0.66);
    }

    // 10 · pausa
    [Fact]
    public void A_paused_mix_changes_nothing()
    {
        var synth = new EngineSynth(Sr, 5) { SpeedRatio = 0.6f, Accelerate = true, BoostActive = true };
        Run(synth, 0.2);
        var before = (synth.S, synth.Throttle, synth.Boost, synth.Rate, synth.CoreGain, synth.CoreCutoff,
            synth.WobbleRateHz, synth.WobbleGain, synth.Time);
        synth.SpeedRatio = 1.2f;
        synth.Accelerate = false;
        synth.BoostActive = false;
        synth.Cockpit = true;
        synth.Mix(new float[16], 0);
        Assert.Equal(before, (synth.S, synth.Throttle, synth.Boost, synth.Rate, synth.CoreGain, synth.CoreCutoff,
            synth.WobbleRateHz, synth.WobbleGain, synth.Time));
    }

    // 10 · recolocación
    [Fact]
    public void A_respawn_drops_gas_boost_and_dip_at_once()
    {
        var synth = new EngineSynth(Sr, 9) { SpeedRatio = 0.8f, Accelerate = true, BoostActive = true };
        Run(synth, 0.5);
        synth.Accelerate = false;
        synth.BoostActive = false;
        Run(synth, 0.2);
        synth.ResetDrive();
        Assert.Equal((0.0, 0.0, 0.0), (synth.Throttle, synth.Boost, synth.Unload));
    }

    [Fact]
    public void In_the_cockpit_the_core_is_darker_and_lower()
    {
        Assert.Equal(-300, CoreMath.Cutoff(CoreCatalog.Vector, 1, 0, true, Recipe)
            - CoreMath.Cutoff(CoreCatalog.Vector, 1, 0, false, Recipe), 6);
        Assert.Equal(0.9, CoreMath.Gain(1, 1, 0, true) / CoreMath.Gain(1, 1, 0, false), 6);
        Assert.Equal(0.5, CoreMath.Gain(1, 0, 0, false), 6);
    }

    private static double BandRms(double f, double q)
    {
        var bp = new Biquad();
        bp.Set(BiquadType.BandPass, f, q, 0, Sr);
        double gain = BlowCore.BandGain(f, 1, q, Sr);
        var rng = new SynthRandom(42);
        int n = (int)(Sr * 4);
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            double y = bp.Process(0.5 * rng.NextSigned()) * gain;
            if (i >= n / 4)
                sum += y * y;
        }
        return Math.Sqrt(sum / (n - n / 4));
    }

    private static float[] Run(EngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

    private static void AssertFiniteBoundedAudible(float[] output, string what)
    {
        double sum = 0;
        foreach (float v in output)
        {
            Assert.False(float.IsNaN(v), what);
            Assert.InRange(v, -2f, 2f);   // sin saturar (sonido-4): los picos de poco más de 1 los recoge el bus Master
            sum += v * (double)v;
        }
        double rms = Math.Sqrt(sum / output.Length);
        Assert.True(rms > 0.01, $"{what}: rms {rms}");
    }
}
