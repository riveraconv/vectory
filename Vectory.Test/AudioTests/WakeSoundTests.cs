using System;
using System.Linq;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Sonido del rastro y de las explosiones (spec docs/naves-10-rastro.md, 8 y prueba 15)
public class WakeSoundTests
{
    private const int Sr = 48000;
    private static readonly Lazy<BurstSoundBank> Bank = new(() => BurstSoundBank.Rendered(Sr));

    private static double Rms(float[] x, double from = 0, double to = 1e9)
    {
        double s = 0;
        int a = (int)(from * Sr), b = (int)Math.Min(x.Length, to * Sr);
        for (int i = a; i < b; i++)
            s += x[i] * (double)x[i];
        return Math.Sqrt(s / (b - a));
    }

    private static float[] Run(WakeVoice voice, double seconds, double intensity, bool water, double wet = 1, double volume = 1)
    {
        var x = new float[(int)(seconds * Sr)];
        for (int i = 0; i < x.Length; i += 256)
        {
            voice.Update(intensity, water, wet, volume);
            voice.Mix(x, i, Math.Min(256, x.Length - i));
        }
        return x;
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

    // ---- Explosiones ----

    [Theory]
    [InlineData(BurstSoundKind.Water, 1.5)]
    [InlineData(BurstSoundKind.Dust, 1.3)]
    [InlineData(BurstSoundKind.Sparks, 1.15)]
    public void Every_burst_lasts_what_the_spec_says_peaks_at_085_and_ends_at_zero(BurstSoundKind kind, double seconds)
    {
        foreach (int rate in new[] { 44100, 48000 })
        {
            BurstSoundBank bank = rate == Sr ? Bank.Value : BurstSoundBank.Rendered(rate);
            for (int v = 0; v < BurstSoundBank.Variants; v++)
            {
                float[] x = bank.Get(kind, v);
                Assert.Equal((int)(rate * seconds), x.Length);
                Assert.All(x, s => Assert.True(float.IsFinite(s)));
                Assert.InRange(x.Max(MathF.Abs), 0.8f, 0.850001f);
                Assert.Equal(0f, x[^1]);
            }
            Assert.NotEqual(bank.Get(kind, 0), bank.Get(kind, 1));
            Assert.NotEqual(bank.Get(kind, 1), bank.Get(kind, 2));
        }
    }

    [Fact]
    public void The_gain_follows_the_strength_up_to_its_limit()
    {
        Assert.Equal(0.31, BurstVoice.Gain(BurstSoundKind.Water, 1), 1e-9);
        Assert.Equal(0.30, BurstVoice.Gain(BurstSoundKind.Dust, 1), 1e-9);
        Assert.Equal(0.25, BurstVoice.Gain(BurstSoundKind.Sparks, 1), 1e-9);
        Assert.Equal(0.31 * 0.45, BurstVoice.Gain(BurstSoundKind.Water, 0), 1e-9);
        Assert.Equal(0.31 * (0.45 + 0.55 * 1.2), BurstVoice.Gain(BurstSoundKind.Water, 3), 1e-9);
    }

    [Fact]
    public void A_burst_sounds_once_at_its_volume_and_stops()
    {
        var voice = new BurstVoice(Sr, 3, Bank.Value);
        var x = new float[2 * Sr];
        Assert.False(voice.Mix(x, 0, 256, 1));
        voice.Play(BurstSoundKind.Water, 1);
        for (int i = 0; i < x.Length; i += 256)
            voice.Mix(x, i, Math.Min(256, x.Length - i), 1);
        Assert.False(voice.Active);
        Assert.InRange(x.Max(MathF.Abs), 0.2f, 0.31f * 0.85f + 1e-4f);
        Assert.All(x[(int)(BurstVoice.LongestSeconds(BurstSoundKind.Water) * Sr + 256)..], s => Assert.Equal(0f, s));
    }

    [Fact]
    public void Many_bursts_pile_up_without_breaking_and_cut_is_short()
    {
        var voice = new BurstVoice(Sr, 4, Bank.Value);
        var x = new float[Sr];
        for (int i = 0; i < 20; i++)
            voice.Play((BurstSoundKind)(i % 3), 1.2);
        voice.Mix(x, 0, 4800, 1);
        Assert.All(x, s => Assert.True(float.IsFinite(s)));
        voice.Cut();
        voice.Mix(x, 0, 480, 1);
        Assert.False(voice.Active);
        voice.Play(BurstSoundKind.Dust, 1);
        voice.Stop();
        Assert.False(voice.Mix(x, 0, 480, 1));
    }

    [Fact]
    public void Only_three_rivals_burst_at_once_and_the_closest_win()
    {
        var limit = new BurstSoundLimit();
        Assert.True(limit.TryStart(1, 50, 1.5, out int cut));
        Assert.True(limit.TryStart(2, 200, 1.5, out cut));
        Assert.True(limit.TryStart(3, 100, 1.5, out cut));
        Assert.Equal(-1, cut);
        Assert.False(limit.TryStart(4, 250, 1.5, out cut));
        Assert.Equal(-1, cut);
        Assert.True(limit.TryStart(5, 20, 1.5, out cut));
        Assert.Equal(2, cut);
        Assert.Equal(3, limit.Count);
        limit.Step(1.6);
        Assert.Equal(0, limit.Count);
        Assert.True(limit.TryStart(4, 250, 1.5, out cut));
        Assert.Equal(-1, cut);
    }

    [Fact]
    public void A_block_of_a_landing_voice_is_the_same_as_its_samples_one_by_one()
    {
        float[] sound = Bank.Value.Get(BurstSoundKind.Dust, 0);
        LandingVoice one = new(Sr), block = new(Sr);
        var a = new float[2 * Sr];
        var b = new float[2 * Sr];
        for (int i = 0; i < a.Length; i += 250)
        {
            if (i is 0 or 30000)
            {
                one.Play(sound, sound.Length, 0.3, 1.05);
                block.Play(sound, sound.Length, 0.3, 1.05);
            }
            for (int k = 0; k < 250; k++)
                a[i + k] = (float)(one.Sample() * (1 + 0.001 * (k + 1)));
            block.AddTo(b, i, 250, 1, 0.001);
            Assert.Equal(one.Active, block.Active);
        }
        for (int i = 0; i < a.Length; i++)
            Assert.Equal(a[i], b[i], 1e-6f);
    }

    // ---- Rastro ----

    [Fact]
    public void The_levels_and_bands_are_the_ones_of_the_spec()
    {
        Assert.Equal(0.057, WakeVoice.Level(1, true, 1), 1e-9);
        Assert.Equal(0.057 * 0.75, WakeVoice.Level(1, true, 0.5), 1e-9);
        Assert.Equal(0.06, WakeVoice.Level(1, false, 0), 1e-9);
        Assert.Equal(0.06 * 1.3, WakeVoice.Level(2, false, 0), 1e-9);
        Assert.Equal(2600, WakeVoice.Band(1, true), 1e-9);
        Assert.Equal(680, WakeVoice.Band(1, false), 1e-9);
        Assert.Equal(2820, WakeVoice.Band(3, true), 1e-9);
        Assert.Equal(732, WakeVoice.Band(3, false), 1e-9);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void It_grows_with_the_speed_and_goes_out_without_clicks(bool water)
    {
        var voice = new WakeVoice(Sr, 5);
        Assert.All(Run(voice, 0.1, 0, water), s => Assert.Equal(0f, s));
        double low = Rms(Run(voice, 3, 0.3, water), 1), high = Rms(Run(voice, 3, 1, water), 1);
        Assert.InRange(high / low, 2, 5);
        float[] on = Run(voice, 1, 1, water), off = Run(voice, 2, 0, water);
        Assert.False(voice.Active);
        Assert.All(off[^4800..], s => Assert.Equal(0f, s));
        float biggest = 0f;
        for (int i = 1; i < on.Length; i++)
            biggest = MathF.Max(biggest, MathF.Abs(on[i] - on[i - 1]));
        for (int i = 1; i < off.Length; i++)
            Assert.True(MathF.Abs(off[i] - off[i - 1]) <= 1.5f * biggest);
    }

    [Fact]
    public void Strange_values_stay_finite()
    {
        var voice = new WakeVoice(Sr, 6);
        foreach (double intensity in new[] { double.NaN, double.PositiveInfinity, -3, 50 })
            Assert.All(Run(voice, 0.2, intensity, true), s => Assert.True(float.IsFinite(s)));
    }

    [Fact]
    public void In_the_cabin_it_is_louder_to_make_up_for_its_filter()
    {
        var s = new WakeSoundSettings();
        Assert.Equal(1, s.Wake(0), 1e-6);
        Assert.Equal(1.7, s.Wake(1), 1e-6);
        Assert.Equal(1, s.Burst(0), 1e-6);
        Assert.Equal(1.9, s.Burst(1), 1e-6);
    }

    // ---- En un rival ----

    private static RivalEngineSynth Rival(float distance = 10f) =>
        new(Sr, 7, 1.0, null, -1, Bank.Value) { SpeedRatio = 0.9f, Accelerate = true, Distance = distance };

    [Fact]
    public void Without_wake_a_rival_sounds_exactly_the_same()
    {
        RivalEngineSynth plain = Rival(), dry = Rival();
        dry.WakeWater = true;
        dry.WakeWet = 1;
        dry.Recipe.Wake.WakeVolume = 3;
        Assert.Equal(Run(plain, 1), Run(dry, 1));
    }

    // Con el motor apagado queda solo el rastro: se oye, la distancia lo baja y lejos calla
    [Fact]
    public void The_wake_and_the_bursts_of_a_rival_are_heard()
    {
        RivalEngineSynth synth = Rival();
        synth.Break();
        Run(synth, 1);
        double silence = Rms(Run(synth, 0.5));
        synth.WakeIntensity = 1;
        synth.WakeWater = true;
        synth.WakeWet = 1;
        Run(synth, 0.5);
        Assert.True(Rms(Run(synth, 0.5)) > silence + 1e-3);
        synth.WakeIntensity = 0;
        Run(synth, 2);
        synth.PlayBurst(BurstSoundKind.Water, 1);
        Assert.True(Rms(Run(synth, 0.3)) > 0.01);
        synth.Distance = 500;
        Run(synth, 0.1);
        Assert.False(synth.Burst.Active);
        synth.PlayBurst(BurstSoundKind.Water, 1);
        Assert.False(synth.Burst.Active);
    }

    [Fact]
    public void Nothing_is_allocated()
    {
        RivalEngineSynth synth = Rival();
        var voice = new WakeVoice(Sr, 8);
        var burst = new BurstVoice(Sr, 9, Bank.Value);
        var limit = new BurstSoundLimit();
        var x = new float[256];
        long least = long.MaxValue;
        for (int round = 0; round < 6; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                voice.Update(1, i % 2 == 0, 1, 1);
                voice.Mix(x, 0, 256);
                if (i % 50 == 0)
                {
                    burst.Play(BurstSoundKind.Sparks, 1);
                    synth.PlayBurst(BurstSoundKind.Dust, 1);
                    limit.TryStart(i, i, 1, out _);
                }
                limit.Step(0.01);
                burst.Mix(x, 0, 256, 1);
                synth.WakeIntensity = 1;
                synth.Mix(x, 256);
            }
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
