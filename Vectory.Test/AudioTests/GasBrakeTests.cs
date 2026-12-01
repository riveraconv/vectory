using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Soltar gas y frenar (spec docs/sonido-2-gas-freno.md, 10): eventos y sonido al soltar, pruebas 1–7
public class GasBrakeTests
{
    private const double Sr = 44100;
    private const float Dt = 1f / 60f;

    private static GasBrakeInput Input(bool gas, float s, bool brake = false) =>
        new() { Gas = gas, Brake = brake, SpeedRatio = s, Nozzles = 2 };

    // Pisa un frame y suelta el siguiente
    private static GasBrakeEvents Lift(float s, GasBrakeSettings settings, SynthRandom rng)
    {
        var ev = new GasBrakeEvents();
        ev.Update(Dt, Input(true, s), settings, rng);
        ev.Update(Dt, Input(false, s), settings, rng);
        return ev;
    }

    // 1
    [Fact]
    public void Lifting_above_the_minimum_speed_opens_the_pop_window_and_blows()
    {
        var settings = new GasBrakeSettings();
        GasBrakeEvents ev = Lift(0.9f, settings, new SynthRandom(1));
        Assert.Equal(MathF.Exp(-Dt / 0.6f), ev.LiftWindow, 5);   // 1, ya con el primer frame de caída
        Assert.True(ev.HasBlow);
        Assert.Equal(0.9f, ev.BlowSpeed);

        GasBrakeEvents slow = Lift(0.3f, settings, new SynthRandom(1));
        Assert.Equal(0f, slow.LiftWindow);
        Assert.False(slow.HasBlow);
        Assert.False(slow.HasPop);
    }

    // 2
    [Fact]
    public void Pressing_again_cuts_the_pops_at_once()
    {
        var settings = new GasBrakeSettings();
        var rng = new SynthRandom(1);
        GasBrakeEvents ev = Lift(0.9f, settings, rng);
        ev.Update(Dt, Input(false, 0.9f), settings, rng);
        Assert.True(ev.LiftWindow > 0.9f);
        ev.Update(Dt, Input(true, 0.9f), settings, rng);
        Assert.Equal(0f, ev.LiftWindow);
        Assert.False(ev.HasPop);
    }

    private static int[] PopFrames(int seed, LiftSound mode)
    {
        var settings = new GasBrakeSettings { Lift = mode };
        var rng = new SynthRandom(seed);
        GasBrakeEvents ev = Lift(1f, settings, rng);
        var frames = new System.Collections.Generic.List<int>();
        for (int i = 0; i < 180; i++)
        {
            ev.Update(Dt, Input(false, 1f), settings, rng);
            if (ev.HasPop)
                frames.Add(i);
        }
        return frames.ToArray();
    }

    // 3
    [Fact]
    public void With_a_fixed_seed_the_pops_fall_on_the_same_frames_and_never_without_pops()
    {
        int[] a = PopFrames(7, LiftSound.Both);
        Assert.True(a.Length >= 5, $"solo {a.Length} golpes");
        Assert.Equal(a, PopFrames(7, LiftSound.Both));
        Assert.Equal(a, PopFrames(7, LiftSound.Pops));
        Assert.Empty(PopFrames(7, LiftSound.Blow));
        Assert.Empty(PopFrames(7, LiftSound.None));
        // Cada vez más espaciados: más golpes en el primer medio segundo que en el siguiente
        Assert.True(Array.FindAll(a, f => f < 30).Length > Array.FindAll(a, f => f >= 30 && f < 60).Length);
    }

    // 4
    [Fact]
    public void Each_pop_has_its_strength_pitch_and_a_valid_nozzle()
    {
        var settings = new GasBrakeSettings();
        bool[] nozzles = new bool[2];
        int count = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            var rng = new SynthRandom(seed);
            GasBrakeEvents ev = Lift(1f, settings, rng);
            for (int i = 0; i < 120; i++)
            {
                ev.Update(Dt, Input(false, 1f), settings, rng);
                if (!ev.HasPop)
                    continue;
                count++;
                Assert.InRange(ev.Pop.Strength, 0.5f, 1f);
                Assert.InRange(ev.Pop.Pitch, 110f, 260f);
                Assert.InRange(ev.Pop.Nozzle, 0, 1);
                nozzles[ev.Pop.Nozzle] = true;
            }
        }
        Assert.True(count > 100);
        Assert.All(nozzles, Assert.True);
    }

    private static EngineSynth QuietSynth()
    {
        var synth = new EngineSynth(Sr, 3);
        for (int i = 0; i < SynthLayer.Count; i++)
            synth.Layers[i] = false;   // solo lo nuevo
        return synth;
    }

    private static float Peak(EngineSynth synth, double seconds)
    {
        int frames = (int)(seconds * Sr);
        var buf = new float[frames];
        synth.Mix(buf, frames);
        float peak = 0;
        foreach (float x in buf)
            peak = Math.Max(peak, Math.Abs(x));
        return peak;
    }

    // 5
    [Fact]
    public void The_rev_dip_drops_the_engines_six_percent_without_gas()
    {
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = 1f };
        Peak(synth, 2);
        Assert.Equal(0.94, synth.PitchDip, 3);

        synth.Accelerate = true;
        Peak(synth, 1);
        Assert.Equal(1, synth.PitchDip, 3);

        synth.Accelerate = false;
        synth.GasBrake.RevDip = false;
        Peak(synth, 2);
        Assert.Equal(1, synth.PitchDip);
    }

    // 6
    [Fact]
    public void A_pop_and_a_blow_sound_and_fade_and_nothing_sounds_without_events()
    {
        EngineSynth synth = QuietSynth();
        Peak(synth, 0.5);
        Assert.Equal(0f, Peak(synth, 0.5));

        synth.TriggerPop(1, 150);
        Assert.True(Peak(synth, 0.3) > 0.1);
        Assert.True(Peak(synth, 0.2) < 0.001);

        synth.TriggerBlow(1);
        Assert.True(Peak(synth, 0.3) > 0.1);
        Peak(synth, 1.7);
        Assert.True(Peak(synth, 0.2) < 0.01);
    }

    // 7
    [Fact]
    public void Paused_nothing_happens()
    {
        var settings = new GasBrakeSettings();
        var rng = new SynthRandom(1);
        var ev = new GasBrakeEvents();
        ev.Update(Dt, Input(true, 1f, true), settings, rng);
        float window = ev.LiftWindow, brake = ev.BrakeStrength, beat = ev.BeatPhase;
        ev.Update(0f, Input(false, 1f, false), settings, rng);
        Assert.False(ev.HasPop);
        Assert.False(ev.HasBlow);
        Assert.Equal((window, brake, beat), (ev.LiftWindow, ev.BrakeStrength, ev.BeatPhase));
        // Al volver, soltar sigue contando como soltar
        ev.Update(Dt, Input(false, 1f), settings, rng);
        Assert.True(ev.HasBlow);
    }

    // 7 · recolocación
    [Fact]
    public void Respawning_clears_the_pops_the_braking_and_the_blow()
    {
        var settings = new GasBrakeSettings();
        var rng = new SynthRandom(1);
        GasBrakeEvents ev = Lift(1f, settings, rng);
        ev.Update(Dt, Input(false, 1f, true), settings, rng);
        ev.Reset();
        Assert.Equal((0f, 0f, false, false), (ev.LiftWindow, ev.BrakeStrength, ev.HasPop, ev.HasBlow));

        var synth = QuietSynth();
        synth.TriggerPop(1, 150);
        synth.TriggerBlow(1);
        synth.ResetDrive();
        Assert.Equal(0f, Peak(synth, 0.1));
    }

    private static GasBrakeEvents Run(GasBrakeSettings settings, GasBrakeInput input, float seconds, GasBrakeEvents? ev = null)
    {
        ev ??= new GasBrakeEvents();
        var rng = new SynthRandom(1);
        for (float t = 0; t < seconds; t += Dt)
            ev.Update(Dt, input, settings, rng);
        return ev;
    }

    // 8
    [Fact]
    public void The_braking_strength_rises_braking_and_falls_releasing_or_stopped()
    {
        var settings = new GasBrakeSettings();
        GasBrakeEvents ev = Run(settings, Input(false, 0.5f, true), 1f);
        Assert.True(ev.BrakeStrength > 0.99f);
        // Sube más deprisa (τ 0,12) que baja (τ 0,25)
        GasBrakeEvents rise = Run(settings, Input(false, 0.5f, true), 0.12f);
        Run(settings, Input(false, 0.5f, false), 0.12f, ev);
        Assert.True(rise.BrakeStrength > 1 - ev.BrakeStrength);
        Run(settings, Input(false, 0.5f, false), 2f, ev);
        Assert.True(ev.BrakeStrength < 0.01f);

        GasBrakeEvents stopped = Run(settings, Input(false, 0.01f, true), 2f);
        Assert.Equal(0f, stopped.BrakeStrength);
    }

    // 9
    [Theory]
    [InlineData(0f, 0.0)]
    [InlineData(1f, 0.7)]
    public void The_air_brake_gain_grows_with_speed(float s, double expected)
    {
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = s, BrakeStrength = 1f };
        Peak(synth, 1);
        Assert.Equal(expected, synth.AirBrakeGain, 3);

        synth.GasBrake.Brake = BrakeSound.Magnetic;
        Peak(synth, 0.1);
        Assert.Equal(0, synth.AirBrakeGain);
    }

    // 10
    [Fact]
    public void The_magnetic_intensity_needs_its_mode_and_beats_between_half_and_one()
    {
        var air = new GasBrakeSettings { Brake = BrakeSound.Air };
        GasBrakeEvents ev = Run(air, Input(false, 1f, true), 1f);
        Assert.Equal(0f, ev.Magnetic);

        var magnetic = new GasBrakeSettings { Brake = BrakeSound.Magnetic };
        ev = Run(magnetic, Input(false, 1f, true), 1f);
        float min = 1, max = 0;
        var rng = new SynthRandom(1);
        for (int i = 0; i < 120; i++)
        {
            ev.Update(Dt, Input(false, 1f, true), magnetic, rng);
            min = Math.Min(min, ev.Magnetic);
            max = Math.Max(max, ev.Magnetic);
        }
        Assert.InRange(min, 0.5f, 0.55f);
        Assert.InRange(max, 0.95f, 1f);

        // Y la voz magnética del sintetizador suena solo con su modo
        EngineSynth synth = QuietSynth();
        synth.SpeedRatio = 1f;
        synth.BrakeStrength = 1f;
        synth.GasBrake.Brake = BrakeSound.Magnetic;
        Assert.True(Peak(synth, 0.5) > 0.05);
        Assert.Equal(0.25, synth.MagneticGain, 3);
        synth.GasBrake.Brake = BrakeSound.None;
        Peak(synth, 0.2);
        Assert.True(Peak(synth, 0.2) < 0.001);
    }

    // 11
    [Fact]
    public void The_synth_takes_the_beat_from_the_logic_at_each_frame()
    {
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = 1f, BrakeStrength = 1f };
        Peak(synth, 0.5);
        synth.SetBeat(0.25);
        Assert.Equal(0.25, synth.BeatPhase);
        // Dentro del frame lo avanza a 12 + 10·u vueltas por s
        synth.Mix(new float[441], 441);
        Assert.Equal(0.25 + 22 * 0.01, synth.BeatPhase, 3);
    }
}
