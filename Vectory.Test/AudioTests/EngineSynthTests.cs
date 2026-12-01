using System;
using System.Numerics;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Sintetizador con el combo 5-B fijo (spec docs/sonido-1c-motor-5b.md, 5: pruebas 1–5; las del sintetizador, 1–9 de
// docs/sonido-1b-motores-sinteticos.md, 13; Doppler, distancia y soplido, 11–13 de docs/sonido-1-motor-vector.md)
public class EngineSynthTests
{
    private const double Sr = 44100;

    // 1c · 1
    [Fact]
    public void The_catalog_has_afterburner_and_antigrav_with_their_values()
    {
        SynthVariant a = SynthCatalog.Afterburner;
        Assert.Equal(("5", "AFTERBURNER", SynthKind.Burner), (a.Key, a.Name, a.Kind));
        Assert.Equal((45.0, 180.0, 300.0, 1600.0, 0.9, 1.6, 0.85), (a.Low, a.High, a.Lp0, a.Lp1, a.Q, a.Drive, a.Gain));
        SynthVariant b = SynthCatalog.Antigrav;
        Assert.Equal(("B", "ANTIGRAV", SynthKind.Fm), (b.Key, b.Name, b.Kind));
        Assert.Equal((50.0, 200.0, 1800.0, 3600.0, 0.8, 1.5, 0.7), (b.Low, b.High, b.Lp0, b.Lp1, b.Q, b.Drive, b.Gain));
        Assert.Equal(2, Enum.GetValues<SynthKind>().Length);
    }

    // 1c · 2
    [Fact]
    public void The_default_mix_is_the_chosen_one()
    {
        SynthMix mix = SynthMix.Default;
        Assert.All(mix.Layers, Assert.True);
        Assert.Equal(0.6f, mix.Volumes[SynthLayer.Plane]);
        Assert.Equal(0.75f, mix.Volumes[SynthLayer.Ship]);
        Assert.Equal(0.7f, mix.Volumes[SynthLayer.Thruster]);
        Assert.Equal(0.5f, mix.Volumes[SynthLayer.Air]);
        Assert.Equal(1f, mix.Volumes[SynthLayer.Boost]);
        Assert.Equal(1f, mix.Volumes[SynthLayer.AntiGrav]);
        Assert.Equal(0.7f, mix.Master);
        Assert.Equal(4.8f, mix.RivalVolume);
        Assert.Equal(10f, mix.RivalReach);

        var synth = new EngineSynth(Sr, 1);
        Assert.Equal(mix.Volumes, synth.Volumes);
        Assert.Equal(mix.Master, synth.Master);
    }

    // 1b · 1
    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(0.5, 0.325)]
    [InlineData(1.0, 1.0)]
    [InlineData(1.25, 1.225)]
    public void The_pitch_curve_rises_faster_past_half_speed(double s, double expected)
    {
        Assert.Equal(expected, SynthMath.PitchCurve(s), 6);
    }

    // 1b · 2, con AFTERBURNER
    [Fact]
    public void Afterburner_goes_from_45_to_180_hz()
    {
        SynthVariant v = SynthCatalog.Afterburner;
        Assert.Equal(45, SynthMath.BaseFrequency(v, SynthMath.PitchCurve(0), 0, 0), 6);
        Assert.Equal(180, SynthMath.BaseFrequency(v, SynthMath.PitchCurve(1), 0, 0), 6);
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

    // 1b · 5
    [Fact]
    public void Same_seed_and_inputs_give_the_same_output()
    {
        float[] a = Run(NewSynth(7, 0.7f, true, true), 2);
        float[] b = Run(NewSynth(7, 0.7f, true, true), 2);
        Assert.Equal(a, b);
        Assert.Contains(a, v => v != 0f);
    }

    // 1b · 6
    [Fact]
    public void With_every_layer_off_the_output_is_exact_silence()
    {
        EngineSynth synth = NewSynth(3, 0.9f, true, true);
        Array.Fill(synth.Layers, false);
        foreach (float v in Run(synth, 1))
            Assert.Equal(0f, v);
    }

    // 1b · 7, con los dos motores
    [Theory]
    [InlineData(SynthLayer.Plane)]
    [InlineData(SynthLayer.Ship)]
    public void Each_engine_alone_is_finite_bounded_and_audible(int layer)
    {
        foreach (bool gas in new[] { false, true })
        {
            for (double s = 0; s <= 1.2501; s += 0.25)
            {
                var synth = new EngineSynth(Sr, 11 + layer);
                Array.Fill(synth.Layers, false);
                synth.Layers[layer] = true;
                synth.Volumes[layer] = 1f;
                synth.SpeedRatio = (float)s;
                synth.Accelerate = gas;
                Run(synth, 0.3);   // asentar suavizados y filtros
                AssertFiniteBoundedAudible(Run(synth, 0.3), $"layer {layer} s={s} gas={gas}");
            }
        }
    }

    // 1b · 8
    [Fact]
    public void A_paused_mix_changes_nothing()
    {
        EngineSynth synth = NewSynth(5, 0.6f, true, true);
        Run(synth, 0.2);
        double s = synth.S, thr = synth.Throttle, bon = synth.Boost, te = synth.ThrusterEnvelope, cab = synth.Cabin,
            air = synth.AirWave, flare = synth.BoostFlare, t = synth.Time;
        synth.SpeedRatio = 1.2f;
        synth.Accelerate = false;
        synth.BoostActive = false;
        synth.Cockpit = true;
        synth.Mix(new float[16], 0);
        Assert.Equal(s, synth.S);
        Assert.Equal(thr, synth.Throttle);
        Assert.Equal(bon, synth.Boost);
        Assert.Equal(te, synth.ThrusterEnvelope);
        Assert.Equal(cab, synth.Cabin);
        Assert.Equal(air, synth.AirWave);
        Assert.Equal(flare, synth.BoostFlare);
        Assert.Equal(t, synth.Time);
        Assert.Equal(0, synth.Whoosh);
    }

    // 1b · 9
    [Fact]
    public void Boost_ignites_on_and_whooshes_off()
    {
        EngineSynth synth = NewSynth(9, 0.8f, true, false);
        Run(synth, 0.1);
        Assert.Equal(0, synth.Ignition);

        synth.BoostActive = true;
        synth.Mix(new float[EngineSynth.BlockSize], EngineSynth.BlockSize);
        Assert.InRange(synth.Ignition, 0.98, 1.0);   // 1 al encender, menos lo que cae en un bloque
        Assert.Equal(0, synth.Whoosh);

        synth.BoostActive = false;
        synth.Mix(new float[EngineSynth.BlockSize], EngineSynth.BlockSize);
        Assert.InRange(synth.Whoosh, 0.99, 1.0);
    }

    [Fact]
    public void A_respawn_drops_drive_without_the_boost_whoosh()
    {
        EngineSynth synth = NewSynth(9, 0.8f, true, true);
        Run(synth, 0.5);
        synth.ResetDrive();
        Assert.Equal(0, synth.Throttle);
        Assert.Equal(0, synth.Boost);
        Assert.Equal(0, synth.ThrusterEnvelope);
        Assert.Equal(0, synth.BoostFlare);
        Run(synth, 0.1);
        Assert.Equal(0, synth.Whoosh);
    }

    [Fact]
    public void The_mix_is_copied_into_the_synth()
    {
        var mix = new SynthMix { Master = 0.4f };
        mix.Layers[SynthLayer.Air] = false;
        mix.Volumes[SynthLayer.Boost] = 1.8f;
        var synth = new EngineSynth(Sr, 1);
        synth.ApplyMix(mix);
        Assert.False(synth.Layers[SynthLayer.Air]);
        Assert.Equal(1.8f, synth.Volumes[SynthLayer.Boost]);
        Assert.Equal(0.4f, synth.Master);
    }

    // 1c · 4
    [Fact]
    public void A_rival_synth_is_finite_bounded_and_audible_nearby()
    {
        foreach (bool gas in new[] { false, true })
        {
            for (double s = 0; s <= 1.2501; s += 0.25)
            {
                RivalEngineSynth rival = NewRival(21, (float)s, gas, 20f);
                rival.DopplerTarget = 1.3f;
                rival.RelativeSpeed = 60f;
                RunRival(rival, 0.3);
                AssertFiniteBoundedAudible(RunRival(rival, 0.3), $"rival s={s} gas={gas}");
            }
        }
    }

    [Fact]
    public void A_rival_beyond_400_m_is_silent()
    {
        RivalEngineSynth rival = NewRival(4, 1f, true, 401f);
        foreach (float v in RunRival(rival, 0.5))
            Assert.Equal(0f, v);
        Assert.True(rival.Silent);

        rival.Distance = 399f;
        Assert.Contains(RunRival(rival, 0.5), v => v != 0f);
        Assert.False(rival.Silent);
    }

    [Fact]
    public void A_rival_detune_is_between_095_and_107()
    {
        var rng = new Random(3);
        for (int i = 0; i < 200; i++)
            Assert.InRange(RivalEngineSynth.RandomDetune(rng), 0.95, 1.07);
    }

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
        Assert.Equal(0, rival.Throttle);
        Assert.Equal(0, rival.Boost);
        Assert.Equal(0, rival.ThrusterEnvelope);
    }

    // 1c · 5 (pruebas 11–13 de la spec 1)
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

    private static EngineSynth NewSynth(int seed, float s, bool gas, bool boost) =>
        new(Sr, seed) { SpeedRatio = s, Accelerate = gas, BoostActive = boost };

    private static RivalEngineSynth NewRival(int seed, float s, bool gas, float distance) =>
        new(Sr, seed, 1.0, 0) { SpeedRatio = s, Accelerate = gas, Distance = distance };

    private static float[] Run(EngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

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
