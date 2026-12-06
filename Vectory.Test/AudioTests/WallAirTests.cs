using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Soplido de muros (spec docs/sonido-10-muros.md, 10: pruebas unitarias 1–10)
public class WallAirTests
{
    private const double Sr = 48000;
    private const double Vector = 396, Blade = 396 * 1.04, Hammer = 396 * 0.98;
    private static readonly WallAirSettings S = new();

    private static double Rms(float[] x)
    {
        double sum = 0;
        for (int i = 0; i < x.Length; i++)
            sum += x[i] * (double)x[i];
        return Math.Sqrt(sum / x.Length);
    }

    // Una voz a tope durante un segundo (los suavizados ya asentados), con su salida mono o estéreo
    private static WallAirVoice Settled(double v, double top, double gap, int side, double cabS, double fac = 1, int seed = 7)
    {
        var voice = new WallAirVoice(Sr, seed);
        var l = new float[(int)Sr];
        var r = new float[(int)Sr];
        voice.Update(v, top, gap, side, cabS, fac, 1, S);
        voice.MixStereo(l, r, 0, l.Length);
        return voice;
    }

    // ---- 1. WallGap ----

    [Theory]
    [InlineData(0f, 18.8f)]
    [InlineData(18f, 0.8f)]
    [InlineData(-18.5f, 0.3f)]
    [InlineData(19.5f, 0f)]
    public void Gap_IsTheMetresBetweenTheSideAndTheBarrier(float lateral, float expected)
    {
        Assert.Equal(expected, WallGap.Gap(lateral, 20f, 1.2f), 4);
    }

    [Fact]
    public void Side_IsTheNearestWall()
    {
        Assert.Equal(1, WallGap.Side(18f));
        Assert.Equal(-1, WallGap.Side(-18.5f));
    }

    // ---- 2. Cercanía ----

    [Theory]
    [InlineData(6, 0)]
    [InlineData(10, 0)]
    [InlineData(0.6, 1)]
    [InlineData(0, 1)]
    [InlineData(3.3, 0.5)]
    public void Proximity_GoesFromSixMetresToSixtyCentimetres(double gap, double expected)
    {
        Assert.Equal(expected, WallAirVoice.Proximity(gap, S), 3);
    }

    // ---- 3. Velocidad ----

    [Theory]
    [InlineData(60, 0)]
    [InlineData(330, 1)]
    [InlineData(396, 1)]
    [InlineData(496, 1.15)]
    public void SpeedFactor_Vector(double v, double expected)
    {
        Assert.Equal(expected, WallAirVoice.SpeedFactor(v, Vector, S), 4);
    }

    [Theory]
    [InlineData(Blade)]
    [InlineData(Hammer)]
    public void SpeedFactor_ScalesItsThresholdsWithTheTopSpeed(double top)
    {
        double k = top / Vector;
        Assert.Equal(0, WallAirVoice.SpeedFactor(60 * k, top, S), 4);
        Assert.True(WallAirVoice.SpeedFactor(60 * k + 1, top, S) > 0);
        Assert.Equal(1, WallAirVoice.SpeedFactor(330 * k, top, S), 4);
        Assert.Equal(1.15, WallAirVoice.SpeedFactor(top + 100 * k, top, S), 4);
    }

    // ---- 4. Frecuencias ----

    [Fact]
    public void Frequencies_AtTopSpeedWithoutBoost()
    {
        Assert.Equal(1700, WallAirVoice.AirTarget(396, Vector, 1), 3);
        Assert.Equal(3200, WallAirVoice.WhistleTarget(396, Vector, 1), 3);

        WallAirVoice voice = Settled(396, Vector, 0.5, 1, 0);
        Assert.Equal(1700, voice.AirFrequency, 0);
        Assert.Equal(3200, voice.WhistleFrequency, 0);
    }

    [Fact]
    public void Frequencies_FollowTheDoppler()
    {
        WallAirVoice voice = Settled(396, Vector, 0.5, 1, 0, 1.2);
        Assert.Equal(1700 * 1.2, voice.AirFrequency, 0);
        Assert.Equal(3200 * 1.2, voice.WhistleFrequency, 0);
    }

    [Fact]
    public void Frequencies_GoTwelvePercentUpWithTheFullBoost()
    {
        Assert.Equal(1700 * 1.12, WallAirVoice.AirTarget(496, Vector, 1), 3);
        Assert.Equal(1400, WallAirVoice.WhistleTarget(0, Vector, 1), 3);
    }

    // ---- 5. Lado ----

    [Fact]
    public void Pan_GoesToTheSideOfTheWall()
    {
        Assert.Equal(0.9, WallAirVoice.PanTarget(1, 1), 6);
        Assert.Equal(-0.9, WallAirVoice.PanTarget(-1, 1), 6);
        Assert.Equal(0.35, WallAirVoice.PanTarget(1, 0), 6);

        WallAirVoice.PanGains(0.9, out double l, out double r);
        Assert.True(l < r);
        Assert.Equal(1, l * l + r * r, 6);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Pan_TheVoiceIsLouderOnTheSideOfTheWall(int side)
    {
        var voice = new WallAirVoice(Sr, 3);
        var l = new float[(int)Sr];
        var r = new float[(int)Sr];
        voice.Update(396, Vector, 0.3, side, 0, 1, 1, S);
        voice.MixStereo(l, r, 0, l.Length);

        Assert.Equal(0.9 * side, voice.Pan, 3);
        if (side > 0)
            Assert.True(Rms(l) < Rms(r));
        else
            Assert.True(Rms(l) > Rms(r));
    }

    // ---- 6. Volumen por cámara ----

    [Fact]
    public void Volume_InTheCockpitDoublesTheChase()
    {
        double chase = WallAirVoice.GainTarget(396, Vector, 0, 0, 1, S);
        double cabin = WallAirVoice.GainTarget(396, Vector, 0, 1, 1, S);
        Assert.Equal(0.10 * 0.9 * 2.5, chase, 6);
        Assert.Equal(2 * chase, cabin, 6);

        var a = new float[(int)Sr];
        var b = new float[(int)Sr];
        var va = new WallAirVoice(Sr, 5);
        var vb = new WallAirVoice(Sr, 5);
        va.Update(396, Vector, 0, 1, 0, 1, 1, S);
        vb.Update(396, Vector, 0, 1, 1, 1, 1, S);
        va.Mix(a, 0, a.Length);
        vb.Mix(b, 0, b.Length);
        Assert.Equal(2, Rms(b) / Rms(a), 2);
    }

    // ---- 7. Semilla, sin NaN y dentro de −1…1 ----

    [Fact]
    public void Noise_SameSeedSameOutput()
    {
        var a = new float[4096];
        var b = new float[4096];
        var va = new WallAirVoice(Sr, 42);
        var vb = new WallAirVoice(Sr, 42);
        va.Update(380, Vector, 1, -1, 0.5, 1, 1, S);
        vb.Update(380, Vector, 1, -1, 0.5, 1, 1, S);
        va.Mix(a, 0, a.Length);
        vb.Mix(b, 0, b.Length);
        Assert.Equal(a, b);
        Assert.True(Rms(a) > 0);
    }

    [Fact]
    public void Output_NoNaNAndWithinRange()
    {
        var l = new float[2400];
        var r = new float[2400];
        foreach (double top in new[] { Vector, Blade, Hammer })
            for (double v = 0; v <= 496; v += 31)
                for (double gap = 0; gap <= 6; gap += 0.5)
                {
                    var voice = new WallAirVoice(Sr, 11);
                    voice.Update(v, top, gap, 1, 1, 1.6, 1, S);
                    for (int k = 0; k < 4; k++)
                    {
                        voice.MixStereo(l, r, 0, l.Length);
                        for (int i = 0; i < l.Length; i++)
                        {
                            Assert.False(float.IsNaN(l[i]) || float.IsNaN(r[i]));
                            Assert.InRange(l[i], -1f, 1f);
                            Assert.InRange(r[i], -1f, 1f);
                        }
                    }
                }
    }

    // ---- 8. Sin basura ----

    [Fact]
    public void Mix_DoesNotAllocate()
    {
        var voice = new WallAirVoice(Sr, 1);
        var l = new float[256];
        var r = new float[256];
        voice.Update(396, Vector, 0.5, 1, 0, 1, 1, S);
        voice.MixStereo(l, r, 0, 256);
        voice.Mix(l, 0, 256);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 200; k++)
        {
            voice.Update(396 - k, Vector, 0.5 + k * 0.01, k % 2 == 0 ? 1 : -1, 0.5, 1.1, 1, S);
            voice.MixStereo(l, r, 0, 256);
            voice.Mix(l, 0, 256);
        }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // ---- 9. Sin cambios ----

    [Theory]
    [InlineData(10, 396)]   // lejos del muro
    [InlineData(0.5, 50)]   // pegado pero lento
    public void Silent_TheVoiceWritesNothing(double gap, double v)
    {
        var voice = new WallAirVoice(Sr, 1);
        var l = new float[256];
        var r = new float[256];
        Array.Fill(l, 0.5f);
        Array.Fill(r, 0.5f);
        voice.Update(v, Vector, gap, 1, 1, 1, 1, S);

        Assert.False(voice.MixStereo(l, r, 0, 256));
        Assert.All(l, x => Assert.Equal(0f, x));
        Assert.All(r, x => Assert.Equal(0f, x));
        Assert.False(voice.Active);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Silent_TheShipOutputIsTheSameSampleBySample(bool cockpit)
    {
        var plain = new EngineSynth(Sr, 3) { SpeedRatio = 1, Accelerate = true, Cockpit = cockpit };
        var withWall = new EngineSynth(Sr, 3) { SpeedRatio = 1, Accelerate = true, Cockpit = cockpit };
        var wallIn = new float[256];
        Array.Fill(wallIn, 0.3f);
        withWall.WallIn = wallIn;
        withWall.WallActive = false;

        var a = new float[256];
        var b = new float[256];
        for (int k = 0; k < 200; k++)
        {
            plain.Mix(a, 256);
            withWall.Mix(b, 256);
            Assert.Equal(a, b);
        }
    }

    [Fact]
    public void Active_TheWallReachesTheShipOutput()
    {
        var plain = new EngineSynth(Sr, 3) { SpeedRatio = 1, Accelerate = true };
        var withWall = new EngineSynth(Sr, 3) { SpeedRatio = 1, Accelerate = true };
        var wallIn = new float[256];
        Array.Fill(wallIn, 0.1f);
        withWall.WallIn = wallIn;
        withWall.WallActive = true;

        var a = new float[256];
        var b = new float[256];
        plain.Mix(a, 256);
        withWall.Mix(b, 256);
        double diff = 0;
        for (int i = 0; i < 256; i++)
            diff += Math.Abs(b[i] - a[i]);
        Assert.True(diff > 1);
    }

    // ---- Rivales (sección 6) ----

    private static RivalEngineSynth Rival(float gap, float distance = 20f, bool cockpit = false, float doppler = 1f) =>
        new(Sr, 9, 1.0)
        {
            SpeedRatio = 1f, Accelerate = true, Distance = distance, Cockpit = cockpit, DopplerTarget = doppler,
            WallDistance = gap
        };

    private static void Run(RivalEngineSynth rival, float[] buf, int chunks)
    {
        for (int k = 0; k < chunks; k++)
            rival.Mix(buf, buf.Length);
    }

    [Theory]
    [InlineData(10f, 1f)]   // lejos del muro
    [InlineData(0f, 0f)]    // pegado con la capa rwall a 0
    public void Rival_SilentWallLeavesItsOutputTheSame(float gap, float layer)
    {
        RivalEngineSynth plain = Rival(WallGap.Far);
        RivalEngineSynth near = Rival(gap);
        near.WallLayer = layer;
        var a = new float[256];
        var b = new float[256];
        for (int k = 0; k < 200; k++)
        {
            plain.Mix(a, 256);
            near.Mix(b, 256);
            Assert.Equal(a, b);
        }
        Assert.False(near.Wall.Active);
    }

    [Fact]
    public void Rival_NearTheWallItSoundsWithItsDoppler()
    {
        RivalEngineSynth plain = Rival(WallGap.Far, doppler: 1.2f);
        RivalEngineSynth near = Rival(0.3f, doppler: 1.2f);
        var a = new float[256];
        var b = new float[256];
        Run(plain, a, 200);
        Run(near, b, 200);

        Assert.True(near.Wall.Active);
        Assert.Equal(1700 * 1.2, near.Wall.AirFrequency, 0);
        Assert.Equal(3200 * 1.2, near.Wall.WhistleFrequency, 0);
        Assert.Equal(0.10 * 0.9 * 2.5, near.Wall.Gain, 3);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Rival_InTheCockpitDoublesAndTimesTheLayer()
    {
        RivalEngineSynth near = Rival(0.3f, cockpit: true);
        near.WallLayer = 0.5f;
        Run(near, new float[256], 200);

        Assert.Equal(0.20 * 0.9 * 2.5 * 0.5, near.Wall.Gain, 3);
    }

    [Fact]
    public void Rival_FartherThan400MetresIsSilent()
    {
        RivalEngineSynth near = Rival(0.3f);
        Run(near, new float[256], 100);
        Assert.True(near.Wall.Active);

        near.Distance = 450f;
        Run(near, new float[256], 2);
        Assert.False(near.Wall.Active);
        Assert.Equal(0, near.Wall.Gain);
    }

    [Fact]
    public void Rival_GoesToItsTunnelSend()
    {
        RivalEngineSynth plain = Rival(WallGap.Far);
        RivalEngineSynth near = Rival(0.3f);
        var sendA = new float[256];
        var sendB = new float[256];
        plain.TunnelSend = sendA;
        near.TunnelSend = sendB;
        plain.TunnelInside = 1f;
        near.TunnelInside = 1f;
        Run(plain, new float[256], 200);
        Run(near, new float[256], 200);

        double diff = 0;
        for (int i = 0; i < 256; i++)
            diff += Math.Abs(sendB[i] - sendA[i]);
        Assert.True(diff > 0.1);
    }

    [Fact]
    public void Rival_MixWithTheWallDoesNotAllocate()
    {
        RivalEngineSynth near = Rival(0.3f);
        var buf = new float[256];
        JitWarmup.Run(() => near.Mix(buf, 256));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 200; k++)
        {
            near.WallDistance = 0.3f + k * 0.02f;
            near.Mix(buf, 256);
        }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // ---- 10. Reset ----

    [Fact]
    public void Reset_SilentFromTheNextBlock()
    {
        WallAirVoice voice = Settled(396, Vector, 0.3, 1, 1);
        Assert.True(voice.Gain > 0.3);

        voice.Reset();
        Assert.Equal(WallAirVoice.AirLow, voice.AirFrequency);
        Assert.Equal(WallAirVoice.WhistleLow, voice.WhistleFrequency);
        var l = new float[128];
        var r = new float[128];
        voice.Update(396, Vector, 10, 1, 1, 1, 1, S);
        Assert.False(voice.MixStereo(l, r, 0, 128));
        Assert.All(l, x => Assert.Equal(0f, x));
        Assert.Equal(0, voice.Gain);
    }
}
