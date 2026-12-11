using System;
using System.Collections.Generic;
using Vectory.Audio;
using Vectory.Circuit;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.AudioTests;

// Sonido de los túneles (spec docs/sonido-9-tuneles.md, 9: pruebas 1–9), con el techo de la pieza del túnel del kit
// (spec docs/circuito-tunel-wipeout.md, 11, prueba 15)
public class TunnelSoundTests
{
    private const double Sr = 48000;

    private static readonly List<TrackSpan> OneTunnel = new() { new TrackSpan(300f, 600f) };

    private static double Rms(float[] x, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++)
            sum += x[i] * (double)x[i];
        return Math.Sqrt(sum / (to - from));
    }

    private static double Db(double ratio) => 20 * Math.Log10(ratio);

    // ---- 1. Inside ----

    [Theory]
    [InlineData(298f, 0f)]
    [InlineData(310f, 1f)]
    [InlineData(450f, 1f)]
    [InlineData(594f, 1f)]
    [InlineData(602f, 0f)]
    public void Inside_EntersInTheFirstTenMetresAndLeavesInTheLastSix(float s, float expected)
    {
        Assert.Equal(expected, TunnelZone.Inside(s, OneTunnel), 4);
    }

    [Fact]
    public void Inside_WithTwoTunnelsEachItsOwn()
    {
        var two = new List<TrackSpan> { new TrackSpan(300f, 600f), new TrackSpan(1000f, 1200f) };

        Assert.Equal(1f, TunnelZone.Inside(450f, two), 4);
        Assert.Equal(1f, TunnelZone.Inside(1100f, two), 4);
        Assert.Equal(0f, TunnelZone.Inside(800f, two));
        Assert.InRange(TunnelZone.Inside(1003f, two), 0.1f, 0.9f);
    }

    [Fact]
    public void Inside_WithoutTunnelsIsZero()
    {
        Assert.Equal(0f, TunnelZone.Inside(450f, new List<TrackSpan>()));
    }

    // ---- 2. Cruces ----

    [Theory]
    [InlineData(299f, 301f, TunnelCrossing.Entered)]
    [InlineData(599f, 601f, TunnelCrossing.Exited)]
    [InlineData(301f, 302f, TunnelCrossing.None)]
    [InlineData(250f, 450f, TunnelCrossing.None)]   // salto: recolocación
    [InlineData(301f, 299f, TunnelCrossing.None)]   // hacia atrás
    public void Crossing_OnlyForwardAcrossTheMouths(float previous, float s, TunnelCrossing expected)
    {
        Assert.Equal(expected, TunnelZone.Crossing(previous, s, OneTunnel));
    }

    [Fact]
    public void Hearing_ARespawnIsNotACrossing()
    {
        var hearing = new TunnelHearing(OneTunnel, 1);

        Assert.Equal(TunnelCrossing.None, hearing.Update(0, 299f, true, out _));   // el primero nunca cuenta
        Assert.Equal(TunnelCrossing.Entered, hearing.Update(0, 301f, true, out _));
        hearing.Update(0, 590f, true, out _);
        hearing.Respawned(0);
        Assert.Equal(TunnelCrossing.None, hearing.Update(0, 605f, true, out float inside));
        Assert.Equal(0f, inside);
    }

    [Fact]
    public void Hearing_WithoutGroundKeepsTheLastInside()
    {
        var hearing = new TunnelHearing(OneTunnel, 1);
        hearing.Update(0, 450f, true, out _);

        Assert.Equal(TunnelCrossing.None, hearing.Update(0, 0f, false, out float inside));
        Assert.Equal(1f, inside);
    }

    // ---- 3. LowShelf ----

    private static double ShelfGainDb(double db, double frequency)
    {
        var shelf = new LowShelf(Sr);
        shelf.Set(110, db);
        int n = (int)Sr;
        var input = new float[n];
        var output = new float[n];
        for (int i = 0; i < n; i++)
        {
            input[i] = (float)Math.Sin(2 * Math.PI * frequency * i / Sr);
            output[i] = (float)shelf.Process(input[i]);
        }
        return Db(Rms(output, n / 2, n) / Rms(input, n / 2, n));
    }

    [Fact]
    public void LowShelf_AtZeroDbIsTheInputSampleBySample()
    {
        var shelf = new LowShelf(Sr);
        shelf.Set(110, 0);
        var rng = new SynthRandom(7);
        for (int i = 0; i < 10000; i++)
        {
            double x = rng.NextSigned();
            Assert.Equal(x, shelf.Process(x));
        }
    }

    [Fact]
    public void LowShelf_SevenDbLiftsTheLowsNotTheHighs()
    {
        Assert.InRange(ShelfGainDb(7, 40), 6.4, 7.4);
        Assert.InRange(ShelfGainDb(7, 2000), -0.5, 0.5);
    }

    // ---- 4 y 5. TunnelFx ----

    private static (float[] Input, float[] L, float[] R) RunFx(TunnelFx fx, double noiseSeconds, double totalSeconds, double amp)
    {
        int n = (int)(Sr * totalSeconds), noise = (int)(Sr * noiseSeconds);
        var input = new float[n];
        var rng = new SynthRandom(12345);
        for (int i = 0; i < noise; i++)
            input[i] = (float)(rng.NextSigned() * amp);
        var l = new float[n];
        var r = new float[n];
        const int Block = 256;
        var bi = new float[Block];
        var bl = new float[Block];
        var br = new float[Block];
        for (int o = 0; o < n; o += Block)
        {
            int m = Math.Min(Block, n - o);
            Array.Copy(input, o, bi, 0, m);
            fx.Mix(bi, bl, br, m);
            Array.Copy(bl, 0, l, o, m);
            Array.Copy(br, 0, r, o, m);
        }
        return (input, l, r);
    }

    [Fact]
    public void Fx_EchoAndTailLevelsLikeTheMockup()
    {
        var fx = TunnelFx.ForTrack(Sr, 12, 11);
        (float[] input, float[] l, float[] r) = RunFx(fx, 2, 3, 0.3);

        double peak = 0;
        for (int i = 0; i < l.Length; i++)
        {
            Assert.False(float.IsNaN(l[i]) || float.IsNaN(r[i]));
            peak = Math.Max(peak, Math.Max(Math.Abs(l[i]), Math.Abs(r[i])));
        }
        Assert.True(peak < 1, $"pico {peak}");

        int a = (int)Sr, b = (int)(2 * Sr);
        double during = Rms(l, a, b);
        Assert.InRange(Db(during / Rms(input, a, b)), -7.5, -4.5);
        double tail = Rms(l, b + (int)(0.51 * Sr), b + (int)(0.64 * Sr));
        Assert.InRange(Db(tail / during), -18.6, -12.6);
    }

    [Fact]
    public void Fx_DelaysFromTheTrack()
    {
        var fx = TunnelFx.ForTrack(Sr, 12, 11);

        Assert.InRange(fx.LeftDelaySamples, (int)(0.0903 * Sr), (int)(0.0905 * Sr));
        Assert.InRange(fx.RightDelaySamples, (int)(0.0728 * Sr), (int)(0.0730 * Sr));
        Assert.InRange(fx.CeilingDelaySamples, (int)(0.0640 * Sr), (int)(0.0642 * Sr));
    }

    // ---- 15. Techo de la pieza (circuito-tunel-wipeout, 7) ----

    private static float TunnelPieceApex()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        string path = Path.Combine(dir!.FullName, "assets", "track_kit", "tunnel_wipeout", "tunnel_wipeout.manifest.json");
        return KitManifest.Parse(File.ReadAllText(path))!.Section.Apex;
    }

    [Fact]
    public void Fx_TheCeilingIsTheApexOfTheTunnelPiece()
    {
        double height = TunnelFx.CeilingHeight(TunnelPieceApex());

        Assert.Equal(14.8, height, 4);
        Assert.InRange(TunnelFx.CeilingDelay(height), 0.0862, 0.0864);
        // Con la pista de 40 m, las paredes no cambian: dl 0,1370 s y dr 0,1195 s; el techo, 0,0863 s
        var fx = TunnelFx.ForTrack(Sr, 20, height);
        Assert.InRange(fx.LeftDelaySamples, (int)(0.1369 * Sr), (int)(0.1371 * Sr));
        Assert.InRange(fx.RightDelaySamples, (int)(0.1194 * Sr), (int)(0.1196 * Sr));
        Assert.InRange(fx.CeilingDelaySamples, (int)(0.0862 * Sr), (int)(0.0864 * Sr));
    }

    [Fact]
    public void Fx_WithoutTheTunnelPieceTheCeilingStaysAt11()
    {
        Assert.Equal(TunnelFx.DefaultHeight, TunnelFx.CeilingHeight(0));
        Assert.Equal(11, TunnelFx.DefaultHeight);
        // El mismo efecto que antes, muestra a muestra
        (_, float[] l0, float[] r0) = RunFx(TunnelFx.ForTrack(Sr, 20, 11), 0.5, 0.6, 0.3);
        (_, float[] l1, float[] r1) = RunFx(TunnelFx.ForTrack(Sr, 20, TunnelFx.CeilingHeight(0)), 0.5, 0.6, 0.3);
        Assert.Equal(l0, l1);
        Assert.Equal(r0, r1);
    }

    [Fact]
    public void Fx_SilenceInSilenceOut()
    {
        (_, float[] l, float[] r) = RunFx(TunnelFx.ForTrack(Sr, 20, 11), 0, 1, 0.3);

        Assert.All(l, x => Assert.Equal(0f, x));
        Assert.All(r, x => Assert.Equal(0f, x));
    }

    // ---- 9. Reset ----

    [Fact]
    public void Fx_ResetSilencesTheNextBlock()
    {
        var fx = TunnelFx.ForTrack(Sr, 20, 11);
        RunFx(fx, 0.5, 0.6, 0.3);
        fx.Reset();
        var zero = new float[256];
        var l = new float[256];
        var r = new float[256];

        fx.Mix(zero, l, r, 256);

        Assert.All(l, x => Assert.Equal(0f, x));
        Assert.All(r, x => Assert.Equal(0f, x));
    }

    // ---- 6. MouthGenerator ----

    [Fact]
    public void Mouth_LengthsAndLastSampleAtZero()
    {
        var g = new MouthGenerator(Sr);
        var buffer = new float[MouthGenerator.Capacity(Sr)];

        int enter = g.Render(true, 0.75, 1, 9, buffer);
        Assert.Equal((int)(0.55 * Sr), enter);
        Assert.Equal(0f, buffer[enter - 1]);
        int exit = g.Render(false, 0.75, 1, 9, buffer);
        Assert.Equal((int)(0.7 * Sr), exit);
        Assert.Equal(0f, buffer[exit - 1]);
    }

    [Fact]
    public void Mouth_EntrancePeakAndSameSeedSameBuffer()
    {
        var g = new MouthGenerator(Sr);
        var a = new float[MouthGenerator.Capacity(Sr)];
        var b = new float[MouthGenerator.Capacity(Sr)];

        int n = g.Render(true, 0.75, 1, 31, a);
        g.Render(true, 0.75, 1, 31, b);

        double peak = 0;
        for (int i = 0; i < n; i++)
            peak = Math.Max(peak, Math.Abs(a[i]));
        Assert.InRange(peak, 0.19, 0.39);
        Assert.Equal(a, b);
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(55f, 0.5)]
    [InlineData(200f, 1.25)]   // con boost, hasta 1,25
    public void Mouth_KFromTheSpeed(float speed, double k)
    {
        Assert.Equal(k, MouthGenerator.K(speed), 6);
    }

    [Fact]
    public void MouthRenderer_WithoutThreadDeliversTheRequest()
    {
        var renderer = new MouthRenderer(Sr, 1, threaded: false);

        renderer.Request(0, false, 1, 1.2, 5);

        Assert.True(renderer.TryTake(0, out float[] buffer, out int length));
        Assert.Equal((int)(0.7 * Sr), length);
        Assert.NotNull(buffer);
        Assert.False(renderer.TryTake(0, out _, out _));
    }

    // ---- Tu nave: graves, envío y eco ----

    private static EngineSynth Ship(float[] send, float[] ret)
    {
        var synth = new EngineSynth(Sr, 3, CoreCatalog.For("vector"))
        {
            SpeedRatio = 0.7f,
            Accelerate = true,
            TunnelSend = send,
            TunnelReturn = ret
        };
        return synth;
    }

    // ---- 8. Sin túnel, igual ----

    [Fact]
    public void Ship_OutsideTheTunnelSoundsTheSameAsWithoutIt()
    {
        var withTunnel = Ship(new float[1024], new float[1024]);
        var without = Ship(null, null);
        var a = new float[1024];
        var b = new float[1024];

        for (int k = 0; k < 100; k++)
        {
            withTunnel.Mix(a, a.Length);
            without.Mix(b, b.Length);
            Assert.Equal(b, a);
        }
    }

    [Fact]
    public void Ship_InsideTheBassRisesAndSendsToTheEffect()
    {
        var send = new float[1024];
        var synth = Ship(send, new float[1024]);
        synth.TunnelInside = 1;
        var output = new float[1024];
        for (int k = 0; k < 50; k++)
            synth.Mix(output, output.Length);

        Assert.InRange(synth.TunnelU, 0.99, 1.0);
        double bass = new EngineRecipe().TunnelBass;
        Assert.InRange(synth.TunnelBassDb, 0.99 * bass, bass);
        Assert.True(Rms(send, 0, send.Length) > 0.001);
    }

    [Fact]
    public void Ship_InTheCockpitSendsLess()
    {
        double SendLevel(bool cockpit)
        {
            var send = new float[1024];
            var synth = Ship(send, new float[1024]);
            synth.TunnelInside = 1;
            synth.Cockpit = cockpit;
            var output = new float[1024];
            double sum = 0;
            for (int k = 0; k < 80; k++)
            {
                synth.Mix(output, output.Length);
                if (k >= 40)
                    sum += Rms(send, 0, send.Length) / Math.Max(1e-12, Rms(output, 0, output.Length));
            }
            return sum;
        }

        Assert.True(SendLevel(true) < SendLevel(false) * 0.8);
    }

    [Fact]
    public void Ship_TheMouthSoundsAndStops()
    {
        var synth = Ship(new float[1024], new float[1024]);
        var g = new MouthGenerator(Sr);
        var buffer = new float[MouthGenerator.Capacity(Sr)];
        int n = g.Render(true, 1, 1.2, 4, buffer);

        synth.PlayMouth(buffer, n);
        Assert.True(synth.Mouth.Active);
        synth.StopMouth();
        Assert.False(synth.Mouth.Active);
    }

    // ---- 7. Sin basura ----

    [Fact]
    public void Mixing_the_tunnel_does_not_allocate()
    {
        var fx = TunnelFx.ForTrack(Sr, 20, 11);
        var send = new float[256];
        var ret = new float[256];
        var outL = new float[256];
        var synth = Ship(send, ret);
        synth.TunnelInside = 1;
        var g = new MouthGenerator(Sr);
        var mouth = new float[MouthGenerator.Capacity(Sr)];
        int mouthLength = g.Render(true, 1, 1.2, 4, mouth);
        var output = new float[256];
        int w = 0;
        void Step()
        {
            if (w++ % 150 == 0)
                synth.PlayMouth(mouth, mouthLength);
            synth.Cockpit = w % 90 > 45;
            synth.Mix(output, output.Length);
            fx.Mix(send, ret, outL, output.Length);
        }
        JitWarmup.Run(Step);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++)
            Step();
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
