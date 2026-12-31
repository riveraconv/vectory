using System;
using System.Linq;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// El motor de la nave destruida se apaga (spec docs/naves-13-destruccion.md, 5.1): solo el motor, y sin chasquido
public class EngineOffTests
{
    private const int Rate = 48000;

    private static EngineSynth Running()
    {
        var synth = new EngineSynth(Rate, 7) { SpeedRatio = 0.8f, Accelerate = true };
        synth.Mix(new float[Rate], Rate);
        return synth;
    }

    [Fact]
    public void It_fades_out_without_a_click_and_stays_off()
    {
        EngineSynth synth = Running(), on = Running();
        var normal = new float[Rate];
        on.Mix(normal, Rate);
        synth.EngineOff = true;
        var output = new float[Rate];
        synth.Mix(output, Rate);
        Assert.True(output.Take(Rate / 50).Max(MathF.Abs) > 0.01f);              // no corta de golpe
        float Step(float[] b) => Enumerable.Range(1, b.Length - 1).Max(i => MathF.Abs(b[i] - b[i - 1]));
        Assert.True(Step(output) <= Step(normal) * 1.05f);
        Assert.True(output.Skip((int)(Rate * 0.26)).All(x => x == 0f));
        synth.Accelerate = synth.BoostActive = true;                             // ya no vuelve
        synth.Mix(output, Rate);
        Assert.True(output.All(x => x == 0f));
    }

    [Fact]
    public void The_hits_are_still_heard()
    {
        EngineSynth synth = Running();
        synth.EngineOff = true;
        synth.Mix(new float[Rate], Rate);
        var hit = Enumerable.Range(0, 4800).Select(i => MathF.Sin(i * 0.05f) * 0.5f).ToArray();
        synth.PlayLanding(hit, hit.Length);
        var output = new float[4800];
        synth.Mix(output, output.Length);
        Assert.True(output.Max(MathF.Abs) > 0.1f);
    }
}
