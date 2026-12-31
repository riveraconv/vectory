using System;
using System.Linq;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Cómo suena un rival destruido (spec docs/naves-13-destruccion.md, 17.6)
public class RivalDestroyedSoundTests
{
    private const int Sr = 48000;
    private static readonly Lazy<DestroyedSoundBank> Bank = new(() => DestroyedSoundBank.Rendered(Sr));

    private static RivalEngineSynth Synth(bool prepared, float distance = 20f)
    {
        var synth = new RivalEngineSynth(Sr, 7, 1.0) { SpeedRatio = 0.8f, Accelerate = true, Distance = distance };
        if (prepared)
            synth.PrepareDestroyed(9, Bank.Value);
        return synth;
    }

    private static float[] Run(RivalEngineSynth synth, double seconds)
    {
        var x = new float[(int)(seconds * Sr) / 256 * 256];
        var chunk = new float[256];
        for (int i = 0; i < x.Length; i += 256)
        {
            synth.Mix(chunk, 256);
            chunk.CopyTo(x, i);
        }
        return x;
    }

    private static double Rms(float[] x, double from, double to)
    {
        double s = 0;
        int a = (int)(from * Sr), b = Math.Min(x.Length, (int)(to * Sr));
        for (int i = a; i < b; i++)
            s += x[i] * (double)x[i];
        return Math.Sqrt(s / (b - a));
    }

    [Fact]
    public void A_healthy_rival_sounds_exactly_the_same_ready_to_break()
    {
        Assert.Equal(Run(Synth(false), 1), Run(Synth(true), 1));
    }

    [Fact]
    public void It_breaks_the_engine_dies_and_then_only_the_remains_sound()
    {
        RivalEngineSynth synth = Synth(true);
        Run(synth, 1);
        synth.SpeedRatio = 0f;
        synth.Accelerate = false;
        synth.Break();
        Assert.True(synth.EngineOff);
        float[] x = Run(synth, 7);
        Assert.True(Rms(x, 0, 1) > 0.02);
        Assert.Equal(0, Rms(x, 6, 7), 1e-5);

        // Un golpe, el arrastre y el fuego se oyen; al alejarse y volver no queda nada colgado
        synth.Fall(false, 1);
        Assert.True(Rms(Run(synth, 0.5), 0, 0.5) > 0.01);
        Run(synth, 3);
        synth.SetDestroyed(20, 0);
        Assert.True(Rms(Run(synth, 1), 0.5, 1) > 0.005);
        synth.Distance = 500f;
        Assert.Equal(0, Rms(Run(synth, 1), 0.5, 1));
        synth.SetDestroyed(0, 0);
        synth.Distance = 20f;
        Assert.Equal(0, Rms(Run(synth, 1), 0.5, 1), 1e-5);
    }

    // Lo que dura, con su reproductor 3D, cae como en la receta: entero hasta 13 m y luego 13 / d
    [Theory]
    [InlineData(4f)]
    [InlineData(13f)]
    [InlineData(100f)]
    public void The_steady_sounds_keep_the_distance_of_the_recipe(float distance)
    {
        const double reach = 5, far = 0.7;
        double heard = RivalEngineSynth.SteadyGain(distance, reach, far) * RivalEngineSynth.LandingDistanceGain(distance, reach, far)
            * RivalSoundMath.PlayerAttenuation(distance, reach);
        Assert.Equal(DestroyedVoice.DistanceGain(distance), heard, 1e-9);
    }

    [Fact]
    public void Nothing_is_allocated()
    {
        RivalEngineSynth synth = Synth(true);
        var chunk = new float[256];
        void Falling()
        {
            synth.Break();
            for (int i = 0; i < 400; i++)
            {
                if (i % 40 == 0)
                    synth.Fall(i % 80 == 0, 0.8);
                synth.SetDestroyed(15, 0);
                synth.FireAmount = 2f;
                synth.Mix(chunk, 256);
            }
        }
        Falling();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Falling();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.All(chunk, v => Assert.True(float.IsFinite(v)));
    }
}
