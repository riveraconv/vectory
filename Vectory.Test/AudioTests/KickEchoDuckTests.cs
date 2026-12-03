using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Golpe al retomar el gas de sonido-4 (spec docs/sonido-4-nucleo2-firma.md, 3 y 11): más fuerte y desde el 40 %, subida de
// tono al final, eco agudo y el núcleo 2 apartado mientras suena
public class KickEchoDuckTests
{
    private const double Sr = 44100;
    private const double Tp = 0.8 * 1.4, Fade = 0.6;   // pico y difuminado del golpe normal

    private static EngineSynth QuietSynth(Action<GasBrakeSettings>? set = null)
    {
        var synth = new EngineSynth(Sr, 3);
        Array.Fill(synth.Recipe.Layers, false);
        set?.Invoke(synth.GasBrake);
        return synth;
    }

    private static float[] Run(EngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

    private static double Rms(float[] x, int from, int to)
    {
        double s = 0;
        for (int i = from; i < to; i++)
            s += x[i] * (double)x[i];
        return Math.Sqrt(s / Math.Max(1, to - from));
    }

    [Fact]
    public void The_defaults_are_the_ones_of_the_spec()
    {
        var s = new GasBrakeSettings();
        Assert.Equal((5f, 0.4f, 0.2f, 0.5f, 1f), (s.KickPeak, s.KickFrom, s.KickEnd, s.KickEcho, s.KickDuck));
    }

    // Con el mismo kv, el volumen es 5/3 del de antes en el pico y arranca en el 40 % (antes 25 %): muestra a muestra,
    // hasta el pico, la proporción es 5·(0,4 + 0,6·k) / (3·(0,25 + 0,75·k))
    [Fact]
    public void The_kick_is_five_thirds_louder_and_starts_at_forty_percent()
    {
        EngineSynth now = QuietSynth(s => s.KickEcho = 0);
        EngineSynth before = QuietSynth(s => { s.KickEcho = 0; s.KickPeak = 3; s.KickFrom = 0.25f; });
        now.StartKick(false);
        before.StartKick(false);
        float[] a = Run(now, Tp), b = Run(before, Tp);
        int checkedSamples = 0;
        for (int i = 0; i < a.Length; i++)
        {
            if (Math.Abs(b[i]) < 1e-4)
                continue;
            double k = i / Sr / Tp;
            double expected = 5 * (0.4 + 0.6 * k) / (3 * (0.25 + 0.75 * k));
            Assert.InRange(a[i] / (double)b[i], expected * 0.9999, expected * 1.0001);
            checkedSamples++;
        }
        Assert.True(checkedSamples > a.Length / 2);
    }

    [Fact]
    public void After_the_peak_the_pitch_goes_twenty_percent_above_the_core_note()
    {
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = 0.5f, Accelerate = true };
        Run(synth, 2);
        double rate = synth.Rate;
        synth.StartKick(false);
        Run(synth, Tp + 5 * Fade - 0.1);
        Assert.Equal(1.2 * rate, synth.Kick.Rate, 2);
    }

    // El eco no suena antes del pico (ni hasta que pasa su retardo de 0,13 s) y sí después; sigue tras el golpe y se apaga
    [Fact]
    public void The_echo_comes_only_after_the_peak_and_dies_out_by_itself()
    {
        EngineSynth wet = QuietSynth();
        EngineSynth dry = QuietSynth(s => s.KickEcho = 0);
        wet.StartKick(false);
        dry.StartKick(false);
        float[] a = Run(wet, Tp + 5 * Fade + 0.5), b = Run(dry, Tp + 5 * Fade + 0.5);
        var diff = new float[a.Length];
        for (int i = 0; i < a.Length; i++)
            diff[i] = a[i] - b[i];
        int echoStart = (int)((Tp + 0.13) * Sr);
        Assert.Equal(0, Rms(diff, 0, echoStart - 1));
        Assert.True(Rms(diff, echoStart, echoStart + (int)(0.5 * Sr)) > 0.002, $"{Rms(diff, echoStart, echoStart + (int)(0.5 * Sr))}");
        Assert.False(wet.Kick.Active);
        Assert.True(wet.Kick.EchoActive);
        Run(wet, 1.5);
        Assert.False(wet.Kick.EchoActive);
        Assert.Equal(0, Rms(Run(wet, 0.1), 0, (int)(0.1 * Sr)));
    }

    // Cortar antes del pico: no ha entrado nada en el eco, y el golpe se calla como antes
    [Fact]
    public void A_cut_before_the_peak_leaves_no_echo()
    {
        EngineSynth synth = QuietSynth();
        synth.StartKick(false);
        Run(synth, 0.5);
        synth.CutKick();
        Run(synth, 0.11);
        Assert.Equal(0, Rms(Run(synth, 1), 0, (int)Sr));
    }

    [Fact]
    public void Core_2_waits_for_the_kick_and_comes_back_after_it()
    {
        var synth = new EngineSynth(Sr, 2) { SpeedRatio = 0.5f, Accelerate = true };
        Run(synth, 2);
        Assert.Equal(1, synth.AntiGrav.Duck);
        synth.StartKick(false);
        Run(synth, 0.15);
        Assert.True(synth.AntiGrav.Duck < 0.01);
        Run(synth, Tp + 0.5 * Fade - 0.2);
        Assert.True(synth.AntiGrav.Duck < 0.01);   // apartado hasta tp + 0,5·fade
        Run(synth, 2.5 * Fade + 0.05);
        Assert.InRange(synth.AntiGrav.Duck, 0.95, 1);   // ~1 en tp + 3·fade

        // Con el corte, vuelve (τ 0,08)
        synth.StartKick(false);
        Run(synth, 0.3);
        Assert.True(synth.AntiGrav.Duck < 0.01);
        synth.CutKick();
        Run(synth, 0.5);
        Assert.True(synth.AntiGrav.Duck > 0.99);
    }

    // Con el boost, la espera es la del golpe largo (fade y tp × 1,5)
    [Fact]
    public void With_the_boost_core_2_waits_for_the_long_kick()
    {
        var synth = new EngineSynth(Sr, 2) { SpeedRatio = 0.5f, Accelerate = true };
        Run(synth, 1);
        synth.StartKick(true);
        Run(synth, 1.5 * (Tp + 0.5 * Fade) - 0.05);
        Assert.True(synth.AntiGrav.Duck < 0.01);
        Assert.Equal(1.5 * Fade, synth.Kick.Fade, 6);
    }

    // Sin espera ni eco: el núcleo 2 queda exactamente igual y el eco ni se calcula
    [Fact]
    public void Without_duck_and_echo_core_2_is_untouched_and_there_is_no_echo()
    {
        var synth = new EngineSynth(Sr, 2) { SpeedRatio = 0.5f, Accelerate = true };
        synth.GasBrake.KickDuck = 0;
        synth.GasBrake.KickEcho = 0;
        Run(synth, 1);
        synth.StartKick(false);
        for (int k = 0; k < 40; k++)
        {
            Run(synth, 0.1);
            Assert.Equal(1, synth.AntiGrav.Duck);
            Assert.False(synth.Kick.EchoActive);
        }
    }

    [Fact]
    public void After_a_respawn_there_is_no_echo_and_core_2_is_back()
    {
        var synth = new EngineSynth(Sr, 2) { SpeedRatio = 0.5f, Accelerate = true };
        Run(synth, 1);
        synth.StartKick(false);
        Run(synth, Tp + 0.6);
        Assert.True(synth.Kick.EchoActive);
        synth.ResetDrive();
        Assert.False(synth.Kick.EchoActive);
        Assert.Equal(1, synth.Kick.Duck);
        Assert.Equal(1, synth.AntiGrav.Duck);
        Run(synth, 0.2);
        Assert.False(synth.Kick.EchoActive);
    }

    [Fact]
    public void The_kick_with_echo_and_duck_does_not_allocate()
    {
        var synth = new EngineSynth(Sr, 2) { SpeedRatio = 0.5f, Accelerate = true };
        var buf = new float[512];
        synth.Mix(buf, buf.Length);
        int w = 0;
        JitWarmup.Run(() => { if (w++ % 60 == 0) synth.StartKick(w % 120 == 1); if (w % 60 == 40) synth.CutKick(); synth.Mix(buf, buf.Length); });
        synth.StartKick(true);
        synth.Mix(buf, buf.Length);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 400; i++)
            synth.Mix(buf, buf.Length);
        synth.CutKick();
        for (int i = 0; i < 100; i++)
            synth.Mix(buf, buf.Length);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
