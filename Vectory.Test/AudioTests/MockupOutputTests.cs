using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Salida de tu motor como la maqueta (spec docs/sonido-4-nucleo2-firma.md, decisión del usuario): estéreo con ruidos
// distintos en cada canal y el compresor de Web Audio de la maqueta (umbral −14 dB, ratio 4, knee 30 dB)
public class MockupOutputTests
{
    private const double Sr = 48000;

    // Medido en la maqueta (Chromium) con ruido blanco estéreo de ese RMS: cambio de nivel a la salida del compresor
    [Theory]
    [InlineData(-50, 0.59)]
    [InlineData(-18, 0.59)]
    [InlineData(-14, 0.50)]
    [InlineData(-10, 0.27)]
    [InlineData(-6, -0.17)]
    [InlineData(-3, -0.67)]
    [InlineData(0, -1.38)]
    public void The_compressor_changes_the_level_like_the_mockup(double rmsDb, double expectedDb)
    {
        var c = new BrowserCompressor(Sr);
        var rng = new SynthRandom(7);
        double a = Math.Pow(10, rmsDb / 20) * Math.Sqrt(3);
        var l = new float[512];
        var r = new float[512];
        double si = 0, so = 0;
        for (int blk = 0; blk < 300; blk++)
        {
            double bi = 0;
            for (int i = 0; i < 512; i++)
            {
                l[i] = (float)(a * rng.NextSigned());
                r[i] = (float)(a * rng.NextSigned());
                bi += l[i] * l[i] + r[i] * r[i];
            }
            c.Process(l, r, 512);
            if (blk < 100)
                continue;
            si += bi;
            for (int i = 0; i < 512; i++)
                so += l[i] * l[i] + r[i] * r[i];
        }
        Assert.InRange(10 * Math.Log10(so / si), expectedDb - 0.15, expectedDb + 0.15);
    }

    [Fact]
    public void The_compressor_makeup_is_the_one_of_chromium()
    {
        var c = new BrowserCompressor(Sr);
        Assert.Equal(0.59, 20 * Math.Log10(c.Makeup), 2);
        Assert.Equal(c.Makeup, c.StaticGain(0.01), 9);
    }

    [Fact]
    public void The_compressor_does_not_allocate()
    {
        var c = new BrowserCompressor(Sr);
        var l = new float[256];
        var r = new float[256];
        c.Process(l, r, 256);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
            c.Process(l, r, 256);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // Los dos canales: misma cuenta, ruidos distintos (en la maqueta la correlación del soplo es 0,00)
    [Theory]
    [MemberData(nameof(EngineSynthTests.Ships), MemberType = typeof(EngineSynthTests))]
    public void The_two_channels_have_the_same_level_and_different_noise(string ship)
    {
        var l = new EngineSynth(Sr, 3, CoreCatalog.For(ship), 0);
        var r = new EngineSynth(Sr, 3, CoreCatalog.For(ship), 1);
        foreach (EngineSynth s in new[] { l, r })
        {
            Array.Fill(s.Recipe.Layers, false);
            s.Recipe.Layers[EngineLayer.Core] = true;
            s.SpeedRatio = 0.6f;
            s.Accelerate = true;
        }
        var bl = new float[(int)Sr * 10];
        var br = new float[(int)Sr * 10];
        l.Mix(bl, bl.Length);
        r.Mix(br, br.Length);
        double sl = 0, sr = 0, slr = 0;
        for (int i = (int)Sr; i < bl.Length; i++)
        {
            sl += bl[i] * (double)bl[i];
            sr += br[i] * (double)br[i];
            slr += bl[i] * (double)br[i];
        }
        Assert.InRange(10 * Math.Log10(sl / sr), -0.6, 0.6);   // 9 s: las bandas estrechas fluctúan
        // HAMMER lleva un tono de osciladores, igual en los dos canales (en la maqueta, 0,19)
        Assert.InRange(slr / Math.Sqrt(sl * sr), -0.1, ship == "ship_03" ? 0.3 : 0.1);
    }

    [Fact]
    public void Channel_0_keeps_the_seeds_of_the_mono_synth()
    {
        Assert.Equal(12345, EngineSynth.NoiseSeed(12345, 0));
        Assert.NotEqual(12345, EngineSynth.NoiseSeed(12345, 1));
    }
}
