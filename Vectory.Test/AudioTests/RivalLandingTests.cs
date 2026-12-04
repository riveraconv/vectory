using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Aterrizaje de los rivales (spec docs/sonido-7-aterrizaje.md v2.0, 5)
public class RivalLandingTests
{
    private const double Sr = 44100;

#if DEBUG
    private const double TimeSlack = 2;   // los tiempos son en Release; en Debug, con las demás pruebas a la vez, el doble
#else
    private const double TimeSlack = 1;
#endif

    // Solo el aterrizaje: las demás capas a 0
    private static RivalEngineSynth Quiet(float distance = 10f, bool cockpit = false) =>
        new(Sr, 9, 1.0) {
            Distance = distance, Cockpit = cockpit, CoreLayer = 0, ThrustLayer = 0, AntiGravLayer = 0, PassLayer = 0,
            KickLayer = 0, SignatureLayer = 0, EventsLayer = 0
        };

    private static float[] Strong(int seed, out int length)
    {
        var g = new LandingGenerator(Sr);
        var b = new float[LandingGenerator.Capacity(Sr)];
        length = g.Render(LandingSoundLevel.Strong, new EngineRecipe(), seed, b);
        return b;
    }

    private static double Peak(float[] x)
    {
        double p = 0;
        foreach (float v in x)
            p = Math.Max(p, Math.Abs(v));
        return p;
    }

    private static float[] Run(RivalEngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

    [Fact]
    public void A_rival_plays_the_landing_at_its_factor_through_its_chain_without_NaN()
    {
        Assert.Equal(1f, new SynthMix().RivalLanding);
        Assert.Equal(0.7f, new SynthMix().RivalLandingFar);
        float[] landing = Strong(3, out int n);
        foreach (bool cockpit in new[] { false, true })
        {
            RivalEngineSynth rival = Quiet(cockpit: cockpit);
            Run(rival, 0.3);
            rival.PlayLanding(landing, n);
            Assert.True(rival.Landing.Active);
            float[] x = Run(rival, 1.6);
            Assert.False(rival.Landing.Active);
            Assert.True(Peak(x) > 0.05);
            // Sin el tanh, la voz puede pasar de 1; tras la atenuación del reproductor (entero hasta 5 m, luego 5 / d), no
            foreach (float v in x)
                Assert.True(float.IsFinite(v) && Math.Abs(v) * Math.Min(1, 5.0 / rival.Distance) <= 1);
        }

        // De cerca y fuera de cabina, el búfer × su factor por el filtro de distancia (abierto), sin el tanh
        RivalEngineSynth near = Quiet(distance: 1f);
        Run(near, 0.3);
        near.PlayLanding(landing, n);
        float[] y = Run(near, 1.0);
        double ratio = Peak(y) / (near.LandingFactor * Peak(landing, n) * near.Master);
        Assert.InRange(ratio, 0.8, 1.2);
    }

    private static double Peak(float[] x, int n)
    {
        double p = 0;
        for (int i = 0; i < n; i++)
            p = Math.Max(p, Math.Abs(x[i]));
        return p;
    }

    [Fact]
    public void Far_away_it_is_raised_by_distance_over_reach_to_the_0_7()
    {
        Assert.Equal(1, RivalEngineSynth.LandingDistanceGain(3, 5, 0.7));
        Assert.Equal(Math.Pow(20, 0.7), RivalEngineSynth.LandingDistanceGain(100, 5, 0.7), 9);
        Assert.Equal(1, RivalEngineSynth.LandingDistanceGain(100, 5, 0));

        // Con el filtro de distancia apagado de por medio, a 100 m la voz sale (20)^0,7 veces más fuerte que a 5 m: tras la
        // atenuación del reproductor (5 / 100), unas 0,4 veces la de cerca
        float[] landing = Strong(8, out int n);
        double Level(float d)
        {
            RivalEngineSynth r = Quiet(distance: d);
            r.PlayLanding(landing, n);
            float[] x = Run(r, 0.05);   // el golpe de chasis, grave: el filtro de distancia apenas lo toca
            return Peak(x);
        }
        double ratio = Level(100f) / Level(5f);
        Assert.InRange(ratio, 0.8 * Math.Pow(20, 0.7), 1.2 * Math.Pow(20, 0.7));
    }

    [Fact]
    public void The_landing_has_no_Doppler()
    {
        float[] landing = Strong(4, out int n);
        RivalEngineSynth a = Quiet(), b = Quiet();
        b.DopplerTarget = 1.4f;
        Run(a, 0.3);
        Run(b, 0.3);
        a.PlayLanding(landing, n);
        b.PlayLanding(landing, n);
        Assert.Equal(Run(a, 1.0), Run(b, 1.0));
    }

    [Fact]
    public void Beyond_400_m_it_does_not_start_and_it_is_cut_when_going_away()
    {
        float[] landing = Strong(5, out int n);
        RivalEngineSynth far = Quiet(distance: 401f);
        far.PlayLanding(landing, n);
        Assert.False(far.Landing.Active);

        RivalEngineSynth rival = Quiet();
        rival.PlayLanding(landing, n);
        Run(rival, 0.1);
        rival.Distance = 450f;
        Run(rival, 0.01);
        Assert.False(rival.Landing.Active);
        rival.Distance = 10f;
        float[] back = Run(rival, 0.5);
        double later = 0;
        for (int i = (int)(0.05 * Sr); i < back.Length; i++)
            later = Math.Max(later, Math.Abs(back[i]));
        // Al volver suena un instante lo que el filtro de distancia guardaba al callar (como con la cola); el aterrizaje no vuelve
        Assert.False(rival.Landing.Active);
        Assert.Equal(0, later);
    }

    [Fact]
    public void Respawn_and_factor_0_silence_it()
    {
        float[] landing = Strong(6, out int n);
        RivalEngineSynth rival = Quiet();
        rival.PlayLanding(landing, n);
        Run(rival, 0.1);
        rival.ResetDrive();
        Assert.False(rival.Landing.Active);

        RivalEngineSynth off = Quiet();
        off.LandingFactor = 0;
        off.PlayLanding(landing, n);
        Assert.False(off.Landing.Active);
    }

    [Fact]
    public void Without_landings_the_rival_output_does_not_change()
    {
        var a = new RivalEngineSynth(Sr, 9, 1.02, CoreCatalog.Blade) { SpeedRatio = 0.8f, Accelerate = true, Distance = 30f };
        var b = new RivalEngineSynth(Sr, 9, 1.02, CoreCatalog.Blade) { SpeedRatio = 0.8f, Accelerate = true, Distance = 30f };
        b.PlayLanding(new float[16], 0);
        Assert.Equal(Run(a, 1.0), Run(b, 1.0));
    }

    [Fact]
    public void Rivals_share_one_renderer_with_a_slot_each_and_their_own_seed()
    {
        using var renderer = new LandingRenderer(Sr, 0);
        int s0 = renderer.AddSlot(), s1 = renderer.AddSlot();
        Assert.Equal(2, renderer.Slots);
        System.Threading.Thread.Sleep(300);   // el cálculo en vacío del arranque
        var clock = System.Diagnostics.Stopwatch.StartNew();
        renderer.Request(s0, LandingSoundLevel.Strong, new EngineRecipe(), 11);
        renderer.Request(s1, LandingSoundLevel.Strong, new EngineRecipe(), 12);
        float[]? a = null, b = null;
        int na = 0, nb = 0;
        while (a == null || b == null)
        {
            if (a == null)
                renderer.TryTake(s0, out a, out na);
            if (b == null)
                renderer.TryTake(s1, out b, out nb);
            System.Threading.Thread.Yield();
        }
        double ms = clock.Elapsed.TotalMilliseconds;
        Assert.True(ms < 60 * TimeSlack, $"two at once: {ms:F1} ms");   // uno detrás de otro: 30 ms cada uno
        Assert.NotSame(a, b);
        Assert.Equal(na, nb);
        float[] expectedA = Strong(11, out _), expectedB = Strong(12, out _);
        for (int i = 0; i < na; i++)
        {
            Assert.Equal(expectedA[i], a[i]);
            Assert.Equal(expectedB[i], b[i]);
        }
    }

    [Fact]
    public void Mixing_a_rival_landing_does_not_allocate()
    {
        float[] landing = Strong(7, out int n);
        var rival = new RivalEngineSynth(Sr, 9, 1.0) { SpeedRatio = 0.7f, Accelerate = true, Distance = 20f, Cockpit = true };
        var buf = new float[512];
        int w = 0;
        JitWarmup.Run(() => { if (w++ % 200 == 0) rival.PlayLanding(landing, n); rival.Mix(buf, buf.Length); });
        rival.PlayLanding(landing, n);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
            rival.Mix(buf, buf.Length);
        Assert.True(rival.Landing.Active);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
