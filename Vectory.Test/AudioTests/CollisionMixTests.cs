using System;
using System.Threading;
using Vectory.Audio;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.AudioTests;

// Golpes de choque en tu nave: hilo, voces y mezcla (spec docs/sonido-8-choques.md, 3.1, 6 y 7; pruebas 19 y 20)
public class CollisionMixTests
{
    private const double Sr = 48000;

    private static float[] Rendered(HitSoundKind kind, HitSoundLevel level, int seed, out int n)
    {
        var g = new CollisionGenerator(Sr);
        var b = new float[CollisionGenerator.Capacity(Sr)];
        n = g.Render(kind, level, seed, b);
        return b;
    }

    private static EngineSynth QuietSynth(bool cockpit)
    {
        // Sin capas y parada: solo suena lo que se le dé
        var synth = new EngineSynth(Sr, 7, CoreCatalog.Vector) { Cockpit = cockpit };
        for (int i = 0; i < synth.Recipe.Layers.Length; i++)
            synth.Recipe.Layers[i] = false;
        return synth;
    }

    private static double Peak(float[] x, int from, int to)
    {
        double p = 0;
        for (int i = from; i < to; i++)
            p = Math.Max(p, Math.Abs(x[i]));
        return p;
    }

    [Fact]
    public void On_its_thread_each_slot_gets_its_hit_and_it_is_the_same_buffer()
    {
        using var renderer = new CollisionRenderer(Sr, 2);
        var r = new EngineRecipe();
        renderer.Request(0, HitSoundKind.Barrier, HitSoundLevel.Strong, r.HitG[1], r.HitK[1], 9);
        renderer.Request(1, HitSoundKind.Ships, HitSoundLevel.Medium, r.HitG[0], r.HitK[0], 10);
        var g = new CollisionGenerator(Sr);
        var expected = new float[CollisionGenerator.Capacity(Sr)];
        for (int slot = 0; slot < 2; slot++)
        {
            float[] hit;
            int n;
            while (!renderer.TryTake(slot, out hit, out n))
                Thread.Yield();
            int m = slot == 0
                ? g.Render(HitSoundKind.Barrier, HitSoundLevel.Strong, r.HitG[1], r.HitK[1], 9, expected)
                : g.Render(HitSoundKind.Ships, HitSoundLevel.Medium, r.HitG[0], r.HitK[0], 10, expected);
            Assert.Equal(m, n);
            for (int i = 0; i < n; i++)
                Assert.Equal(expected[i], hit[i]);
        }
    }

    [Fact]
    public void Cancelled_hits_are_not_delivered_and_the_buffers_that_sound_are_not_rewritten()
    {
        using var renderer = new CollisionRenderer(Sr, 2);
        Thread.Sleep(300);   // que acabe el de calentar
        renderer.Request(0, HitSoundKind.Barrier, HitSoundLevel.Strong, 0.72, 0.8, 4);
        renderer.CancelAll();
        while (renderer.Busy)
            Thread.Yield();
        Assert.False(renderer.TryTake(0, out _, out _));

        var sync = new CollisionRenderer(Sr, 1, threaded: false);
        sync.Request(0, HitSoundKind.Barrier, HitSoundLevel.Medium, 0.5, 0.6, 1);
        sync.TryTake(0, out float[] first, out _);
        sync.Request(0, HitSoundKind.Barrier, HitSoundLevel.Strong, 0.72, 0.8, 2);
        sync.TryTake(0, out float[] second, out _);
        sync.Request(0, HitSoundKind.Barrier, HitSoundLevel.Strong, 0.72, 0.8, 3);
        sync.TryTake(0, out float[] third, out _);
        Assert.NotSame(first, second);
        Assert.NotSame(second, third);
        Assert.NotSame(first, third);
    }

    [Fact]
    public void Out_of_the_cockpit_both_hits_sound_together_as_they_are()
    {
        float[] wall = Rendered(HitSoundKind.Barrier, HitSoundLevel.Strong, 3, out int nw);
        float[] ship = Rendered(HitSoundKind.Ships, HitSoundLevel.Medium, 4, out int ns);
        var synth = QuietSynth(false);
        synth.PlayHit(HitSoundKind.Barrier, wall, nw);
        synth.PlayHit(HitSoundKind.Ships, ship, ns);
        var buf = new float[4800];
        synth.Mix(buf, buf.Length);
        double master = synth.Recipe.Master;
        for (int i = 0; i < buf.Length; i += 97)
            Assert.Equal((wall[i] + ship[i]) * master, buf[i], 4);
    }

    // Prueba 20
    [Fact]
    public void Respawn_and_F10_silence_the_hits_at_once()
    {
        float[] wall = Rendered(HitSoundKind.Barrier, HitSoundLevel.Strong, 3, out int n);
        var synth = QuietSynth(false);
        synth.PlayHit(HitSoundKind.Barrier, wall, n);
        synth.PlayHit(HitSoundKind.Ships, wall, n);
        var buf = new float[4800];
        synth.Mix(buf, buf.Length);
        Assert.True(synth.HitBarrier.Active && synth.HitShips.Active);
        synth.ResetDrive();
        Assert.False(synth.HitBarrier.Active || synth.HitShips.Active);
        synth.Mix(buf, buf.Length);
        Assert.Equal(0, Peak(buf, 0, buf.Length));

        synth.PlayHit(HitSoundKind.Barrier, wall, n);
        synth.SetCore(CoreCatalog.Blade);
        Assert.False(synth.HitBarrier.Active);
    }

    [Fact]
    public void A_cut_hit_fades_out_in_5_ms()
    {
        float[] wall = Rendered(HitSoundKind.Barrier, HitSoundLevel.Medium, 3, out int n);
        var synth = QuietSynth(false);
        synth.PlayHit(HitSoundKind.Barrier, wall, n);
        var buf = new float[4800];
        synth.Mix(buf, buf.Length);
        synth.CutHit(HitSoundKind.Barrier);
        synth.Mix(buf, (int)(0.005 * Sr) + 1);
        Assert.False(synth.HitBarrier.Active);
    }

    // Prueba 19: sin golpes, la salida no cambia (tampoco con un aterrizaje sonando)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_hits_the_synth_output_and_the_landing_do_not_change(bool cockpit)
    {
        var landing = new float[LandingRenderer.Capacity(Sr)];
        int ln = new CollisionGenerator(Sr).RenderLanding(LandingSoundLevel.Strong, new EngineRecipe(), 5, landing);
        var a = new EngineSynth(Sr, 3, CoreCatalog.Hammer) { SpeedRatio = 0.8f, Accelerate = true, Cockpit = cockpit };
        var b = new EngineSynth(Sr, 3, CoreCatalog.Hammer) { SpeedRatio = 0.8f, Accelerate = true, Cockpit = cockpit };
        b.PlayHit(HitSoundKind.Barrier, new float[16], 0);
        var x = new float[(int)Sr];
        var y = new float[(int)Sr];
        a.Mix(x, 4800);
        b.Mix(y, 4800);
        a.PlayLanding(landing, ln);
        b.PlayLanding(landing, ln);
        a.Mix(x, x.Length);
        b.Mix(y, y.Length);
        Assert.Equal(x, y);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hits_have_no_NaN_and_stay_bounded_after_the_mix(bool cockpit)
    {
        var g = new CollisionGenerator(Sr);
        var hit = new float[CollisionGenerator.Capacity(Sr)];
        for (int seed = 1; seed <= 3; seed++)
        {
            int n = g.Render(HitSoundKind.Barrier, HitSoundLevel.Strong, seed, hit);
            var synth = QuietSynth(cockpit);
            var buf = new float[(int)(1.0 * Sr)];
            synth.Mix(buf, 4800);
            synth.PlayHit(HitSoundKind.Barrier, hit, n);
            synth.Mix(buf, buf.Length);
            double peak = Peak(buf, 0, buf.Length);
            // En cabina el realce de graves sube el golpe, como el aterrizaje (lo recoge el limitador de Master)
            Assert.True(double.IsFinite(peak) && peak <= (cockpit ? 1.4 : 1), $"seed {seed} cockpit {cockpit}: {peak:F3}");
        }
    }

    [Fact]
    public void Playing_a_hit_does_not_allocate()
    {
        float[] wall = Rendered(HitSoundKind.Barrier, HitSoundLevel.Strong, 3, out int n);
        var synth = QuietSynth(true);
        var buf = new float[256];
        synth.PlayHit(HitSoundKind.Barrier, wall, n);
        synth.Mix(buf, buf.Length);
        long before = GC.GetAllocatedBytesForCurrentThread();
        synth.PlayHit(HitSoundKind.Ships, wall, n);
        synth.Mix(buf, buf.Length);
        synth.CutHit(HitSoundKind.Barrier);
        synth.Mix(buf, buf.Length);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());

        var gate = new CollisionSoundGate();
        gate.Barrier(1, HitSoundLevel.Medium, 0, 5);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
            gate.Ships(i % 7, 7, -1, HitSoundLevel.Strong, i * 0.1, 1, 2);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}

// Tiempos de los golpes (prueba 6): el mejor de 8 intentos, con los límites de la spec en Release. En Debug, el triple: sin
// optimizar, el fuerte entre naves de la 1.2 (tres crash en F2) tarda unos 60 ms (en Release, 20,5 ms F2, 18,2 F3 y 11,6 la
// barrera)
[Collection("Timing")]
public class CollisionTimingTests
{
    private const double Sr = 48000;
    private const int Attempts = 8;
#if DEBUG
    private const double Slack = 3;
#else
    private const double Slack = 1;
#endif

    // Los más largos: la barrera fuerte y el fuerte entre naves (F3 fuera, F2 en cabina; 1.2)
    [Theory]
    [InlineData(HitSoundKind.Barrier, false)]
    [InlineData(HitSoundKind.Ships, false)]
    [InlineData(HitSoundKind.Ships, true)]
    public void The_longest_hit_takes_less_than_25_ms(HitSoundKind kind, bool cockpit)
    {
        var g = new CollisionGenerator(Sr);
        var b = new float[CollisionGenerator.Capacity(Sr)];
        g.Render(kind, HitSoundLevel.Strong, 1, b, cockpit);
        double best = double.MaxValue;
        for (int seed = 2; seed < 2 + Attempts; seed++)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            g.Render(kind, HitSoundLevel.Strong, seed, b, cockpit);
            best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
        }
        Assert.True(best < 25 * Slack, $"{best:F1} ms");
    }

    [Fact]
    public void A_requested_hit_arrives_in_less_than_30_ms()
    {
        using var renderer = new CollisionRenderer(Sr, 2);
        Thread.Sleep(300);
        double best = double.MaxValue;
        for (int i = 0; i < Attempts; i++)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            renderer.Request(0, HitSoundKind.Barrier, HitSoundLevel.Strong, 0.72, 0.8, 20 + i);
            while (!renderer.TryTake(0, out _, out _))
                Thread.Yield();
            best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
        }
        Assert.True(best < 30 * Slack, $"{best:F1} ms");
    }
}
