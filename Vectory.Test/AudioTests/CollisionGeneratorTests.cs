using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Golpes de choque en un búfer (spec docs/sonido-8-choques.md, 3 y 10, pruebas 1–5 y 7)
public class CollisionGeneratorTests
{
    private const double Sr = 48000;

    private static float[] Render(HitSoundKind kind, HitSoundLevel level, int seed, out int n, CollisionGenerator g = null,
        bool cockpit = false)
    {
        g ??= new CollisionGenerator(Sr);
        var b = new float[CollisionGenerator.Capacity(Sr)];
        n = g.Render(kind, level, seed, b, cockpit);
        return b;
    }

    // La maqueta (v1.2: siseo entre naves; fuerte entre naves, F3 fuera y F2 en cabina) con el aleatorio de SynthRandom (xorshift32, (x >> 8) / 2^24) y la
    // semilla 12345 da estos valores: longitud, suma de cuadrados y seis muestras. Comprueba la traducción capa a capa (orden
    // de los aleatorios incluido). La barrera, igual que en la etapa 1 (7b); el medio entre naves, igual que en la 1.1 (7e)
    [Theory]
    [InlineData(HitSoundKind.Barrier, HitSoundLevel.Medium, false, 177360, 422.890950, 0.3844534, 0.2970442, 0.2872656, -0.0044780, -0.0007492, 0.0001013)]
    [InlineData(HitSoundKind.Barrier, HitSoundLevel.Strong, false, 177360, 912.065453, 0.5055714, 0.5000176, 0.3785075, 0.0588741, -0.0011524, 0.0001558)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Medium, false, 142608, 167.463797, 0.2744782, -0.2737591, 0.0038686, -0.0291777, -0.0023277, 0.0000653)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Strong, false, 177648, 1160.630468, 0.8013516, 0.2448632, -0.0853084, 0.0802210, -0.0008296, -0.0022304)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Strong, true, 177648, 1028.159232, 0.5342918, 0.1237194, -0.1587121, -0.0649185, -0.0009884, -0.0022304)]
    public void It_matches_the_mockup_sample_by_sample(HitSoundKind kind, HitSoundLevel level, bool cockpit, int length, double energy,
        double s100, double s1000, double s5000, double s20000, double s60000, double s120000)
    {
        float[] b = Render(kind, level, 12345, out int n, cockpit: cockpit);
        Assert.Equal(length, n);
        double ss = 0;
        for (int i = 0; i < n; i++)
            ss += (double)b[i] * b[i];
        Assert.Equal(energy, ss, energy * 1e-4);
        int[] at = { 100, 1000, 5000, 20000, 60000, 120000 };
        double[] expected = { s100, s1000, s5000, s20000, s60000, s120000 };
        for (int i = 0; i < at.Length; i++)
            Assert.Equal(expected[i], b[at[i]], 1e-4);
    }

    // Prueba 1
    [Theory]
    [InlineData(HitSoundKind.Barrier, HitSoundLevel.Medium, 3.69)]
    [InlineData(HitSoundKind.Barrier, HitSoundLevel.Strong, 3.69)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Medium, 2.97)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Strong, 3.70)]
    public void The_buffer_lasts_3_69_s_on_the_barrier_and_2_97_s_between_ships_and_fades_to_0(HitSoundKind kind,
        HitSoundLevel level, double seconds)
    {
        // Con la vista en cabina o fuera (el fuerte entre naves, F2 o F3: los dos duran 3,70 s)
        foreach (bool cockpit in new[] { false, true })
        {
            float[] b = Render(kind, level, 7, out int n, cockpit: cockpit);
            Assert.InRange(n / Sr, seconds - 128 / Sr, seconds + 0.01);
            Assert.Equal(n, (int)Math.Floor(Sr * CollisionGenerator.Seconds(kind, level, cockpit)));
            Assert.Equal(0f, b[n - 1]);
            int fade = (int)Math.Floor(Sr * 0.06);
            // en la bajada, cada muestra (antes, por debajo de 1) va multiplicada por i / fade; después del búfer, nada
            for (int i = 1; i < fade; i++)
                Assert.True(Math.Abs(b[n - 1 - i]) <= (float)i / fade);
            for (int i = n; i < b.Length; i++)
                Assert.Equal(0f, b[i]);
        }
    }

    // Prueba 2
    [Fact]
    public void Ships_have_two_gonks_and_a_twin_door_and_the_barrier_one_gonk_without_twin()
    {
        var g = new CollisionGenerator(Sr);
        Render(HitSoundKind.Ships, HitSoundLevel.Medium, 3, out _, g);
        Assert.Equal(2, g.Gonks);
        Assert.Equal(72, g.GonkFrequencies[0]);
        Assert.Equal(84.5, g.GonkFrequencies[1]);
        Assert.Equal(0, g.GonkOffsets[0]);
        Assert.Equal((int)Math.Floor(Sr * 0.005), g.GonkOffsets[1]);
        Assert.Equal((int)Math.Floor(Sr * 0.009), g.DoorTwinOffset);

        Render(HitSoundKind.Barrier, HitSoundLevel.Strong, 3, out _, g);
        Assert.Equal(1, g.Gonks);
        Assert.Equal(62, g.GonkFrequencies[0]);
        Assert.Equal(-1, g.DoorTwinOffset);
    }

    // 3.6 (v1.2): el fuerte entre naves, dos gonks de 62 y 73 Hz (el segundo a 6 ms) y gemelo a 9 ms; F3 con la banda que baja y
    // un crash de más, F2 sin banda y con dos
    [Fact]
    public void The_strong_hit_between_ships_is_F3_outside_and_F2_in_the_cockpit()
    {
        var g = new CollisionGenerator(Sr);
        foreach (bool cockpit in new[] { false, true })
        {
            Render(HitSoundKind.Ships, HitSoundLevel.Strong, 3, out _, g, cockpit);
            Assert.Equal(2, g.Gonks);
            Assert.Equal(62, g.GonkFrequencies[0]);
            Assert.Equal(73, g.GonkFrequencies[1]);
            Assert.Equal((int)Math.Floor(Sr * 0.006), g.GonkOffsets[1]);
            Assert.Equal((int)Math.Floor(Sr * 0.009), g.DoorTwinOffset);
            Assert.False(g.HasSizzle);
            Assert.Equal(cockpit ? 3 : 2, g.Crashes);
            Assert.Equal(!cockpit, g.HasBend);
            Assert.Equal(cockpit ? 12 : 9, g.CrunchGrains);
        }
        // El medio y la barrera no dependen de la vista
        foreach (HitSoundKind kind in new[] { HitSoundKind.Barrier, HitSoundKind.Ships })
            foreach (HitSoundLevel level in new[] { HitSoundLevel.Medium, HitSoundLevel.Strong })
            {
                if (kind == HitSoundKind.Ships && level == HitSoundLevel.Strong)
                    continue;
                Assert.Equal(Render(kind, level, 4, out _), Render(kind, level, 4, out _, cockpit: true));
            }
    }

    // Prueba 3
    [Theory]
    [InlineData(HitSoundKind.Barrier, HitSoundLevel.Medium, 6)]
    [InlineData(HitSoundKind.Barrier, HitSoundLevel.Strong, 9)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Medium, 6)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Strong, 9)]
    public void Crunch_has_the_grains_of_the_spec(HitSoundKind kind, HitSoundLevel level, int grains)
    {
        var g = new CollisionGenerator(Sr);
        Render(kind, level, 5, out _, g);
        Assert.Equal(grains, g.CrunchGrains);
    }

    // Pruebas 4 y 7 (límite de la barrera fuerte, 0,98: spec 1.1; fuerte entre naves, F3 0,98 y F2 0,96: spec 1.2)
    [Theory]
    [InlineData(HitSoundKind.Barrier, HitSoundLevel.Strong, false, 0.98)]
    [InlineData(HitSoundKind.Barrier, HitSoundLevel.Medium, false, 0.86)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Strong, false, 0.98)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Strong, true, 0.96)]
    [InlineData(HitSoundKind.Ships, HitSoundLevel.Medium, false, 0.75)]
    public void In_20_seeds_the_peak_stays_below_the_limit_without_NaN(HitSoundKind kind, HitSoundLevel level, bool cockpit,
        double limit)
    {
        var g = new CollisionGenerator(Sr);
        var b = new float[CollisionGenerator.Capacity(Sr)];
        for (int seed = 1; seed <= 20; seed++)
        {
            int n = g.Render(kind, level, seed * 7919, b, cockpit);
            for (int i = 0; i < n; i++)
            {
                Assert.False(float.IsNaN(b[i]));
                Assert.True(Math.Abs(b[i]) < limit, $"seed {seed * 7919}, sample {i}: {b[i]}");
            }
        }
    }

    // Prueba 7b (spec 1.1): entre naves no hay chispas de soldadura; en la barrera, sí
    [Fact]
    public void Ships_hiss_instead_of_sizzle_and_the_barrier_keeps_its_sizzle()
    {
        var g = new CollisionGenerator(Sr);
        Render(HitSoundKind.Ships, HitSoundLevel.Strong, 2, out _, g);
        Assert.False(g.HasSizzle);
        Render(HitSoundKind.Barrier, HitSoundLevel.Strong, 2, out _, g);
        Assert.True(g.HasSizzle);
    }

    // Prueba 7c: el siseo solo, valor eficaz de los primeros 0,4 s ≈ 0,015 / 0,029 (± 25 %) y pico por debajo de 0,2
    [Theory]
    [InlineData(HitSoundLevel.Medium, 0.015)]
    [InlineData(HitSoundLevel.Strong, 0.029)]
    public void The_hiss_alone_has_the_level_of_the_spec(HitSoundLevel level, double rms)
    {
        var g = new CollisionGenerator(Sr);
        var b = new float[CollisionGenerator.Capacity(Sr)];
        int window = (int)Math.Floor(Sr * 0.4);
        double sum = 0, peak = 0;
        for (int seed = 1; seed <= 20; seed++)
        {
            int n = g.RenderHiss(level, seed * 7919, b);
            double ss = 0;
            for (int i = 0; i < window; i++)
                ss += (double)b[i] * b[i];
            sum += Math.Sqrt(ss / window);
            for (int i = 0; i < n; i++)
                peak = Math.Max(peak, Math.Abs(b[i]));
        }
        Assert.InRange(sum / 20, rms * 0.75, rms * 1.25);
        Assert.True(peak < 0.2, $"{peak:F3}");
    }

    // Prueba 5
    [Fact]
    public void The_same_seed_gives_the_same_buffer_and_another_seed_another()
    {
        float[] a = Render(HitSoundKind.Barrier, HitSoundLevel.Strong, 11, out int n);
        float[] b = Render(HitSoundKind.Barrier, HitSoundLevel.Strong, 11, out _);
        float[] c = Render(HitSoundKind.Barrier, HitSoundLevel.Strong, 12, out _);
        Assert.Equal(a, b);
        bool differs = false;
        for (int i = 0; i < n && !differs; i++)
            differs = a[i] != c[i];
        Assert.True(differs);
    }

    // 7f: el calculador pasa la vista con la que se pidió (tu nave y rivales piden con tu vista)
    [Fact]
    public void The_renderer_renders_with_the_view_it_was_asked_with()
    {
        using var renderer = new CollisionRenderer(Sr, 1, threaded: false);
        foreach (bool cockpit in new[] { false, true })
        {
            renderer.Request(0, HitSoundKind.Ships, HitSoundLevel.Strong, 0.72, 0.8, 99, cockpit);
            Assert.True(renderer.TryTake(0, out float[] got, out int n));
            float[] expected = Render(HitSoundKind.Ships, HitSoundLevel.Strong, 99, out int m, cockpit: cockpit);
            Assert.Equal(m, n);
            for (int i = 0; i < n; i++)
                Assert.Equal(expected[i], got[i]);
        }
    }

    [Fact]
    public void A_hit_does_not_allocate()
    {
        var g = new CollisionGenerator(Sr);
        var b = new float[CollisionGenerator.Capacity(Sr)];
        g.Render(HitSoundKind.Barrier, HitSoundLevel.Strong, 1, b);
        g.Render(HitSoundKind.Ships, HitSoundLevel.Strong, 1, b);
        long before = GC.GetAllocatedBytesForCurrentThread();
        g.Render(HitSoundKind.Barrier, HitSoundLevel.Strong, 2, b);
        g.Render(HitSoundKind.Ships, HitSoundLevel.Medium, 3, b);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
