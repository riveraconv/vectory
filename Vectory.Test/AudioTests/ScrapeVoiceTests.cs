using System;
using Vectory.Audio;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.AudioTests;

// Roce continuo (spec docs/sonido-8-choques.md, 4 y 5.4; pruebas 8–11 y 16)
public class ScrapeVoiceTests
{
    private const double Sr = 48000;
    private const int Block = 128;

    // Bloques de 128 hasta seconds; devuelve lo sonado
    private static float[] Run(ScrapeVoice v, double seconds)
    {
        int blocks = (int)Math.Floor(Sr * seconds / Block);
        var all = new float[blocks * Block];
        for (int b = 0; b < blocks; b++)
            v.Mix(all, b * Block, Block);
        return all;
    }

    private static double Rms(float[] x, int from = 0)
    {
        double s = 0;
        for (int i = from; i < x.Length; i++)
            s += (double)x[i] * x[i];
        return Math.Sqrt(s / (x.Length - from));
    }

    private static double MaxStep(float[] x, int from, int to)
    {
        double m = 0;
        for (int i = Math.Max(1, from); i < to; i++)
            m = Math.Max(m, Math.Abs(x[i] - (double)x[i - 1]));
        return m;
    }

    // La maqueta con el aleatorio de SynthRandom: start con semilla 777, 0,5 s, stop y 0,3 s más, en bloques de 128.
    // Longitud, suma de cuadrados y seis muestras
    [Theory]
    [InlineData(ScrapeSoundKind.Barrier, 72.262073, -0.0023379, -0.0422808, 0.0279314, -0.0584943, 0.0422504, -0.0467445)]
    [InlineData(ScrapeSoundKind.Side, 28.879103, -0.0012244, 0.0195374, -0.0760778, 0.0447037, 0.0122320, 0.0047702)]
    [InlineData(ScrapeSoundKind.Rear, 237.408395, 0.0007160, 0.0714949, 0.0333517, -0.0790221, 0.1288810, -0.0230974)]
    public void It_matches_the_mockup_sample_by_sample(ScrapeSoundKind kind, double energy,
        double s10, double s500, double s3000, double s12000, double s23000, double s30000)
    {
        var v = new ScrapeVoice(Sr);
        v.Start(kind, 777);
        float[] a = Run(v, 0.5);
        v.Stop();
        float[] b = Run(v, 0.3);
        var all = new float[a.Length + b.Length];
        a.CopyTo(all, 0);
        b.CopyTo(all, a.Length);
        Assert.Equal(38272, all.Length);
        double ss = 0;
        foreach (float x in all)
            ss += (double)x * x;
        Assert.Equal(energy, ss, energy * 1e-4);
        int[] at = { 10, 500, 3000, 12000, 23000, 30000 };
        double[] expected = { s10, s500, s3000, s12000, s23000, s30000 };
        for (int i = 0; i < at.Length; i++)
            Assert.Equal(expected[i], all[at[i]], 1e-4);
    }

    // Prueba 8 (límite de pico 0,7: spec 1.1)
    [Fact]
    public void Barrier_scrape_has_no_NaN_and_peaks_below_0_7_and_rear_is_louder_without_sparks()
    {
        double wall = 0, rear = 0;
        for (int seed = 1; seed <= 10; seed++)
        {
            var w = new ScrapeVoice(Sr);
            w.Start(ScrapeSoundKind.Barrier, seed * 31);
            float[] x = Run(w, 2);
            foreach (float s in x)
            {
                Assert.False(float.IsNaN(s));
                Assert.True(Math.Abs(s) < 0.7, $"seed {seed}: {s}");
            }
            wall += Rms(x, 1000);

            var r = new ScrapeVoice(Sr);
            r.Start(ScrapeSoundKind.Rear, seed * 31);
            float[] y = Run(r, 2);
            Assert.Equal(0, r.SparkSamples);
            rear += Rms(y, 1000);
        }
        Assert.True(rear > wall, $"rear {rear / 10:F4} wall {wall / 10:F4}");
    }

    // Prueba 9: con ScrapeHold, a los 0,8 s del último aviso está por debajo de −45 dB
    [Fact]
    public void After_the_last_notice_it_is_below_minus_45_dB_at_0_8_s()
    {
        var gate = new CollisionSoundGate();
        var v = new ScrapeVoice(Sr);
        const double step = 1.0 / 60;
        int perStep = (int)(Sr * step);
        var buf = new float[perStep];
        double last = 0, peakLate = 0;
        for (int i = 0; i < 180; i++)
        {
            double t = i * step;
            bool contact = t < 1;
            if (contact)
                last = t;
            ScrapeAction a = gate.Scrape(0, contact ? ScrapeSoundKind.Barrier : ScrapeSoundKind.None, t);
            if (a == ScrapeAction.Start)
                v.Start(ScrapeSoundKind.Barrier, 5);
            else if (a == ScrapeAction.Stop)
                v.Stop();
            v.Mix(buf, 0, perStep);
            if (t >= last + 0.8 && t < last + 0.9)
                foreach (float s in buf)
                    peakLate = Math.Max(peakLate, Math.Abs(s));
        }
        Assert.True(peakLate < Math.Pow(10, -45 / 20.0), $"{20 * Math.Log10(peakLate):F1} dB");
    }

    // Prueba 10: cambiar de tipo sonando, sin salto ni clic de entrada
    [Theory]
    [InlineData(ScrapeSoundKind.Side, ScrapeSoundKind.Rear)]
    [InlineData(ScrapeSoundKind.Rear, ScrapeSoundKind.Side)]
    [InlineData(ScrapeSoundKind.Side, ScrapeSoundKind.Barrier)]
    [InlineData(ScrapeSoundKind.Barrier, ScrapeSoundKind.Rear)]
    public void Changing_type_while_sounding_has_no_jump_and_no_entry_click(ScrapeSoundKind from, ScrapeSoundKind to)
    {
        // Lo que ya salta cada tipo sin cambiar
        double steady = 0;
        foreach (ScrapeSoundKind k in new[] { from, to })
        {
            var s = new ScrapeVoice(Sr);
            s.Start(k, 9);
            float[] x = Run(s, 1);
            steady = Math.Max(steady, MaxStep(x, 4800, x.Length));
        }

        var v = new ScrapeVoice(Sr);
        v.Start(from, 9);
        float[] before = Run(v, 1);
        int grains = v.LiveGrains;
        v.SetType(to);
        Assert.Equal(grains, v.LiveGrains);   // sin clic de entrada
        Assert.Equal(to, v.Kind);
        float[] after = Run(v, 0.02);
        var joined = new float[after.Length + 1];
        joined[0] = before[^1];
        after.CopyTo(joined, 1);
        Assert.True(MaxStep(joined, 1, joined.Length) <= steady, $"{MaxStep(joined, 1, joined.Length):F3} > {steady:F3}");
    }

    // Prueba 11
    [Fact]
    public void Mix_does_not_allocate()
    {
        var v = new ScrapeVoice(Sr);
        var buf = new float[Block];
        v.Start(ScrapeSoundKind.Barrier, 3);
        v.Mix(buf, 0, Block);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
            v.Mix(buf, 0, Block);
        v.SetType(ScrapeSoundKind.Rear);
        v.Mix(buf, 0, Block);
        v.Stop();
        v.Mix(buf, 0, Block);
        v.Start(ScrapeSoundKind.Side, 4);
        v.Mix(buf, 0, Block);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // Prueba 16: un roce que parpadea (0,05 s sí, 0,05 s no, 2 s) arranca una vez y no se apaga
    [Fact]
    public void A_flickering_scrape_starts_once_and_never_stops()
    {
        var gate = new CollisionSoundGate();
        int starts = 0, stops = 0;
        const double step = 1.0 / 60;
        for (int i = 0; i < 120; i++)
        {
            double t = i * step;
            bool contact = ((int)Math.Floor(t / 0.05 + 1e-9) & 1) == 0;
            ScrapeAction a = gate.Scrape(3, contact ? ScrapeSoundKind.Side : ScrapeSoundKind.None, t);
            if (a == ScrapeAction.Start) starts++;
            if (a == ScrapeAction.Stop) stops++;
        }
        Assert.Equal(1, starts);
        Assert.Equal(0, stops);
    }

    [Fact]
    public void The_gate_changes_type_without_restarting_and_stops_after_the_hold()
    {
        var gate = new CollisionSoundGate();
        Assert.Equal(ScrapeAction.Start, gate.Scrape(0, ScrapeSoundKind.Side, 0));
        Assert.Equal(ScrapeAction.None, gate.Scrape(0, ScrapeSoundKind.Side, 0.1));
        Assert.Equal(ScrapeAction.SetType, gate.Scrape(0, ScrapeSoundKind.Barrier, 0.2));
        Assert.Equal(ScrapeSoundKind.Barrier, gate.ScrapeKind(0));
        Assert.Equal(ScrapeAction.None, gate.Scrape(0, ScrapeSoundKind.None, 0.3));
        Assert.Equal(ScrapeAction.Stop, gate.Scrape(0, ScrapeSoundKind.None, 0.35));
        Assert.Equal(ScrapeAction.Start, gate.Scrape(0, ScrapeSoundKind.Rear, 0.5));
        gate.ResetShip(0);
        Assert.Equal(ScrapeSoundKind.None, gate.ScrapeKind(0));
        Assert.Equal(ScrapeAction.Start, gate.Scrape(0, ScrapeSoundKind.Rear, 0.6));
    }

    // Tu nave: el roce suena en la mezcla de fuera, se calla al recolocar y con F10, y sin roces la salida no cambia
    [Fact]
    public void In_your_ship_it_sounds_and_respawn_and_F10_silence_it()
    {
        var synth = new EngineSynth(Sr, 7, CoreCatalog.Vector);
        for (int i = 0; i < synth.Recipe.Layers.Length; i++)
            synth.Recipe.Layers[i] = false;
        var buf = new float[4800];
        synth.Scraping(ScrapeAction.Start, ScrapeSoundKind.Barrier, 5);
        synth.Mix(buf, buf.Length);
        double peak = 0;
        foreach (float s in buf)
            peak = Math.Max(peak, Math.Abs(s));
        Assert.True(peak > 0.01);
        synth.ResetDrive();
        Assert.False(synth.Scrape.Active);
        synth.Mix(buf, buf.Length);
        foreach (float s in buf)
            Assert.Equal(0f, s);
        synth.Scraping(ScrapeAction.Start, ScrapeSoundKind.Side, 6);
        synth.SetCore(CoreCatalog.Blade);
        Assert.False(synth.Scrape.Active);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_scrapes_the_synth_output_does_not_change(bool cockpit)
    {
        var a = new EngineSynth(Sr, 3, CoreCatalog.Hammer) { SpeedRatio = 0.8f, Accelerate = true, Cockpit = cockpit };
        var b = new EngineSynth(Sr, 3, CoreCatalog.Hammer) { SpeedRatio = 0.8f, Accelerate = true, Cockpit = cockpit };
        b.Scraping(ScrapeAction.Stop, ScrapeSoundKind.Barrier, 0);
        var x = new float[(int)Sr];
        var y = new float[(int)Sr];
        a.Mix(x, x.Length);
        b.Mix(y, y.Length);
        Assert.Equal(x, y);
    }
}
