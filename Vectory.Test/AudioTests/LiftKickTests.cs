using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Soltar, válvula y golpe al retomar (spec docs/sonido-3-motores-naves.md, 13: pruebas 11–17)
public class LiftKickTests
{
    private const double Sr = 44100;
    private const float Dt = 1f / 60f;

    private static EngineSynth QuietSynth(ShipCore? core = null)
    {
        var synth = new EngineSynth(Sr, 3, core);
        Array.Fill(synth.Recipe.Layers, false);
        return synth;
    }

    private static float[] Run(EngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

    private static float Peak(float[] x)
    {
        float p = 0;
        foreach (float v in x)
            p = Math.Max(p, Math.Abs(v));
        return p;
    }

    // 11: sin tono fijo, ningún pico estrecho por debajo de 300 Hz (el viejo, con su seno de 110–260 Hz, lo tenía)
    [Fact]
    public void The_pop_has_no_narrow_peak_below_300_hz()
    {
        double[] freqs = new double[41];
        double[] power = new double[41];
        for (int k = 0; k < freqs.Length; k++)
            freqs[k] = 100 + 5 * k;
        for (int seed = 1; seed <= 24; seed++)
        {
            var synth = new EngineSynth(Sr, seed);
            Array.Fill(synth.Recipe.Layers, false);
            synth.TriggerPop(1);
            float[] x = Run(synth, 0.5);
            for (int k = 0; k < freqs.Length; k++)
            {
                double re = 0, im = 0, w = 2 * Math.PI * freqs[k] / Sr;
                for (int i = 0; i < x.Length; i++)
                {
                    re += x[i] * Math.Cos(w * i);
                    im += x[i] * Math.Sin(w * i);
                }
                power[k] += re * re + im * im;
            }
        }
        for (int k = 4; k < freqs.Length - 4; k++)
        {
            double around = (power[k - 4] + power[k + 4]) / 2;
            Assert.True(power[k] < 3 * around, $"{freqs[k]} Hz: {power[k] / around:F2} × lo de alrededor");
        }
    }

    // 6.1: si llega otro golpe mientras suena uno, suenan los dos; con 6 se recicla el más viejo
    [Fact]
    public void Pops_overlap_up_to_six()
    {
        EngineSynth synth = QuietSynth();
        synth.TriggerPop(1);
        Run(synth, 0.05);
        synth.TriggerPop(0.5);
        Assert.Equal(2, synth.Pops.Active);
        for (int i = 0; i < 8; i++)
            synth.TriggerPop(1);
        Assert.Equal(PujjVoices.Max, synth.Pops.Active);
        Run(synth, 0.75);
        Assert.Equal(0, synth.Pops.Active);
    }

    // 12
    [Fact]
    public void The_blow_is_forty_percent_of_spec_two()
    {
        EngineSynth synth = QuietSynth();
        synth.TriggerBlow(0.8);
        Run(synth, 0.01);
        Assert.Equal(0.45 * (0.3 + 0.7 * 0.8) * 0.4, synth.BlowGain, 6);
    }

    // 13
    [Fact]
    public void The_valve_comes_with_the_lift_only_above_035()
    {
        var settings = new GasBrakeSettings();
        var rng = new SynthRandom(1);
        var ev = new GasBrakeEvents();
        GasBrakeInput In(bool gas, float s) => new() { Gas = gas, SpeedRatio = s, Nozzles = 2 };

        ev.Update(Dt, In(true, 0.9f), settings, rng);
        ev.Update(Dt, In(false, 0.9f), settings, rng);
        Assert.True(ev.HasValve);
        Assert.Equal(0.9f, ev.BlowSpeed);

        ev.Update(Dt, In(true, 0.3f), settings, rng);
        ev.Update(Dt, In(false, 0.3f), settings, rng);
        Assert.False(ev.HasValve);

        // Apagada no salta, aunque el soplido sí
        settings.Valve = false;
        ev.Update(Dt, In(true, 0.9f), settings, rng);
        ev.Update(Dt, In(false, 0.9f), settings, rng);
        Assert.False(ev.HasValve);
        Assert.True(ev.HasBlow);

        // Y con el soplido apagado, la válvula sí
        settings.Valve = true;
        settings.Lift = LiftSound.Pops;
        ev.Update(Dt, In(true, 0.9f), settings, rng);
        ev.Update(Dt, In(false, 0.9f), settings, rng);
        Assert.True(ev.HasValve);
        Assert.False(ev.HasBlow);
    }

    [Fact]
    public void Each_ship_uses_its_valve_and_it_ends_before_22_d()
    {
        Assert.Equal((2543.0, false, 0.0), (CoreCatalog.Vector.Valve.F0, CoreCatalog.Vector.Valve.Square, CoreCatalog.Vector.Valve.Pssh));
        Assert.Equal((3294.0, true, 0.388), (CoreCatalog.Blade.Valve.F0, CoreCatalog.Blade.Valve.Square, CoreCatalog.Blade.Valve.Pssh));
        Assert.Equal((3662.0, true, 0.271), (CoreCatalog.Hammer.Valve.F0, CoreCatalog.Hammer.Valve.Square, CoreCatalog.Hammer.Valve.Pssh));

        foreach (ShipCore core in new[] { CoreCatalog.Vector, CoreCatalog.Blade, CoreCatalog.Hammer })
        {
            EngineSynth synth = QuietSynth(core);
            synth.TriggerValve(1);
            float[] start = Run(synth, 0.3);
            Assert.True(Peak(start) > 0.05, $"{core.Name}: {Peak(start)}");
            Assert.All(start, v => Assert.False(float.IsNaN(v)));
            Assert.Equal(1, synth.Valves.Active);
            Run(synth, 2.2 * core.Valve.D - 0.3 + 0.01);
            Assert.Equal(0, synth.Valves.Active);
            Assert.Equal(0f, Peak(Run(synth, 0.1)));
        }
    }

    [Fact]
    public void The_valve_flutters()
    {
        // El aleteo de VECTOR (15 Hz, sierra): el volumen por ventanas de 10 ms sube y baja varias veces
        EngineSynth synth = QuietSynth(CoreCatalog.Vector);
        synth.TriggerValve(1);
        Run(synth, 0.06);
        float[] x = Run(synth, 0.3);
        int win = (int)(Sr * 0.01), turns = 0;
        double prev = double.NaN, prevSlope = 0;
        for (int i = 0; i + win <= x.Length; i += win)
        {
            double sum = 0;
            for (int j = i; j < i + win; j++)
                sum += x[j] * (double)x[j];
            if (!double.IsNaN(prev))
            {
                double slope = sum - prev;
                if (slope * prevSlope < 0)
                    turns++;
                prevSlope = slope;
            }
            prev = sum;
        }
        Assert.True(turns >= 6, $"{turns} cambios");
    }

    private static GasKick KickAfter(float speedKmh, params (bool gas, float seconds)[] steps)
    {
        var s = new GasBrakeSettings();
        var kick = new GasKick();
        foreach ((bool gas, float seconds) in steps)
            for (float t = 0; t < seconds - 1e-4f; t += Dt)
                kick.Update(Dt, gas, false, speedKmh, s);
        return kick;
    }

    // 14
    [Fact]
    public void The_kick_starts_pressing_from_standstill_or_after_a_full_lift_and_once_per_press()
    {
        var s = new GasBrakeSettings();
        var kick = new GasKick();
        kick.Update(Dt, true, false, 0f, s);
        Assert.True(kick.HasStart);
        Assert.False(kick.StartIsBoost);
        int starts = 0;
        for (int i = 0; i < 300; i++)
        {
            kick.Update(Dt, true, false, 200f, s);
            starts += kick.HasStart ? 1 : 0;
        }
        Assert.Equal(0, starts);

        // Soltar del todo (g < 0,05) y pisar a 200 km/h: salta
        GasKick lifted = KickAfter(200f, (true, 2f), (false, 2f));
        Assert.True(lifted.Gas < 0.05f);
        lifted.Update(Dt, true, false, 200f, s);
        Assert.True(lifted.HasStart);

        // Un toque corto (g ≥ 0,05) a 200 km/h: nada
        GasKick tap = KickAfter(200f, (true, 2f), (false, 0.5f));
        Assert.True(tap.Gas >= 0.05f);
        tap.Update(Dt, true, false, 200f, s);
        Assert.False(tap.HasStart);

        // Apagado: nunca
        s.Kick = false;
        var off = new GasKick();
        off.Update(Dt, true, false, 0f, s);
        Assert.False(off.HasStart);
    }

    // 15
    [Fact]
    public void The_boost_kick_is_longer_and_higher_above_60_kmh()
    {
        var s = new GasBrakeSettings();
        var kick = new GasKick();
        for (int i = 0; i < 120; i++)
            kick.Update(Dt, true, false, 100f, s);
        kick.Update(Dt, true, true, 100f, s);
        Assert.True(kick.HasStart);
        Assert.True(kick.StartIsBoost);
        Assert.Equal(0.8f * 1.4f * 1.5f, kick.PeakTime, 4);

        var slow = new GasKick();
        for (int i = 0; i < 120; i++)
            slow.Update(Dt, true, false, 50f, s);
        slow.Update(Dt, true, true, 50f, s);
        Assert.False(slow.HasStart);

        // Boost desde sin gas: gana el del boost
        var fromLift = new GasKick();
        fromLift.Update(Dt, true, true, 100f, s);
        Assert.True(fromLift.StartIsBoost);

        // En el sintetizador: tono × 1,5 y duración × 1,5
        EngineSynth a = QuietSynth(), b = QuietSynth();
        a.StartKick(false);
        b.StartKick(true);
        Run(a, 0.01);
        Run(b, 0.01);
        Assert.Equal(1.5, b.Kick.Rate / a.Kick.Rate, 3);
        Assert.Equal(1.5, b.Kick.Duration / a.Kick.Duration, 6);
    }

    // 16
    [Fact]
    public void Lifting_before_the_peak_cuts_without_pop_and_after_it_the_pop_came_once()
    {
        var s = new GasBrakeSettings();
        var kick = new GasKick();
        int pops = 0;
        kick.Update(Dt, true, false, 0f, s);
        for (int i = 0; i < 30; i++)
        {
            kick.Update(Dt, true, false, 0f, s);
            pops += kick.HasPop ? 1 : 0;
        }
        kick.Update(Dt, false, false, 0f, s);
        Assert.True(kick.HasCut);
        Assert.False(kick.Active);
        for (int i = 0; i < 200; i++)
        {
            kick.Update(Dt, false, false, 0f, s);
            pops += kick.HasPop ? 1 : 0;
        }
        Assert.Equal(0, pops);

        var full = new GasKick();
        full.Update(Dt, true, false, 0f, s);
        for (int i = 0; i < 300; i++)
        {
            full.Update(Dt, true, false, 0f, s);
            pops += full.HasPop ? 1 : 0;
        }
        Assert.Equal(1, pops);
    }

    [Fact]
    public void The_kick_voice_grows_to_its_peak_fades_and_a_cut_silences_it()
    {
        EngineSynth synth = QuietSynth();
        synth.GasBrake.KickEcho = 0;   // sin la cola del eco de sonido-4 (KickEchoDuckTests)
        synth.StartKick(false);
        float early = Peak(Run(synth, 0.2));
        Run(synth, 0.7);
        float nearPeak = Peak(Run(synth, 0.2));   // de 0,9 a 1,1 s (pico en 1,12)
        Assert.True(nearPeak > early, $"{early} → {nearPeak}");
        Assert.True(synth.Kick.Active);
        Assert.True(synth.Kick.Rate > 0.5);
        Run(synth, 1.12 + 5 * 0.6 - 1.1 + 0.01);
        Assert.False(synth.Kick.Active);

        synth.StartKick(false);
        Run(synth, 0.5);
        synth.CutKick();
        Run(synth, 0.11);
        Assert.False(synth.Kick.Active);
        Assert.Equal(0f, Peak(Run(synth, 0.1)));
    }

    [Fact]
    public void The_kick_starts_an_octave_below_and_ends_on_the_core_note_without_the_end_rise()
    {
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = 0.5f, Accelerate = true };
        synth.GasBrake.KickEnd = 0;   // sin la subida del final de sonido-4 (KickEchoDuckTests)
        Run(synth, 2);
        double rate = synth.Rate;
        synth.StartKick(false);
        Run(synth, 0.005);
        Assert.Equal(0.5 * rate, synth.Kick.Rate, 2);
        Run(synth, 1.12 + 5 * 0.6 - 0.1);
        Assert.Equal(rate, synth.Kick.Rate, 2);
    }

    // 17 · pausa
    [Fact]
    public void Paused_the_kick_does_not_advance()
    {
        var s = new GasBrakeSettings();
        var kick = new GasKick();
        kick.Update(Dt, true, false, 0f, s);
        kick.Update(Dt, true, false, 0f, s);
        float t = kick.Time;
        kick.Update(0f, false, false, 0f, s);
        Assert.Equal(t, kick.Time);
        Assert.True(kick.Active);
        Assert.False(kick.HasCut);

        EngineSynth synth = QuietSynth();
        synth.StartKick(false);
        synth.TriggerValve(1);
        Run(synth, 0.1);
        double kt = synth.Kick.Time;
        synth.Mix(new float[8], 0);
        Assert.Equal(kt, synth.Kick.Time);
    }

    // 17 · recolocación
    [Fact]
    public void After_a_respawn_no_voice_sounds_and_holding_the_gas_does_not_kick()
    {
        EngineSynth synth = QuietSynth();
        synth.TriggerPop(1);
        synth.TriggerBlow(1);
        synth.TriggerValve(1);
        synth.StartKick(true);
        Run(synth, 0.2);
        synth.ResetDrive();
        Assert.Equal((0, 0, false), (synth.Pops.Active, synth.Valves.Active, synth.Kick.Active));
        Assert.Equal(0f, Peak(Run(synth, 0.2)));

        var s = new GasBrakeSettings();
        var kick = new GasKick();
        kick.Update(Dt, true, false, 0f, s);
        kick.Reset();
        Assert.False(kick.Active);
        kick.Update(Dt, true, false, 0f, s);
        Assert.False(kick.HasStart);
    }
}
