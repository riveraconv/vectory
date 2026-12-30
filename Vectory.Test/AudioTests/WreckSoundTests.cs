using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Sonido del siniestro y aire del trompo (spec docs/naves-12-choques.md, 10.2)
public class WreckSoundTests
{
    private const double Sr = 48000;

    private static double Rms(float[] x, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++)
            sum += x[i] * (double)x[i];
        return Math.Sqrt(sum / (to - from));
    }

    private static float[] Run(SpinAirVoice voice, double seconds, double speed, double side, double amount, double volume = 1)
    {
        var x = new float[(int)(seconds * Sr)];
        for (int i = 0; i < x.Length; i += 512)
        {
            voice.Update(speed, side, amount, 1, volume);
            voice.Mix(x, i, Math.Min(512, x.Length - i));
        }
        return x;
    }

    [Theory]
    [InlineData(true, 0, 1)]
    [InlineData(true, 1, 1)]
    [InlineData(false, 0.79, 0.35)]
    [InlineData(false, 0.8, 0)]
    [InlineData(false, 1, 0)]
    public void It_blows_spinning_and_a_little_crossed(bool spinning, double grip, double amount) =>
        Assert.Equal(amount, SpinAirVoice.Amount(spinning, grip));

    // A 288 km/h del todo de lado: 320 + 900·q Hz, 0,08 + 0,5·q² y 0,5·q
    [Fact]
    public void The_values_are_the_ones_of_the_spec()
    {
        var voice = new SpinAirVoice(Sr, 1);
        Run(voice, 1, 80, 80, 1);
        double q = 80.0 / 81;
        Assert.Equal(320 + 900 * q, voice.Frequency, 0.5);
        Assert.Equal(0.08 + 0.5 * q * q, voice.AirGain, 1e-3);
        Assert.Equal(0.5 * q, voice.Rumble, 1e-3);
        Run(voice, 1, 30, 0, 1);
        Assert.Equal((320, 0.04, 0), (Math.Round(voice.Frequency), Math.Round(voice.AirGain, 4), Math.Round(voice.Rumble, 4)));
        Run(voice, 1, 80, -80, 0.35, 2);
        Assert.Equal(0.7 * (0.08 + 0.5 * q * q), voice.AirGain, 1e-3);
    }

    // Parada, sin trompo o a volumen 0: silencio de verdad
    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(80, 60, 0, 1)]
    [InlineData(80, 60, 1, 0)]
    public void It_is_silent_when_it_has_to(double speed, double side, double amount, double volume)
    {
        var voice = new SpinAirVoice(Sr, 1);
        Assert.Equal(0, Rms(Run(voice, 0.5, speed, side, amount, volume), 0, 24000));
        Assert.False(voice.Active);
        Run(voice, 0.5, 80, 60, 1);
        float[] x = Run(voice, 1, speed, side, amount, volume);
        Assert.False(voice.Active);
        Assert.Equal(0, Rms(x, 40000, 48000));
    }

    // Entra y sale poco a poco, sin NaN ni saltos mayores que los de su propio ruido
    [Fact]
    public void It_comes_and_goes_without_clicks()
    {
        var voice = new SpinAirVoice(Sr, 1);
        float[] on = Run(voice, 1, 80, 80, 1), off = Run(voice, 1, 80, 80, 0);
        double full = Rms(on, 24000, 48000);
        Assert.InRange(full, 0.02, 0.5);
        Assert.True(Rms(on, 0, 128) < full * 0.2);
        Assert.InRange(Rms(off, 0, 128), full * 0.5, full * 1.5);
        Assert.True(Rms(off, 12000, 12128) < full * 0.01);
        double usual = 0, edge = Math.Abs(off[0] - on[^1]);
        for (int i = 24001; i < 48000; i++)
            usual = Math.Max(usual, Math.Abs(on[i] - on[i - 1]));
        foreach (float[] x in new[] { on, off })
            for (int i = 1; i < x.Length; i++)
            {
                Assert.True(float.IsFinite(x[i]) && Math.Abs(x[i]) < 2);
                edge = Math.Max(edge, Math.Abs(x[i] - x[i - 1]));
            }
        Assert.True(edge <= usual * 1.2, $"{edge} {usual}");
    }

    [Fact]
    public void Reset_silences_it_and_it_does_not_allocate()
    {
        var voice = new SpinAirVoice(Sr, 1);
        Run(voice, 0.5, 80, 80, 1);
        voice.Reset();
        var x = new float[512];
        Assert.False(voice.Mix(x, 0, 512));
        Assert.Equal(0, Rms(x, 0, 512));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            voice.Update(80, 40, i < 100 ? 1 : 0, 1, 1);
            voice.Mix(x, 0, 512);
        }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // El fuerte a 0,86 dura 1/0,86 y es la misma onda más lenta; a velocidad 1, muestra a muestra la de siempre
    [Fact]
    public void The_strong_hit_plays_slower()
    {
        var buffer = new float[4000];
        for (int i = 0; i < buffer.Length; i++)
            buffer[i] = MathF.Sin(i * 0.05f);
        var voice = new LandingVoice(Sr);
        voice.Play(buffer, buffer.Length, 1);
        for (int i = 0; i < buffer.Length; i++)
            Assert.Equal((double)buffer[i], voice.Sample());
        Assert.False(voice.Active);
        voice.Play(buffer, buffer.Length, WreckSound.HitVolume, WreckSound.HitRate);
        int length = 0;
        for (; voice.Active; length++)
        {
            double y = voice.Sample();
            if (length < 4600)
                Assert.Equal(1.35 * Math.Sin(length * 0.86 * 0.05), y, 2e-3);
        }
        Assert.InRange(length, 4000 / 0.86 - 1, 4000 / 0.86 + 1);
    }

    // Lo pedido como siniestro llega marcado y lo siguiente, no; la caída, con su volumen
    [Fact]
    public void The_renderers_carry_the_wreck()
    {
        var hits = new CollisionRenderer(Sr, 2);
        var landings = new LandingRenderer(Sr);
        foreach (bool wreck in new[] { true, false })
        {
            hits.Request(1, HitSoundKind.Ships, HitSoundLevel.Strong, 1, 1, 5, wreck: wreck);
            landings.Request(0, LandingSoundLevel.Strong, new EngineRecipe(), 5, wreck ? WreckSound.LandingVolume : 1);
            bool said = !wreck, hit = false, landed = false;
            double volume = 0;
            for (int i = 0; i < 1000 && !(hit && landed); i++)
            {
                hit = hit || hits.TryTake(1, out _, out _, out said);
                landed = landed || landings.TryTake(0, out _, out _, out volume);
                System.Threading.Thread.Sleep(5);
            }
            Assert.True(hit && landed);
            Assert.Equal((wreck, wreck ? 0.9 : 1), (said, volume));
        }
    }

    // El rival: mismo camino que lo demás de fuera; lejos calla, y sin aire es muestra a muestra el de siempre
    [Fact]
    public void A_rival_blows_through_its_chain()
    {
        RivalEngineSynth Quiet(float distance, float amount, bool cockpit = false) => new(Sr, 9, 1.0)
        {
            Distance = distance, Cockpit = cockpit, CoreLayer = 0, ThrustLayer = 0, AntiGravLayer = 0, PassLayer = 0, KickLayer = 0,
            SignatureLayer = 0, EventsLayer = 0, SpinAirSpeed = 80f, SpinAirSide = 70f, SpinAirAmount = amount
        };
        float[] Play(RivalEngineSynth synth)
        {
            var x = new float[48000];
            synth.Mix(x, x.Length);
            foreach (float v in x)
                Assert.True(float.IsFinite(v));
            return x;
        }
        double none = Rms(Play(Quiet(10f, 0f)), 24000, 48000), near = Rms(Play(Quiet(10f, 1f)), 24000, 48000);
        Assert.True(near > none + 0.005, $"{none} {near}");
        Assert.True(Rms(Play(Quiet(10f, 1f, true)), 24000, 48000) < near);
        RivalEngineSynth synth = Quiet(10f, 1f);
        Play(synth);
        Assert.True(synth.SpinAir.Active);
        synth.Distance = RivalEngineSynth.SilenceDistance + 50f;
        Assert.Equal(0, Rms(Play(synth), 24000, 48000));
        Assert.False(synth.SpinAir.Active);
        synth.Distance = 10f;
        Play(synth);
        synth.ResetDrive();
        Assert.False(synth.SpinAir.Active);
    }
}
