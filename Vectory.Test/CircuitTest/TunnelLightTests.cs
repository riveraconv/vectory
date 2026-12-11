using System.Numerics;
using System.Text.RegularExpressions;
using Vectory.Circuit;
using Vectory.Test.AudioTests;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Túnel 2.0 del kit, materiales y luz (spec docs/circuito-tunel-wipeout.md, 11, pruebas 10–14 y 16): los patrones de
// KitEmissive (su espejo puro TunnelLightPatterns), las luces reales (TunnelLightLayout) y el ambiente (TunnelAmbient)
public class TunnelLightTests
{
    private const float Lap = 5000f;

    // Un túnel en a = 1000 de largo lt, con un punto de luz por lado cada 8 m desde 4 (los L_TunnelLight_* con módulos de 24)
    private static TunnelLightLayout Layout(float lt = 480f, float pitch = 8f, TunnelLightSettings? settings = null)
    {
        const float a = 1000f;
        var points = new List<KitLightPoint>();
        for (float ls = pitch * 0.5f; ls <= lt; ls += pitch)
        {
            points.Add(new KitLightPoint(new Vector3(18.246f, 12.191f, a + ls), a + ls, 6f, 30f, "TunnelLight", 1));
            points.Add(new KitLightPoint(new Vector3(-18.246f, 12.191f, a + ls), a + ls, 6f, 30f, "TunnelLight", -1));
        }
        return new TunnelLightLayout(new List<TrackSpan> { new(a, a + lt) }, points, Lap, settings);
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        return dir!.FullName;
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine(Root(), Path.Combine(parts)));

    // (ls, w) de las luces encendidas de un lado, por ls
    private static List<(float Ls, float W)> Side(TunnelLightLayout layout, int side)
    {
        var result = new List<(float, float)>();
        for (int i = side * TunnelLightLayout.PerSide; i < (side + 1) * TunnelLightLayout.PerSide; i++)
        {
            int p = layout.PointOf(i);
            if (p >= 0)
                result.Add((layout.LocalSOf(p), layout.WeightOf(i)));
        }
        result.Sort((x, y) => x.Item1.CompareTo(y.Item1));
        return result;
    }

    // ---- 10. Cometas ----

    [Fact]
    public void Comets_PeakAtHalfPhaseAndNothingAtZero()
    {
        // s − 190 · t = 75 → fract(75 / 150) = 0,5
        float p = TunnelLightPatterns.Comet(75f, 0f);
        Assert.Equal(1f, p, 4);
        Assert.Equal(4.5f, TunnelLightPatterns.Intensity(TunnelLightPatterns.CometBase, TunnelLightPatterns.CometAmplitude, p), 4);
        Assert.Equal(1f, TunnelLightPatterns.Comet(75f + 190f * 2f, 2f), 3);

        // fract 0
        Assert.True(TunnelLightPatterns.Comet(0f, 0f) < 1e-6f);
        Assert.True(TunnelLightPatterns.Comet(150f, 0f) < 1e-6f);
    }

    [Fact]
    public void Comets_RunForward()
    {
        // El pico que está en s = 75 con t = 0 está en 75 + 190 · 0,1 con t = 0,1
        Assert.Equal(1f, TunnelLightPatterns.Comet(75f + 19f, 0.1f), 3);
    }

    // ---- 11. Latido ----

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(0.2f, 0.6f)]
    [InlineData(0.5f, 0f)]
    [InlineData(0.99f, 0.96f)]
    public void Beat_IsTheTunnelBeat(float phase, float expected)
    {
        Assert.Equal(expected, TunnelBeat.Beat(phase), 2);
        // Con s = 0, la fase es t · 1,1
        float t = phase / TunnelBeat.DefaultFrequency;
        Assert.Equal(TunnelBeat.Beat(phase), TunnelLightPatterns.Beat(0f, t), 3);
    }

    [Fact]
    public void Beat_AdvancesAt250MetresPerSecond()
    {
        Assert.Equal(TunnelLightPatterns.Beat(0f, 0.3f), TunnelLightPatterns.Beat(250f, 1.3f), 3);
    }

    // Las de TunnelPanelsTests (túnel de paneles, borrado): a 250 m de la entrada, el mismo latido llega 1 s más tarde
    [Fact]
    public void Beat_PhaseAdvancesThroughTheTunnel()
    {
        Assert.Equal(TunnelBeat.Phase(1f, 0f), TunnelBeat.Phase(2f, 250f), 4);
        Assert.Equal(0f, TunnelBeat.Phase(0f, 0f));
    }

    // ---- 12. Seguidilla ----

    [Fact]
    public void Chase_IntensityIs4AtHalfPhase()
    {
        // 1,4 · t − s / 90 = −0,5 → fract 0,5
        float p = TunnelLightPatterns.Chase(45f, 0f);
        Assert.Equal(1f, p, 4);
        Assert.Equal(4f, TunnelLightPatterns.Intensity(TunnelLightPatterns.ChaseBase, TunnelLightPatterns.ChaseAmplitude, p), 4);
        Assert.True(TunnelLightPatterns.Chase(0f, 0f) < 1e-6f);
    }

    [Fact]
    public void Chase_RunsTowardsTheMouth()
    {
        // Con más tiempo, el pulso está más adelante (más s): hacia la boca
        Assert.Equal(1f, TunnelLightPatterns.Chase(45f + 90f * 1.4f * 0.1f, 0.1f), 3);
    }

    [Fact]
    public void Breath_And_Peak()
    {
        Assert.Equal(1f, TunnelLightPatterns.Breath(0f, MathF.PI / 2f / TunnelLightPatterns.BreathRate), 4);
        Assert.Equal(0f, TunnelLightPatterns.Breath(0f, -MathF.PI / 2f / TunnelLightPatterns.BreathRate), 4);
        // Hacia blanco: clamp(A · p / 6, 0, 0,4)
        Assert.Equal(0.4f, TunnelLightPatterns.Peak(TunnelLightPatterns.CometAmplitude, 1f), 4);
        Assert.Equal(0.25f / 6f, TunnelLightPatterns.Peak(TunnelLightPatterns.BreathAmplitude, 1f), 4);
        Assert.Equal(0f, TunnelLightPatterns.Peak(TunnelLightPatterns.ChaseAmplitude, 0f), 4);
    }

    // Las cifras del shader son las de TunnelLightPatterns y TunnelBeat
    [Fact]
    public void Shader_UsesTheSameNumbers()
    {
        string shader = Read("shaders", "track_kit", "kit_emissive.gdshader");
        Assert.Contains("uniform float comet_speed = 190.0;", shader);
        Assert.Contains("uniform float comet_spacing = 150.0;", shader);
        Assert.Contains("uniform float comet_width = 0.03;", shader);
        Assert.Contains("uniform float beat_speed = 250.0;", shader);
        Assert.Contains("uniform float beat_frequency = 1.1;", shader);
        Assert.Contains("uniform float breath_rate = 2.5;", shader);
        Assert.Contains("uniform float breath_scale = 0.15;", shader);
        Assert.Contains("uniform float chase_rate = 1.4;", shader);
        Assert.Contains("uniform float chase_length = 90.0;", shader);
        Assert.Contains("uniform float chase_width = 0.07;", shader);
        Assert.Equal(250f, TunnelBeat.DefaultSpeed);
        Assert.Equal(1.1f, TunnelBeat.DefaultFrequency);
    }

    [Theory]
    [InlineData("M_TunnelLine", 8, "2.6", "6.4")]   // base y cometas subidas a ojo (decisión del usuario: se veían poco)
    [InlineData("M_TunnelLineCenter", 9, "1.6", "0.4")]
    [InlineData("M_TunnelMouthEdge", 10, "1.6", "0.25")]
    [InlineData("M_TunnelBeacon", 11, "0.5", "3.5")]
    public void Materials_PatternAndIntensities(string name, int pattern, string baseI, string amp)
    {
        string tres = Read("assets", "track_kit", "tunnel_wipeout", "materials", name + ".tres");
        Assert.Contains($"shader_parameter/pattern = {pattern}\n", tres.Replace("\r\n", "\n"));
        Assert.Contains($"shader_parameter/anim_base = {baseI}\n", tres.Replace("\r\n", "\n"));
        Assert.Contains($"shader_parameter/anim_amp = {amp}\n", tres.Replace("\r\n", "\n"));
    }

    // Todos los colores de los materiales del túnel existen en Palette
    [Fact]
    public void Materials_ColorsAreInPalette()
    {
        string palette = Read("scripts", "Core", "Palette.cs");
        string dir = Path.Combine(Root(), "assets", "track_kit", "tunnel_wipeout", "materials");
        string[] files = Directory.GetFiles(dir, "*.tres");
        Assert.Equal(10, files.Length);
        foreach (string file in files)
        {
            string tres = File.ReadAllText(file);
            Match block = Regex.Match(tres, "metadata/palette = \\{(.*?)\\}", RegexOptions.Singleline);
            Assert.True(block.Success, file);
            foreach (Match m in Regex.Matches(block.Groups[1].Value, "\"[a-z_]+\": \"(\\w+)\""))
                Assert.Matches($"public static readonly Color {m.Groups[1].Value} =", palette);
        }
    }

    // ---- 13. Luces reales ----

    [Fact]
    public void Lights_At100_FourPerSideWithTheirWindow()
    {
        TunnelLightLayout layout = Layout();
        layout.Update(1100f, 0f);
        float[] expected = { 0.306f, 0.826f, 1f, 0.826f };
        for (int side = 0; side < 2; side++)
        {
            List<(float Ls, float W)> lights = Side(layout, side);
            Assert.Equal(new[] { 92f, 100f, 108f, 116f }, lights.ConvertAll(l => l.Ls));
            for (int k = 0; k < 4; k++)
                Assert.Equal(expected[k], lights[k].W, 3);
        }
        Assert.True(layout.UsesTunnel(1100f));
    }

    [Fact]
    public void Lights_EnergyIsEWTimesTheBeat()
    {
        TunnelLightLayout layout = Layout();
        const float time = 3.7f;
        layout.Update(1100f, time);
        for (int i = 0; i < TunnelLightLayout.Slots; i++)
        {
            int p = layout.PointOf(i);
            Assert.True(p >= 0);
            float beat = TunnelBeat.Beat(TunnelBeat.Phase(time, layout.SOf(p)));
            Assert.Equal(6f * layout.WeightOf(i) * (1f + 0.3f * beat), layout.EnergyOf(i), 4);
        }
    }

    [Fact]
    public void Lights_At_Minus50_TheGroupIsTheBarrier()
    {
        TunnelLightLayout layout = Layout();
        layout.Update(950f, 0f);
        Assert.Equal(0f, layout.GroupWeight(950f));
        Assert.False(layout.UsesTunnel(950f));
        for (int i = 0; i < TunnelLightLayout.Slots; i++)
            Assert.Equal(-1, layout.PointOf(i));
    }

    [Fact]
    public void Lights_At_Minus10_OnlyTheOneAt4OnBothSides()
    {
        TunnelLightLayout layout = Layout();
        layout.Update(990f, 0f);
        Assert.True(layout.UsesTunnel(990f));
        for (int side = 0; side < 2; side++)
        {
            List<(float Ls, float W)> lights = Side(layout, side);
            Assert.Single(lights);
            Assert.Equal(4f, lights[0].Ls, 4);
            Assert.Equal(0.902f, lights[0].W, 3);
        }
    }

    [Fact]
    public void Lights_SpanFromAMinus40ToBPlus25()
    {
        TunnelLightLayout layout = Layout();
        Assert.Equal(-1, layout.TunnelAt(959.9f, out _));
        Assert.Equal(0, layout.TunnelAt(960.1f, out float d));
        Assert.Equal(-39.9f, d, 3);
        Assert.Equal(0, layout.TunnelAt(1504.9f, out _));
        Assert.Equal(-1, layout.TunnelAt(1505.1f, out _));
    }

    // Sin saltos (manual 12): ni en el peso de cada luz al entrar, salir o recolocarse, ni en la fila de la barrera; y el
    // grupo solo cambia con todas las del túnel a 0
    [Theory]
    [InlineData(480f, 8f)]
    [InlineData(400f, 400f / 17f / 3f)]   // Circuit_Tunnel-Test: 17 módulos de 23,53 m
    [InlineData(36f, 6f)]                 // túnel corto, puntos más juntos
    public void Lights_NoJumps(float lt, float pitch)
    {
        TunnelLightLayout layout = Layout(lt, pitch);
        var previous = new float[layout.Count];
        var current = new float[layout.Count];
        float previousGroup = 0f;
        bool previousTunnel = false;
        const float step = 0.05f;
        for (float s = 900f; s < 1000f + lt + 60f; s += step)
        {
            layout.Update(s, 0f);
            Array.Clear(current);
            float total = 0f;
            for (int i = 0; i < TunnelLightLayout.Slots; i++)
            {
                int p = layout.PointOf(i);
                if (p >= 0)
                {
                    current[p] = layout.WeightOf(i);
                    total += current[p];
                }
            }
            for (int p = 0; p < layout.Count; p++)
                Assert.True(MathF.Abs(current[p] - previous[p]) < 0.03f, $"s {s}: point {p} {previous[p]} → {current[p]}");
            float group = layout.GroupWeight(s);
            Assert.True(MathF.Abs(group - previousGroup) < 0.03f, $"s {s}: group {previousGroup} → {group}");
            bool tunnel = layout.UsesTunnel(s);
            if (tunnel != previousTunnel)
                Assert.True(total < 1e-4f, $"s {s}: group switch with tunnel lights at {total}");
            Array.Copy(current, previous, current.Length);
            previousGroup = group;
            previousTunnel = tunnel;
        }
    }

    [Fact]
    public void Lights_ThePainedRowTakesWhatTheRealOnesLose()
    {
        // Fuera del tramo, el difuminado es el de la velocidad tal cual (circuitos sin túnel: idénticos)
        Assert.Equal(0.37f, TrackLightPool.CombinedBlur(0.37f, 0f));
        // Dentro, todas pintadas
        Assert.Equal(1f, TrackLightPool.CombinedBlur(0f, 1f));
        Assert.Equal(1f, TrackLightPool.CombinedBlur(0.5f, 1f));
        Assert.Equal(0.75f, TrackLightPool.CombinedBlur(0.5f, 0.5f), 5);
    }

    [Fact]
    public void Lights_NoPointsNoLights()
    {
        var layout = new TunnelLightLayout(new List<TrackSpan> { new(1000f, 1400f) }, new List<KitLightPoint>(), Lap);
        Assert.Equal(0, layout.Count);
        layout.Update(1100f, 0f);
        for (int i = 0; i < TunnelLightLayout.Slots; i++)
            Assert.Equal(-1, layout.PointOf(i));
    }

    // ---- 14. Ambiente ----

    [Fact]
    public void Ambient_InsideIsTheSoundRamp()
    {
        var tunnels = new List<TrackSpan> { new(821f, 1221f) };
        Assert.Equal(0f, TunnelAmbient.Inside(500f, tunnels));
        Assert.Equal(0f, TunnelAmbient.Inside(818f, tunnels));
        Assert.Equal(1f, TunnelAmbient.Inside(1000f, tunnels));
        Assert.Equal(Vectory.Audio.TunnelZone.Inside(825f, tunnels), TunnelAmbient.Inside(825f, tunnels));
        Assert.Equal(0f, TunnelAmbient.Inside(1300f, tunnels));
        Assert.Equal(0f, TunnelAmbient.Inside(1000f, new List<TrackSpan>()));
    }

    [Fact]
    public void Ambient_FactorsInsideAndOutside()
    {
        Assert.Equal(0.1f, TunnelAmbient.Ambient(1f), 5);
        Assert.Equal(0.2f, TunnelAmbient.Sky(1f), 5);
        Assert.Equal(1f, TunnelAmbient.Ambient(0f));
        Assert.Equal(1f, TunnelAmbient.Sky(0f));
        Assert.Equal(0.55f, TunnelAmbient.Ambient(0.5f), 5);
    }

    // ---- 16. Sin basura ----

    [Fact]
    public void LayoutAndAmbient_DoNotAllocate()
    {
        TunnelLightLayout layout = Layout(400f, 400f / 17f / 3f);
        IReadOnlyList<TrackSpan> tunnels = new List<TrackSpan> { new(1000f, 1400f) };
        float s = 900f, t = 0f, sink = 0f;
        void Step()
        {
            s += 0.7f;
            if (s > 1500f)
                s = 900f;
            t += 1f / 60f;
            layout.Update(s, t);
            sink += layout.GroupWeight(s) + layout.EnergyOf(0) + (layout.UsesTunnel(s) ? 1f : 0f);
            float u = TunnelAmbient.Inside(s, tunnels);
            sink += TunnelAmbient.Ambient(u) + TunnelAmbient.Sky(u);
            sink += TrackLightPool.CombinedBlur(0.2f, layout.GroupWeight(s));
        }
        JitWarmup.Run(Step);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++)
            Step();
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.True(sink > 0f);
    }
}
