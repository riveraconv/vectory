using System;
using System.Numerics;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Rivales con el núcleo de su nave (spec docs/sonido-3-motores-naves.md, 9: pruebas 18 y 19; las del sintetizador de
// rival, docs/sonido-1b-motores-sinteticos.md, 13; Doppler, distancia y soplido, 11–13 de docs/sonido-1-motor-vector.md)
// y las cuentas sueltas del sintetizador. Tu nave: EngineCoreTests, EngineLayerTests y LiftKickTests
public class EngineSynthTests
{
    private const double Sr = 44100;

    public static TheoryData<string> Ships => new() { "ship_01", "ship_02", "ship_03" };

    [Fact]
    public void The_default_rival_mix_is_the_chosen_one()
    {
        SynthMix mix = SynthMix.Default;
        Assert.Equal(1f, mix.Master);
        Assert.Equal(1.4f, mix.RivalVolume);
        Assert.Equal(5f, mix.RivalReach);
        Assert.Equal((0.5f, 0.3f, true), (mix.RivalIdleLevel, mix.RivalIdleSpeed, mix.RivalGroup));
    }

    // 1b · 3
    [Theory]
    [InlineData(0.001)]
    [InlineData(0.005)]
    [InlineData(0.02)]
    public void Blep_is_zero_at_mid_phase(double dt)
    {
        Assert.Equal(0, SynthMath.Blep(0.5, dt));
    }

    // 1b · 4
    [Fact]
    public void A_low_pass_keeps_low_tones_and_cuts_high_ones()
    {
        Assert.True(LowPassGain(100) > 0.95);
        Assert.True(LowPassGain(8000) < Math.Pow(10, -30.0 / 20));
    }

    // 18
    [Theory]
    [MemberData(nameof(Ships))]
    public void A_rival_synth_with_its_ship_core_is_finite_bounded_and_audible_nearby(string ship)
    {
        foreach (bool gas in new[] { false, true })
        {
            for (double s = 0; s <= 1.2501; s += 0.25)
            {
                RivalEngineSynth rival = NewRival(21, (float)s, gas, 20f, ship);
                rival.BoostActive = gas && s >= 1;
                rival.DopplerTarget = 1.3f;
                rival.RelativeSpeed = 60f;
                rival.Cockpit = s > 0.6;
                RunRival(rival, 0.3);
                AssertFiniteBoundedAudible(RunRival(rival, 0.3), $"{ship} s={s} gas={gas}");
            }
        }
    }

    // 18
    [Theory]
    [MemberData(nameof(Ships))]
    public void A_rival_beyond_400_m_is_silent(string ship)
    {
        RivalEngineSynth rival = NewRival(4, 1f, true, 401f, ship);
        foreach (float v in RunRival(rival, 0.5))
            Assert.Equal(0f, v);
        Assert.True(rival.Silent);

        rival.Distance = 399f;
        Assert.Contains(RunRival(rival, 0.5), v => v != 0f);
        Assert.False(rival.Silent);
    }

    [Fact]
    public void A_rival_sounds_with_the_core_of_its_ship()
    {
        Assert.Same(CoreCatalog.Blade, NewRival(1, 0f, false, 20f, "ship_02").Core);
        Assert.Same(CoreCatalog.Hammer, NewRival(1, 0f, false, 20f, "ship_03").Core);
        Assert.Same(CoreCatalog.Vector, new RivalEngineSynth(Sr, 1, 1.0).Core);
    }

    // 9: el tono es el de 4.1 con su velocidad y su gas (sin bajón ni bamboleo)
    [Fact]
    public void The_rival_pitch_follows_the_recipe_with_its_speed_and_gas()
    {
        RivalEngineSynth rival = NewRival(5, 0.8f, true, 20f);
        rival.TopKmh = 411.8f;
        RunRival(rival, 3);
        Assert.Equal(1, rival.Gas, 3);
        double expected = CoreMath.PitchRate(0.8 * 411.8, 411.8, rival.Gas, 0, rival.Recipe);
        Assert.Equal(expected, rival.Rate, 3);
        Assert.Equal(CoreMath.Cutoff(rival.Core, rival.Gas, 0, false, rival.Recipe), rival.CoreCutoff, 0);
        Assert.Equal(900 + 1400 * 0.8, rival.ThrustFrequency, 0);
    }

    [Fact]
    public void A_rival_at_the_top_fades_like_your_ship_and_the_boost_lifts_it()
    {
        RivalEngineSynth rival = NewRival(5, 1f, true, 20f);
        RunRival(rival, 2);
        Assert.Equal(0.5, rival.TopFade, 2);
        rival.BoostActive = true;
        RunRival(rival, 3);
        Assert.True(rival.TopFade > 0.999);
    }

    [Fact]
    public void A_rival_detune_is_between_095_and_107()
    {
        var rng = new Random(3);
        for (int i = 0; i < 200; i++)
            Assert.InRange(RivalEngineSynth.RandomDetune(rng), 0.95, 1.07);
    }

    // 19
    [Fact]
    public void The_rival_doppler_follows_its_target_at_12_per_second()
    {
        RivalEngineSynth rival = NewRival(2, 0.5f, true, 30f);
        rival.DopplerTarget = 1.5f;
        RunRival(rival, 0.5);
        Assert.InRange(rival.Doppler, 1.49, 1.5);
        Assert.InRange(rival.WhooshFrequency, 1300, 1350);
    }

    [Fact]
    public void A_rival_respawn_drops_its_drive()
    {
        RivalEngineSynth rival = NewRival(2, 0.9f, true, 30f);
        rival.BoostActive = true;
        RunRival(rival, 0.5);
        rival.ResetDrive();
        Assert.Equal(0, rival.Gas);
        Assert.Equal(0, rival.Boost);
    }

    // 19 (pruebas 11–13 de la spec 1)
    [Fact]
    public void Doppler_rises_when_closing_and_drops_when_moving_away()
    {
        Vector3 here = Vector3.Zero, ahead = new(0, 0, -50);
        Assert.Equal(443f / 343f, RivalSoundMath.Doppler(here, new Vector3(0, 0, -100), ahead, Vector3.Zero), 4);
        Assert.Equal(343f / 393f, RivalSoundMath.Doppler(here, Vector3.Zero, ahead, new Vector3(0, 0, -50)), 4);
        Assert.Equal(1.6f, RivalSoundMath.Doppler(here, new Vector3(0, 0, -900), ahead, Vector3.Zero));
        Assert.Equal(0.6f, RivalSoundMath.Doppler(here, new Vector3(0, 0, 900), ahead, Vector3.Zero));
        Assert.Equal(1f, RivalSoundMath.Doppler(here, Vector3.One, here, Vector3.Zero));
    }

    [Theory]
    [InlineData(0f, 17400f)]
    [InlineData(25f, 8900f)]
    [InlineData(500f, 1209.5f)]
    public void The_distance_filter_closes_with_distance(float d, float hz)
    {
        Assert.Equal(hz, RivalSoundMath.DistanceCutoff(d), 0);
    }

    [Fact]
    public void The_whoosh_is_only_heard_close_and_fast()
    {
        Assert.Equal(0.25f, RivalSoundMath.WhooshGain(50f, 7f), 5);
        Assert.True(RivalSoundMath.WhooshGain(50f, 70f) < 0.005f);
        Assert.Equal(0.125f, RivalSoundMath.WhooshGain(25f, 7f), 5);
    }

    private static void AssertFiniteBoundedAudible(float[] output, string what)
    {
        double sum = 0;
        foreach (float v in output)
        {
            Assert.False(float.IsNaN(v), what);
            Assert.InRange(v, -1f, 1f);
            sum += v * (double)v;
        }
        double rms = Math.Sqrt(sum / output.Length);
        Assert.True(rms > 0.01, $"{what}: rms {rms}");
    }

    private static RivalEngineSynth NewRival(int seed, float s, bool gas, float distance, string ship = "ship_01") =>
        new(Sr, seed, 1.0, CoreCatalog.For(ship)) { SpeedRatio = s, Accelerate = gas, Distance = distance };

    private static float[] RunRival(RivalEngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

    private static double LowPassGain(double hz)
    {
        var lp = new Biquad();
        lp.Set(BiquadType.LowPass, 1000, 0.707, 0, Sr);
        int n = (int)Sr;
        double inSum = 0, outSum = 0;
        for (int i = 0; i < n; i++)
        {
            double x = Math.Sin(2 * Math.PI * hz * i / Sr);
            double y = lp.Process(x);
            if (i >= n / 2)
            {
                inSum += x * x;
                outSum += y * y;
            }
        }
        return Math.Sqrt(outSum / inSum);
    }
}
