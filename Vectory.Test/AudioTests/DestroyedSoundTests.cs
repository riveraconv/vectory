using System;
using System.Linq;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Sonidos de la nave destruida (spec docs/naves-13-destruccion.md, 9)
public class DestroyedSoundTests
{
    private const int Sr = 48000;
    private static readonly Lazy<DestroyedSoundBank> Bank = new(() => DestroyedSoundBank.Rendered(Sr));
    private static readonly EngineRecipe Recipe = new();

    private static DestroyedVoice Voice() => new(Sr, 5, Bank.Value);

    private static float[] Run(DestroyedVoice v, double seconds)
    {
        var x = new float[(int)(seconds * Sr) / 256 * 256];
        for (int i = 0; i < x.Length; i += 256)
            v.Mix(x, i, 256, Recipe);
        return x;
    }

    private static double Rms(ReadOnlySpan<float> x)
    {
        double s = 0;
        foreach (float v in x)
            s += v * (double)v;
        return Math.Sqrt(s / x.Length);
    }

    [Fact]
    public void The_break_lasts_32_s_does_not_clip_and_ends_in_silence()
    {
        float[] x = Bank.Value.Break;
        Assert.Equal((int)(3.2 * Sr), x.Length);
        Assert.All(x, v => Assert.InRange(v, -1f, 1f));
        Assert.True(MathF.Abs(x[0]) < 0.05f && MathF.Abs(x[^1]) < 1e-3f);
        Assert.True(Rms(x.AsSpan(0, Sr / 2)) > 4 * Rms(x.AsSpan(2 * Sr, Sr / 2)));
    }

    [Fact]
    public void The_drag_loop_has_no_jump_and_no_tone()
    {
        float[] x = Bank.Value.Drag;
        float biggest = 0f;
        for (int i = 1; i < x.Length; i++)
            biggest = MathF.Max(biggest, MathF.Abs(x[i] - x[i - 1]));
        Assert.True(MathF.Abs(x[0] - x[^1]) <= biggest);
        Assert.InRange(x.Max(MathF.Abs), 0.2f, 1f);
        // Un tono fijo se repetiría: la autocorrelación a un periodo de 60 Hz a 2 kHz sería alta
        double power = 0;
        for (int i = 0; i < Sr; i++)
            power += x[i] * (double)x[i];
        for (int lag = Sr / 250; lag < Sr / 60; lag++)
        {
            double c = 0;
            for (int i = 0; i < Sr; i += 3)
                c += 3 * x[i] * (double)x[i + lag];
            Assert.True(Math.Abs(c / power) < 0.5, $"{Sr / lag} Hz: {c / power:0.00}");
        }
    }

    [Fact]
    public void The_drag_follows_the_speed_and_goes_quiet()
    {
        double Level(double speed)
        {
            DestroyedVoice v = Voice();
            v.Break(new EngineRecipe { BreakVolume = 0f, DyingEngineVolume = 0f });
            v.Set(speed, 0, 5);
            Run(v, 1);
            return v.DragGain;
        }
        Assert.Equal(0, Level(0.5));
        Assert.Equal(0.95 * 13 / 26, Level(13), 0.01);
        Assert.Equal(0.95, Level(60), 0.01);
    }

    [Fact]
    public void The_engine_winds_down_and_stops_for_good_without_a_click()
    {
        Assert.Equal(430, DyingEngineVoice.Pitch(0), 3);
        Assert.Equal(150, DyingEngineVoice.Pitch(1.1), 3);
        Assert.Equal(34, DyingEngineVoice.Pitch(3.4), 3);
        var engine = new DyingEngineVoice(Sr, 3);
        engine.Start();
        var x = new float[5 * Sr / 128 * 128];
        for (int i = 0; i < x.Length; i += 128)
            engine.Mix(x, i, 128, 1);
        Assert.False(engine.Active);
        Assert.All(x, v => Assert.InRange(v, -0.9f, 0.9f));
        Assert.True(MathF.Abs(x[0]) < 0.01f);
        Assert.True(Rms(x.AsSpan(Sr / 5, Sr / 5)) > 10 * Rms(x.AsSpan(4 * Sr, Sr / 4)));
        Assert.All(x[^(Sr / 4)..], v => Assert.Equal(0f, v));
        Assert.True(MathF.Abs(x[(int)(4.49 * Sr)]) < 2e-3f);
    }

    [Fact]
    public void The_fire_goes_from_024_to_059_and_drops_with_the_notice()
    {
        Assert.Equal(0.24, DestroyedVoice.FireVolume(0, false), 6);
        Assert.Equal(0.59, DestroyedVoice.FireVolume(3, false), 6);
        Assert.Equal(0.4425, DestroyedVoice.FireVolume(9, true), 6);
    }

    [Fact]
    public void Metal_only_creaks_once_stopped_every_14_to_46_s()
    {
        DestroyedVoice v = Voice();
        v.Break(Recipe);
        v.Set(20, 0, 5);
        Run(v, 10);
        Assert.Equal(0, v.CreaksOut);
        v.Set(0, 3, 5);
        Run(v, 60);
        Assert.InRange(v.CreaksOut, 13, 43);
    }

    [Fact]
    public void Silent_until_it_breaks_and_after_a_reset()
    {
        DestroyedVoice v = Voice();
        var x = new float[256];
        Assert.False(v.Mix(x, 0, 256, Recipe));
        v.Break(Recipe);
        Assert.True(v.Mix(x, 0, 256, Recipe));
        v.Reset();
        Assert.False(v.Mix(x, 0, 256, Recipe));
    }

    [Fact]
    public void Playing_does_not_allocate()
    {
        DestroyedVoice v = Voice();
        var x = new float[256];
        long Fall()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            v.Break(Recipe);
            for (int i = 0; i < 2000; i++)
            {
                if (i % 25 == 0 && i < 600)
                    v.Hit(i % 50 == 0, 0.7, Recipe);
                v.Set(i < 800 ? 40 : 0, i < 800 ? 0 : 3, 10);
                v.Mix(x, 0, 256, Recipe);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Fall();
        Assert.Equal(0, Fall());
    }
}
