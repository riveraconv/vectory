using System;
using System.Linq;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Bucle de fuego del daño 3 (spec docs/naves-13-destruccion.md, 9)
public class FireVoiceTests
{
    private const double Sr = 48000;

    private static double Rms(float[] x, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++)
            sum += x[i] * (double)x[i];
        return Math.Sqrt(sum / (to - from));
    }

    private static float[] Run(FireVoice voice, double seconds, double amount, double factor = 1)
    {
        var x = new float[(int)(seconds * Sr)];
        for (int i = 0; i < x.Length; i += 512)
        {
            voice.Update(amount, factor);
            voice.Mix(x, i, Math.Min(512, x.Length - i));
        }
        return x;
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void The_loop_lasts_6_seconds_is_steady_and_has_no_jump(double rate)
    {
        float[] loop = FireLoop.Render(rate);
        Assert.Equal((int)(6 * rate), loop.Length);
        Assert.All(loop, v => Assert.True(float.IsFinite(v)));
        Assert.InRange(loop.Max(MathF.Abs), 0.1f, 3f);
        // El paso del final al principio, como cualquier otro
        float biggest = 0f;
        for (int i = 1; i < loop.Length; i++)
            biggest = MathF.Max(biggest, MathF.Abs(loop[i] - loop[i - 1]));
        Assert.True(MathF.Abs(loop[0] - loop[^1]) <= biggest);
        // Sin hueco ni bulto en la costura: medio segundo a cada lado, como el resto
        int half = (int)(rate / 2);
        double all = Rms(loop, 0, loop.Length);
        Assert.InRange(Rms(loop, 0, half) / all, 0.5, 2);
        Assert.InRange(Rms(loop, loop.Length - half, loop.Length) / all, 0.5, 2);
    }

    [Fact]
    public void The_level_is_the_one_of_the_spec()
    {
        var voice = new FireVoice(Sr, 1);
        float[] x = Run(voice, 8, 1);
        Assert.Equal(0.18, voice.Gain, 1e-3);
        double loop = Rms(FireLoop.For(Sr), 0, FireLoop.For(Sr).Length);
        Assert.InRange(Rms(x, (int)(2 * Sr), (int)(8 * Sr)) / loop, 0.175, 0.185);
        Run(voice, 2, 0.5);
        Assert.Equal(0.09, voice.Gain, 1e-3);
    }

    [Fact]
    public void It_comes_in_and_out_without_clicks_and_ends_in_silence()
    {
        var voice = new FireVoice(Sr, 2);
        Assert.False(voice.Active);
        Assert.All(Run(voice, 0.1, 0), v => Assert.Equal(0f, v));

        float[] on = Run(voice, 1, 1), off = Run(voice, 2, 0);
        Assert.False(voice.Active);
        Assert.All(off[^4800..], v => Assert.Equal(0f, v));
        float biggest = 0f;
        for (int i = 1; i < on.Length; i++)
            biggest = MathF.Max(biggest, MathF.Abs(on[i] - on[i - 1]));
        Assert.True(MathF.Abs(on[0]) <= biggest);
        Assert.True(MathF.Abs(off[0] - on[^1]) <= biggest);
        for (int i = 1; i < off.Length; i++)
            Assert.True(MathF.Abs(off[i] - off[i - 1]) <= 1.5f * biggest);
    }

    [Fact]
    public void Each_ship_burns_at_its_own_moment_and_doppler_is_safe()
    {
        float[] a = Run(new FireVoice(Sr, 1), 1, 1), b = Run(new FireVoice(Sr, 2), 1, 1);
        Assert.NotEqual(a[20000..20050], b[20000..20050]);
        foreach (double factor in new[] { 0.7, 1.4 })
            Assert.All(Run(new FireVoice(Sr, 3), 13, 1, factor), v => Assert.InRange(v, -1f, 1f));
    }

    [Fact]
    public void Reset_silences_it()
    {
        var voice = new FireVoice(Sr, 1);
        Run(voice, 0.5, 1);
        voice.Reset();
        Assert.False(voice.Active);
        var x = new float[512];
        Assert.False(voice.Mix(x, 0, 512));
    }
}
