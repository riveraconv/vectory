using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Cola del boost de los rivales (spec docs/sonido-6-cola-boost.md, 5 y 8)
public class RivalBoostTailTests
{
    private const double Sr = 44100;
    private const int N = EngineSynth.BlockSize;

    public static TheoryData<string> Ships => new() { "ship_01", "ship_02", "ship_03" };

    private static RivalEngineSynth NewRival(string ship = "ship_01", double detune = 1.0, float distance = 10f) =>
        new(Sr, 9, detune, CoreCatalog.For(ship)) { SpeedRatio = 0.9f, Accelerate = true, Distance = distance };

    private static float[] Run(RivalEngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

    [Fact]
    public void Each_rival_plays_the_tail_of_its_ship_at_0_87_full_or_short()
    {
        Assert.Equal(0.87f, new SynthMix().RivalTail);
        foreach (string ship in new[] { "ship_01", "ship_02", "ship_03" })
        {
            RivalEngineSynth rival = NewRival(ship);
            Run(rival, 0.5);
            rival.TriggerBoostTail(true);
            Assert.False(rival.Tail.Active);   // empieza en el bloque siguiente
            Run(rival, N / Sr);
            ShipCore core = CoreCatalog.For(ship);
            int k = (int)core.Tail;
            var r = new EngineRecipe();
            Assert.True(rival.Tail.Active);
            Assert.Equal(core.Tail, rival.Tail.Voice);
            Assert.Equal(0.87 * r.TailLevel[k], rival.Tail.Amplitude, 5);
            Assert.Equal(r.TailDur[k], rival.Tail.Duration, 5);

            rival.TriggerBoostTail(false);
            Run(rival, N / Sr);
            Assert.Equal(0.87 * r.TailLevel[k] * 0.75, rival.Tail.Amplitude, 5);
            Assert.Equal(r.TailDur[k] * 0.5, rival.Tail.Duration, 5);
        }

        RivalEngineSynth quiet = NewRival();
        quiet.Recipe.TailShortOnCancel = false;
        quiet.TriggerBoostTail(false);
        Run(quiet, 0.1);
        Assert.False(quiet.Tail.Active);
    }

    // 5
    [Theory]
    [MemberData(nameof(Ships))]
    public void With_a_doppler_of_1_2_every_start_frequency_is_1_2_times(string ship)
    {
        RivalEngineSynth still = NewRival(ship), closing = NewRival(ship);
        closing.DopplerTarget = 1.2f;
        Run(still, 2);
        Run(closing, 2);
        still.TriggerBoostTail(true);
        closing.TriggerBoostTail(true);
        Run(still, N / Sr);
        Run(closing, N / Sr);
        Assert.Equal(1.2, closing.Tail.StartFrequency / still.Tail.StartFrequency, 3);
        Assert.Equal(1.2, closing.Tail.FrequencyA / still.Tail.FrequencyA, 3);
        Assert.Equal(1.2, closing.Tail.FrequencyB / still.Tail.FrequencyB, 3);
        if (ship != "ship_01")
            Assert.Equal(1.2, closing.Tail.SawFrequency / still.Tail.SawFrequency, 3);

        // El Doppler queda fijo durante la cola aunque cambie después
        double f = closing.Tail.StartFrequency;
        closing.DopplerTarget = 0.8f;
        Run(closing, 0.5);
        Assert.Equal(f, closing.Tail.StartFrequency);
    }

    [Fact]
    public void The_note_follows_the_rival_detune()
    {
        RivalEngineSynth a = NewRival("ship_03"), b = NewRival("ship_03", 1.05);
        Run(a, 1);
        Run(b, 1);
        a.TriggerBoostTail(true);
        b.TriggerBoostTail(true);
        Run(a, N / Sr);
        Run(b, N / Sr);
        Assert.Equal(1.05, b.Tail.StartFrequency / a.Tail.StartFrequency, 3);
    }

    [Fact]
    public void Beyond_400_m_there_is_no_tail_and_crossing_cuts_it()
    {
        RivalEngineSynth far = NewRival(distance: 500f);
        far.TriggerBoostTail(true);
        Run(far, 0.1);
        Assert.False(far.Tail.Active);
        far.Distance = 10f;
        Run(far, 0.1);
        Assert.False(far.Tail.Active);   // el disparo de lejos no queda pendiente

        RivalEngineSynth near = NewRival();
        near.TriggerBoostTail(true);
        Run(near, 0.2);
        Assert.True(near.Tail.Active);
        near.Distance = 500f;
        Run(near, N / Sr);
        Assert.False(near.Tail.Active);
        near.Distance = 10f;
        Run(near, 0.5);
        Assert.False(near.Tail.Active);
    }

    [Fact]
    public void Respawn_and_a_zero_factor_silence_the_tail()
    {
        RivalEngineSynth rival = NewRival();
        rival.TriggerBoostTail(true);
        Run(rival, 0.2);
        rival.ResetDrive();
        Assert.False(rival.Tail.Active);
        Run(rival, 0.2);
        Assert.False(rival.Tail.Active);

        rival.TriggerBoostTail(true);
        Run(rival, 0.2);
        rival.TailFactor = 0f;
        Run(rival, N / Sr);
        Assert.False(rival.Tail.Active);
        rival.TriggerBoostTail(true);
        Run(rival, 0.2);
        Assert.False(rival.Tail.Active);
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void The_tail_is_heard_through_the_rival_chain(string ship)
    {
        RivalEngineSynth plain = NewRival(ship), tailed = NewRival(ship);
        Run(plain, 0.5);
        Run(tailed, 0.5);
        tailed.TriggerBoostTail(true);
        float[] x = Run(plain, 0.5), y = Run(tailed, 0.5);
        double diff = 0;
        for (int i = 0; i < x.Length; i++)
        {
            Assert.True(float.IsFinite(y[i]));
            diff += (y[i] - x[i]) * (double)(y[i] - x[i]);
        }
        Assert.True(diff > 0);
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void Without_a_tail_the_rival_output_does_not_change(string ship)
    {
        RivalEngineSynth a = NewRival(ship), b = NewRival(ship);
        b.TailFactor = 0f;
        a.BoostActive = b.BoostActive = true;
        float[] x = Run(a, 1), y = Run(b, 1);
        Assert.Equal(x, y);
        a.BoostActive = b.BoostActive = false;
        x = Run(a, 1);
        y = Run(b, 1);
        Assert.Equal(x, y);
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void A_rival_with_a_tail_sounding_does_not_allocate(string ship)
    {
        RivalEngineSynth rival = NewRival(ship);
        rival.DopplerTarget = 1.2f;
        var output = new float[512];
        int w = 0;
        JitWarmup.Run(() => { if (w++ % 200 == 0) rival.TriggerBoostTail(w % 400 == 1); rival.Mix(output, output.Length); });
        rival.TriggerBoostTail(true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
            rival.Mix(output, output.Length);
        Assert.True(rival.Tail.Active);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
