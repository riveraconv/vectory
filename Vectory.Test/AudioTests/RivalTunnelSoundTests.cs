using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Sonido de los túneles en los rivales (spec docs/sonido-9-tuneles.md, 4.1, 4.3 y 5; etapa 2): el búfer común de los envíos,
// la atenuación del reproductor 3D y el mezclador de un rival
public class RivalTunnelSoundTests
{
    private const double Sr = 48000;

    private static double Rms(float[] x)
    {
        double sum = 0;
        for (int i = 0; i < x.Length; i++)
            sum += x[i] * (double)x[i];
        return Math.Sqrt(sum / x.Length);
    }

    private static float[] Filled(int n, float value)
    {
        var x = new float[n];
        Array.Fill(x, value);
        return x;
    }

    // ---- Búfer común ----

    [Fact]
    public void Bus_ReturnsWhatTwoRivalsWroteAtTheSamePositionAdded()
    {
        var bus = new TunnelSendBus();
        bus.Write(1000, Filled(256, 0.25f), 256);
        bus.Write(1000, Filled(256, 0.5f), 256);
        var target = new float[256];

        bus.Read(1000, target, 256);

        Assert.All(target, v => Assert.Equal(0.75f, v));
    }

    [Fact]
    public void Bus_ReadEmptiesWhatItReturns()
    {
        var bus = new TunnelSendBus();
        bus.Write(0, Filled(256, 1f), 256);
        var target = new float[256];
        bus.Read(0, target, 256);

        bus.Write(256, Filled(256, 0f), 256);
        bus.Read(256 + TunnelSendBus.Size - 256, target, 256);   // la misma casilla del anillo, una vuelta después

        Assert.All(target, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void Bus_DropsWhatArrivesAfterItWasRead()
    {
        var bus = new TunnelSendBus();
        var target = new float[256];
        bus.Read(0, target, 256);

        bus.Write(0, Filled(256, 1f), 256);   // tarde: ya se leyó
        bus.Read(256, target, 256);

        Assert.All(target, v => Assert.Equal(0f, v));
        Assert.Equal(512, bus.ReadPosition);
    }

    [Fact]
    public void Bus_DropsWhatIsTooFarAhead()
    {
        var bus = new TunnelSendBus();
        bus.Write(TunnelSendBus.Size, Filled(256, 1f), 256);   // fuera del anillo: pisaría lo de 0
        var target = new float[256];

        bus.Read(0, target, 256);

        Assert.All(target, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void Bus_AJumpForwardClearsWhatWasSkipped()
    {
        var bus = new TunnelSendBus();
        bus.Write(300, Filled(256, 1f), 256);
        var target = new float[256];

        bus.Read(2000, target, 256);                         // salta lo de 300
        bus.Read(300 + TunnelSendBus.Size, target, 256);     // la casilla de 300, una vuelta después

        Assert.All(target, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void Bus_ResetEmptiesEverything()
    {
        var bus = new TunnelSendBus();
        bus.Write(0, Filled(256, 1f), 256);
        bus.Reset();
        var target = new float[256];

        bus.Read(0, target, 256);

        Assert.All(target, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void Offset_KeepsTheOldOneUnlessItMovesALot()
    {
        Assert.Equal(-500, TunnelSendBus.Offset(0, false, 1500, 1000));      // primera vez: se mide
        Assert.Equal(-500, TunnelSendBus.Offset(-500, true, 1600, 1000));    // 100 de diferencia: se queda
        Assert.Equal(-1100, TunnelSendBus.Offset(-500, true, 2100, 1000));  // 600: se vuelve a medir
    }

    // ---- Atenuación del reproductor 3D ----

    [Theory]
    [InlineData(5f, 5f, 1.0)]
    [InlineData(10f, 5f, 0.5)]
    [InlineData(100f, 5f, 0.05)]
    public void Attenuation_IsGodotsInverseDistance(float distance, float unit, double expected)
    {
        Assert.Equal(expected, RivalSoundMath.PlayerAttenuation(distance, unit), 3);
    }

    [Fact]
    public void Attenuation_TopsAtSixDecibelsAndStopsPastTheMaximumDistance()
    {
        Assert.Equal(Math.Pow(10, 6 / 20.0), RivalSoundMath.PlayerAttenuation(0, 5), 6);
        Assert.Equal(Math.Pow(10, 6 / 20.0), RivalSoundMath.PlayerAttenuation(1, 5), 6);
        Assert.Equal(0, RivalSoundMath.PlayerAttenuation(RivalSoundMath.PlayerMaxDistance + 1, 5));
    }

    // ---- Mezclador del rival ----

    private static RivalEngineSynth Rival(float[] send, float distance = 20f)
    {
        return new RivalEngineSynth(Sr, 5, 1.0, CoreCatalog.For("blade"))
        {
            SpeedRatio = 0.7f,
            Accelerate = true,
            Distance = distance,
            RelativeSpeed = 30f,
            TunnelSend = send
        };
    }

    [Fact]
    public void Rival_OutsideTheTunnelSoundsTheSameAsWithoutIt()
    {
        var withTunnel = Rival(new float[512]);
        var without = Rival(null);
        var a = new float[512];
        var b = new float[512];
        var landing = Filled(4000, 0.2f);

        for (int k = 0; k < 100; k++)
        {
            if (k == 10)
            {
                withTunnel.PlayLanding(landing, landing.Length);
                without.PlayLanding(landing, landing.Length);
            }
            withTunnel.Mix(a, a.Length);
            without.Mix(b, b.Length);
            Assert.Equal(b, a);
            Assert.False(withTunnel.TunnelSent);
        }
    }

    [Fact]
    public void Rival_InsideTheBassRisesAndItSendsToTheEcho()
    {
        var send = new float[512];
        var synth = Rival(send);
        synth.TunnelInside = 1;
        var output = new float[512];
        for (int k = 0; k < 50; k++)
            synth.Mix(output, output.Length);

        double bass = new EngineRecipe().TunnelBass;
        Assert.InRange(synth.TunnelU, 0.99, 1.0);
        Assert.InRange(synth.TunnelBassDb, 0.99 * bass, bass);
        Assert.True(synth.TunnelSent);
        Assert.True(Rms(send) > 0.001);
    }

    [Fact]
    public void Rival_FarAwaySendsNothing()
    {
        var send = Filled(512, 1f);
        var synth = Rival(send, RivalEngineSynth.SilenceDistance + 10f);
        synth.TunnelInside = 1;
        var output = new float[512];
        for (int k = 0; k < 20; k++)
            synth.Mix(output, output.Length);

        Assert.False(synth.TunnelSent);
        Assert.All(send, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void Rival_FartherSendsLess()
    {
        double Level(float distance)
        {
            var send = new float[512];
            var synth = Rival(send, distance);
            synth.TunnelInside = 1;
            var output = new float[512];
            double sum = 0;
            for (int k = 0; k < 60; k++)
            {
                synth.Mix(output, output.Length);
                if (k >= 20)
                    sum += Rms(send);
            }
            return sum;
        }

        Assert.True(Level(80f) < 0.5 * Level(20f));
    }

    [Fact]
    public void Rival_InTheCockpitSendsLess()
    {
        double Level(bool cockpit)
        {
            var send = new float[512];
            var synth = Rival(send);
            synth.TunnelInside = 1;
            synth.Cockpit = cockpit;
            var output = new float[512];
            for (int k = 0; k < 50; k++)
                synth.Mix(output, output.Length);
            return synth.TunnelSendGain;
        }

        Assert.Equal(new EngineRecipe().TunnelCabin, Level(true) / Level(false), 2);
    }

    [Fact]
    public void Rival_MouthPlaysAndStopsWhenRespawned()
    {
        var g = new MouthGenerator(Sr);
        var mouth = new float[MouthGenerator.Capacity(Sr)];
        int length = g.Render(true, 1, MouthGenerator.MouthAmp, 7, mouth);
        var synth = Rival(new float[512]);
        var output = new float[512];

        synth.PlayMouth(mouth, length);
        synth.Mix(output, output.Length);
        Assert.True(synth.Mouth.Active);

        synth.ResetDrive();
        Assert.False(synth.Mouth.Active);
    }

    [Fact]
    public void Rival_FarAwayTheMouthDoesNotStart()
    {
        var g = new MouthGenerator(Sr);
        var mouth = new float[MouthGenerator.Capacity(Sr)];
        int length = g.Render(false, 1, MouthGenerator.MouthAmp, 7, mouth);
        var synth = Rival(new float[512], RivalEngineSynth.SilenceDistance + 10f);

        synth.PlayMouth(mouth, length);

        Assert.False(synth.Mouth.Active);
    }

    [Fact]
    public void Rival_MixingWithTheTunnelDoesNotAllocate()
    {
        var bus = new TunnelSendBus();
        var send = new float[256];
        var synth = Rival(send);
        synth.TunnelInside = 1;
        var g = new MouthGenerator(Sr);
        var mouth = new float[MouthGenerator.Capacity(Sr)];
        int mouthLength = g.Render(true, 1, 1.2, 4, mouth);
        var output = new float[256];
        var target = new float[256];
        long position = 0;
        int w = 0;
        void Step()
        {
            if (w++ % 150 == 0)
                synth.PlayMouth(mouth, mouthLength);
            synth.Cockpit = w % 90 > 45;
            synth.Mix(output, output.Length);
            bus.Write(position + TunnelSendBus.Latency, send, send.Length);
            bus.Read(position, target, target.Length);
            position += 256;
        }
        JitWarmup.Run(Step);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++)
            Step();
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
