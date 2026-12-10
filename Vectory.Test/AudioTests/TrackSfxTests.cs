using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Sonidos de la meta, el semáforo, la parrilla y los checkpoints (spec docs/circuito-meta-salida.md, 2.4 y etapa 4)
public class TrackSfxTests
{
    private const double Rate = 48000;

    [Fact]
    public void The_fft_convolution_matches_the_direct_one()
    {
        var rev = new TrackSfxReverb(8000, 7);
        var rng = new Random(3);
        int n = 300;
        var sl = new double[n];
        var sr = new double[n];
        for (int i = 0; i < n; i++)
        {
            sl[i] = rng.NextDouble() * 2 - 1;
            sr[i] = i < 50 ? 0 : rng.NextDouble() * 2 - 1;
        }
        int m = n + rev.Length - 1;
        var ol = new double[m];
        var or = new double[m];
        rev.Convolve(sl, sr, n, ol, or);

        // La respuesta: un impulso en cada canal la devuelve × Scale
        var il = new double[m];
        var ir = new double[m];
        var imp = new double[1] { 1 };
        rev.Convolve(imp, imp, 1, il, ir);
        foreach (int k in new[] { 0, 37, 512, 9000, m - 1 })
        {
            double dl = 0, dr = 0;
            for (int j = 0; j < n; j++)
            {
                int h = k - j;
                if (h < 0 || h >= rev.Length)
                    continue;
                dl += sl[j] * il[h];
                dr += sr[j] * ir[h];
            }
            Assert.Equal(dl, ol[k], 6);
            Assert.Equal(dr, or[k], 6);
        }
    }

    [Fact]
    public void The_reverb_is_normalized_like_web_audio()
    {
        var rev = new TrackSfxReverb(44100, 11);
        // Ruido uniforme (RMS 1/√3) × (1 − x)³ (RMS √(1/7)): escala ≈ 0,00125893 / 0,2182
        Assert.InRange(rev.Scale, 0.0057, 0.0059);
    }

    // Stab de la franja de cresta (spec docs/circuito-cresta.md, 5): el eco va primero a la izquierda (0,14 s) y luego a
    // la derecha (0,28 s)
    [Fact]
    public void The_crest_stab_echo_goes_left_then_right()
    {
        var rev = new TrackSfxReverb(Rate, 5);
        TrackSfxSound s = TrackSfxSynth.Stab(rev, 1.0);

        static double Energy(float[] x, double from, double to)
        {
            double e = 0;
            for (int i = (int)(from * Rate); i < (int)(to * Rate); i++)
                e += x[i] * x[i];
            return e;
        }

        Assert.True(Energy(s.Left, 0.17, 0.26) > 4 * Energy(s.Right, 0.17, 0.26));
        Assert.True(Energy(s.Right, 0.31, 0.40) > 4 * Energy(s.Left, 0.31, 0.40));
    }

    [Fact]
    public void Every_sound_renders_finite_audible_and_with_its_reverb_tail()
    {
        var bank = new TrackSfxBank(Rate, new TrackSfxVolumes(), true, 6.0, 5, threaded: false);
        Assert.True(bank.Complete);
        foreach (TrackSfxKind kind in Enum.GetValues<TrackSfxKind>())
        {
            Assert.True(bank.TryGet(kind, out TrackSfxSound s), kind.ToString());
            double peak = 0;
            for (int i = 0; i < s.Length; i++)
            {
                Assert.True(float.IsFinite(s.Left[i]) && float.IsFinite(s.Right[i]), kind.ToString());
                peak = Math.Max(peak, Math.Max(Math.Abs(s.Left[i]), Math.Abs(s.Right[i])));
            }
            Assert.InRange(peak, 0.01, 1.5);
        }
        // El zumbido dura toda la previa y su «fump» y cola llegan pasado el GO
        Assert.True(bank.TryGet(TrackSfxKind.GridHum, out TrackSfxSound hum));
        Assert.True(hum.Length > 6.5 * Rate);
    }

    [Fact]
    public void Each_telemetry_is_different_and_the_next_one_is_ready()
    {
        var bank = new TrackSfxBank(Rate, new TrackSfxVolumes(), false, 0, 9, threaded: false);
        Assert.False(bank.TryGet(TrackSfxKind.GridHum, out _));
        Assert.True(bank.TryGet(TrackSfxKind.Telemetry, out TrackSfxSound a));
        Assert.True(bank.TryGet(TrackSfxKind.Telemetry, out TrackSfxSound b));
        Assert.NotSame(a, b);
        bool differ = false;
        for (int i = 0; i < Math.Min(a.Length, b.Length) && !differ; i++)
            differ = a.Left[i] != b.Left[i];
        Assert.True(differ);
    }

    [Fact]
    public void The_player_waits_its_delay_starts_at_its_offset_and_frees_the_voice()
    {
        var s = new TrackSfxSound(new float[] { 1, 2, 3, 4 }, new float[] { 1, 2, 3, 4 }, 4);
        var p = new TrackSfxPlayer(1000);
        p.Play(s, 0.002);       // 2 muestras de espera
        p.Play(s, 0, 0.003);    // empieza por la 4.ª
        var l = new float[4];
        var r = new float[4];
        Assert.True(p.Mix(l, r, 4));
        Assert.Equal(new float[] { 4, 0, 1, 2 }, l);
        Assert.Equal(1, p.Active);
        Array.Clear(l);
        Array.Clear(r);
        p.Mix(l, r, 4);
        Assert.Equal(new float[] { 3, 4, 0, 0 }, l);
        Assert.Equal(0, p.Active);
        Assert.False(p.Mix(l, r, 4));
    }
}
