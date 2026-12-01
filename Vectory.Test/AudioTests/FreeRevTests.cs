using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Revolucionar parado: con W y la nave parada, los motores suben de vueltas; con velocidad, mandan la velocidad
public class FreeRevTests
{
    private const double Sr = 44100;

    private static void Run(EngineSynth synth, double seconds)
    {
        int frames = (int)(seconds * Sr);
        synth.Mix(new float[frames], frames);
    }

    [Fact]
    public void Stopped_the_weight_is_full_and_it_fades_out_with_speed()
    {
        var r = new FreeRevSettings();
        Assert.Equal(1, FreeRevMath.Weight(0, r));
        Assert.Equal(1, FreeRevMath.Weight(0.05, r), 6);
        Assert.Equal(0.5, FreeRevMath.Weight(0.10, r), 6);
        Assert.Equal(0, FreeRevMath.Weight(0.15, r), 6);
        Assert.Equal(0.6, FreeRevMath.EngineSpeed(0, 1, r), 6);
        Assert.Equal(0.3, FreeRevMath.EngineSpeed(0.3, 1, r), 6);   // con velocidad, la real
        r.On = false;
        Assert.Equal(0, FreeRevMath.EngineSpeed(0, 1, r));
    }

    [Fact]
    public void Pressing_W_stopped_revs_up_and_releasing_falls_slower()
    {
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = 0f, Accelerate = true };
        Run(synth, 0.3);
        double up = synth.Revs;
        Assert.InRange(up, 0.6, 0.66);   // τ 0,3 s: 1 − e^−1
        Run(synth, 1.5);
        Assert.Equal(0.6, synth.EngineSpeed, 2);

        synth.Accelerate = false;
        Run(synth, 0.3);
        Assert.True(synth.Revs > 1 - up);   // baja más despacio (τ 0,6 s)
        Run(synth, 4);
        Assert.True(synth.EngineSpeed < 0.01);
    }

    [Fact]
    public void Moving_the_engines_follow_the_speed()
    {
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = 0.5f, Accelerate = true };
        Run(synth, 1);
        Assert.Equal(synth.S, synth.EngineSpeed, 6);
    }

    [Fact]
    public void Respawning_drops_the_revs()
    {
        var synth = new EngineSynth(Sr, 1) { Accelerate = true };
        Run(synth, 1);
        synth.ResetDrive();
        Assert.Equal(0, synth.Revs);
    }
}
