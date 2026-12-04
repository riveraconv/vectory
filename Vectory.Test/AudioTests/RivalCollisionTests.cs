using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Golpes de choque y roce de los rivales (spec docs/sonido-8-choques.md, 6; etapa 3): por el camino de su aterrizaje
public class RivalCollisionTests
{
    private const double Sr = 44100;

    // Solo lo de fuera del tanh: las demás capas a 0
    private static RivalEngineSynth Quiet(float distance = 10f, bool cockpit = false) =>
        new(Sr, 9, 1.0) {
            Distance = distance, Cockpit = cockpit, CoreLayer = 0, ThrustLayer = 0, AntiGravLayer = 0, PassLayer = 0,
            KickLayer = 0, SignatureLayer = 0, EventsLayer = 0
        };

    private static float[] Hit(HitSoundKind kind, int seed, out int length)
    {
        var b = new float[CollisionGenerator.Capacity(Sr)];
        length = new CollisionGenerator(Sr).Render(kind, HitSoundLevel.Strong, seed, b);
        return b;
    }

    private static double Peak(float[] x, int from = 0, int to = -1)
    {
        double p = 0;
        for (int i = from; i < (to < 0 ? x.Length : to); i++)
            p = Math.Max(p, Math.Abs(x[i]));
        return p;
    }

    private static float[] Run(RivalEngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

    [Fact]
    public void A_rival_plays_its_hits_at_its_factor_through_the_landing_chain()
    {
        Assert.Equal(1f, new SynthMix().RivalCollision);
        foreach (HitSoundKind kind in new[] { HitSoundKind.Barrier, HitSoundKind.Ships })
        {
            float[] hit = Hit(kind, 3, out int n);
            foreach (bool cockpit in new[] { false, true })
            {
                RivalEngineSynth rival = Quiet(cockpit: cockpit);
                Run(rival, 0.3);
                rival.PlayHit(kind, hit, n);
                Assert.True((kind == HitSoundKind.Barrier ? rival.HitBarrier : rival.HitShips).Active);
                float[] x = Run(rival, 4.0);
                Assert.False(rival.HitBarrier.Active || rival.HitShips.Active);
                Assert.True(Peak(x) > 0.05);
                foreach (float v in x)
                    Assert.True(float.IsFinite(v) && Math.Abs(v) * Math.Min(1, 5.0 / rival.Distance) <= 1);
            }

            // De cerca y fuera de cabina: el búfer × factor × master, por el filtro de distancia abierto, sin tanh
            RivalEngineSynth near = Quiet(distance: 1f);
            Run(near, 0.3);
            near.PlayHit(kind, hit, n);
            float[] y = Run(near, 4.0);
            double ratio = Peak(y) / (near.CollisionFactor * Peak(hit, 0, n) * near.Master);
            Assert.InRange(ratio, 0.8, 1.2);
        }
    }

    [Fact]
    public void Far_away_it_is_raised_like_the_landing()
    {
        float[] hit = Hit(HitSoundKind.Barrier, 5, out int n);
        RivalEngineSynth near = Quiet(distance: 5f), far = Quiet(distance: 100f);
        Run(near, 0.3);
        Run(far, 0.3);
        near.PlayHit(HitSoundKind.Barrier, hit, n);
        far.PlayHit(HitSoundKind.Barrier, hit, n);
        double gain = RivalEngineSynth.LandingDistanceGain(100, far.Reach, far.LandingFar);
        Assert.True(gain > 1);
        // De lejos, el filtro de distancia quita agudos: más fuerte que de cerca, pero no más que la ganancia
        double ratio = Peak(Run(far, 4.0)) / Peak(Run(near, 4.0));
        Assert.InRange(ratio, 1.0, gain * 1.05);
    }

    [Fact]
    public void Beyond_400_m_hits_and_scrapes_do_not_start()
    {
        float[] hit = Hit(HitSoundKind.Ships, 2, out int n);
        RivalEngineSynth rival = Quiet(distance: 450f);
        rival.PlayHit(HitSoundKind.Ships, hit, n);
        rival.Scraping(ScrapeAction.Start, ScrapeSoundKind.Side, 4);
        Assert.False(rival.HitShips.Active);
        Assert.False(rival.Scrape.Active);
        foreach (float v in Run(rival, 0.5))
            Assert.Equal(0f, v);
    }

    [Fact]
    public void A_scrape_sounds_and_fades_without_a_click_when_crossing_400_m()
    {
        RivalEngineSynth rival = Quiet(distance: 390f);
        Run(rival, 0.3);
        rival.Scraping(ScrapeAction.Start, ScrapeSoundKind.Barrier, 6);
        float[] on = Run(rival, 1.0);
        double steady = Peak(on, on.Length / 2);
        Assert.True(steady > 0.005);
        rival.Distance = 410f;
        float[] off = Run(rival, 2.0);
        Assert.False(rival.Scrape.Active);
        // Sin escalón: la primera muestra sigue a la última, y lo demás baja
        double maxStep = Math.Abs(off[0] - on[^1]);
        for (int i = 1; i < off.Length; i++)
            maxStep = Math.Max(maxStep, Math.Abs(off[i] - (double)off[i - 1]));
        double steadyStep = 0;
        for (int i = on.Length / 2; i < on.Length; i++)
            steadyStep = Math.Max(steadyStep, Math.Abs(on[i] - (double)on[i - 1]));
        Assert.True(maxStep <= steadyStep, $"{maxStep} > {steadyStep}");
        Assert.True(Peak(off, (int)(0.8 * Sr)) < steady * 0.01);
        Assert.Equal(0f, off[^1]);
    }

    [Fact]
    public void A_scrape_changes_type_and_stops_like_in_your_ship()
    {
        RivalEngineSynth rival = Quiet();
        rival.Scraping(ScrapeAction.Start, ScrapeSoundKind.Side, 6);
        Run(rival, 0.5);
        rival.Scraping(ScrapeAction.SetType, ScrapeSoundKind.Rear, 0);
        Assert.Equal(ScrapeSoundKind.Rear, rival.Scrape.Kind);
        Assert.True(Peak(Run(rival, 0.5)) > 0.005);
        rival.Scraping(ScrapeAction.Stop, ScrapeSoundKind.Rear, 0);
        Run(rival, 2.0);
        Assert.False(rival.Scrape.Active);
    }

    [Fact]
    public void Respawn_and_a_zero_factor_silence_hits_and_scrape()
    {
        float[] hit = Hit(HitSoundKind.Barrier, 8, out int n);
        RivalEngineSynth rival = Quiet();
        rival.PlayHit(HitSoundKind.Barrier, hit, n);
        rival.Scraping(ScrapeAction.Start, ScrapeSoundKind.Barrier, 3);
        Run(rival, 0.2);
        rival.ResetDrive();
        Assert.False(rival.HitBarrier.Active || rival.Scrape.Active);
        foreach (float v in Run(rival, 0.2))
            Assert.Equal(0f, v);

        rival.PlayHit(HitSoundKind.Barrier, hit, n);
        rival.Scraping(ScrapeAction.Start, ScrapeSoundKind.Barrier, 3);
        rival.CollisionFactor = 0;
        Run(rival, 0.01);
        Assert.False(rival.HitBarrier.Active || rival.Scrape.Active);
        rival.PlayHit(HitSoundKind.Barrier, hit, n);
        rival.Scraping(ScrapeAction.Start, ScrapeSoundKind.Barrier, 3);
        Assert.False(rival.HitBarrier.Active || rival.Scrape.Active);
    }

    // Un golpe se corta con fundido (sustituido por otro más fuerte o por el tope)
    [Fact]
    public void A_cut_hit_fades_in_5_ms()
    {
        float[] hit = Hit(HitSoundKind.Ships, 4, out int n);
        RivalEngineSynth rival = Quiet(distance: 1f);
        rival.PlayHit(HitSoundKind.Ships, hit, n);
        Run(rival, 0.1);
        rival.CutHit(HitSoundKind.Ships);
        Run(rival, 0.006);
        Assert.False(rival.HitShips.Active);
    }

    // Aterrizaje y golpe a la vez: suenan los dos (sonido-8, 5.6)
    [Fact]
    public void Landing_and_hit_sound_together()
    {
        float[] hit = Hit(HitSoundKind.Barrier, 4, out int n);
        var lg = new CollisionGenerator(Sr);
        var land = new float[LandingRenderer.Capacity(Sr)];
        int ln = lg.RenderLanding(LandingSoundLevel.Strong, new EngineRecipe(), 3, land);
        RivalEngineSynth both = Quiet(), onlyHit = Quiet();
        both.PlayLanding(land, ln);
        both.PlayHit(HitSoundKind.Barrier, hit, n);
        onlyHit.PlayHit(HitSoundKind.Barrier, hit, n);
        Assert.True(both.Landing.Active && both.HitBarrier.Active);
        Assert.NotEqual(Run(onlyHit, 0.5), Run(both, 0.5));
    }

    [Fact]
    public void Mixing_rival_hits_and_scrape_does_not_allocate()
    {
        float[] hit = Hit(HitSoundKind.Ships, 7, out int n);
        var rival = new RivalEngineSynth(Sr, 9, 1.0) { SpeedRatio = 0.7f, Accelerate = true, Distance = 20f, Cockpit = true };
        var buf = new float[512];
        int w = 0;
        rival.Scraping(ScrapeAction.Start, ScrapeSoundKind.Side, 2);
        JitWarmup.Run(() => { if (w++ % 200 == 0) rival.PlayHit(HitSoundKind.Ships, hit, n); rival.Mix(buf, buf.Length); });
        rival.PlayHit(HitSoundKind.Ships, hit, n);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
            rival.Mix(buf, buf.Length);
        Assert.True(rival.HitShips.Active && rival.Scrape.Active);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // Sin choques, la salida del rival no cambia: con aterrizaje y sin él, en cabina y fuera
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_collisions_the_rival_output_does_not_change(bool cockpit)
    {
        var lg = new CollisionGenerator(Sr);
        var land = new float[LandingRenderer.Capacity(Sr)];
        int ln = lg.RenderLanding(LandingSoundLevel.Medium, new EngineRecipe(), 3, land);
        var a = new RivalEngineSynth(Sr, 9, 1.0) { SpeedRatio = 0.7f, Accelerate = true, Distance = 30f, Cockpit = cockpit };
        var b = new RivalEngineSynth(Sr, 9, 1.0) { SpeedRatio = 0.7f, Accelerate = true, Distance = 30f, Cockpit = cockpit };
        b.Scraping(ScrapeAction.Stop, ScrapeSoundKind.Barrier, 0);
        b.CutHit(HitSoundKind.Barrier);
        a.PlayLanding(land, ln);
        b.PlayLanding(land, ln);
        Assert.Equal(Run(a, 1.0), Run(b, 1.0));
    }
}
