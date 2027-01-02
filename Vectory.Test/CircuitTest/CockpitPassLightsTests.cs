using System.Numerics;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Luces de paso de la cabina (spec docs/circuito-luz-naves.md, 5 y 8.3)
public class CockpitPassLightsTests
{
    private static readonly CockpitPassSettings Defaults = new();

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(10f, 1f)]
    [InlineData(-10f, 1f)]
    [InlineData(19f, 0.5f)]
    [InlineData(-19f, 0.5f)]
    [InlineData(28f, 0f)]
    [InlineData(-60f, 0f)]
    public void Weight_goes_from_the_post_to_28_m(float d, float expected) =>
        Assert.Equal(expected, CockpitPassLights.Weight(d, Defaults), 5);

    // Túneles como los monta el kit: un punto por lado cada 8 m
    private static TunnelLightLayout Tunnel(TrackFrame frame, IReadOnlyList<TrackSpan> tunnels, float lap)
    {
        var points = new List<KitLightPoint>();
        foreach (TrackSpan t in tunnels)
        {
            for (float ls = 4f; ls <= t.Length; ls += 8f)
            {
                points.Add(new KitLightPoint(frame.PointAt(t.Start + ls, 18f, 12f), t.Start + ls, 6f, 30f, "TunnelLight", 1));
                points.Add(new KitLightPoint(frame.PointAt(t.Start + ls, -18f, 12f), t.Start + ls, 6f, 30f, "TunnelLight", -1));
            }
        }
        return new TunnelLightLayout(tunnels, points, lap);
    }

    public static TheoryData<string, PostStyle, float> Laps()
    {
        var data = new TheoryData<string, PostStyle, float>();
        foreach (string name in new[] { "circuit_01", "test_oval", "test_hills", "circuit_tunnel_test", "amber_city_layout" })
            foreach (PostStyle style in new[] { PostStyle.Mast, PostStyle.Gantry, PostStyle.Halo, PostStyle.LedArm })
                foreach (float step in new[] { 1f, -1f })
                    data.Add(name, style, step);
        return data;
    }

    // Una vuelta y algo más, a pasos de 1 m: nunca falta una luz y ninguna cambia de poste, ni entre poste y túnel, encendida
    [Theory]
    [MemberData(nameof(Laps))]
    public void A_lap_never_lacks_a_light_and_only_swaps_them_when_off(string name, PostStyle style, float step)
    {
        TrackFile file = TrackFile.Load(name);
        TrackFrame frame = file.Frame();
        List<LightPostPoint> points = LightPostLightsTests.Points(name, style, out float lap);
        List<TrackSpan> tunnels = file.Tunnels.Select(t => new TrackSpan(t.X, t.Y)).ToList();
        TunnelLightLayout? tunnel = tunnels.Count > 0 ? Tunnel(frame, tunnels, lap) : null;
        var lights = new CockpitPassLights(points, tunnel, lap);

        var point = new[] { -1, -1 };
        var strength = new float[2];
        bool inTunnel = false, first = true, sawTunnel = false, sawPost = false;
        // Lo más que cambia el peso en 1 m: 1,5 / 18, y con el fundido del túnel, 1,5 / 10 más
        const float slope = 1.5f / 18f + 0.15f + 0.01f;
        for (int k = 0; k < (int)lap + 200; k++)
        {
            float s = ((k * step) % lap + lap) % lap;
            tunnel?.Update(s, 0f);
            lights.Update(s);
            Assert.Equal(0, lights.Unserved);
            for (int i = 0; i < CockpitPassLights.Slots; i++)
            {
                float now = lights.StrengthOf(i);
                bool swapped = lights.InTunnel != inTunnel || lights.PointOf(i) != point[i];
                if (!first && swapped)
                {
                    Assert.InRange(strength[i], 0f, inTunnel ? 0.6f : slope);
                    Assert.InRange(now, 0f, lights.InTunnel ? 0.6f : slope);
                }
                else if (!first && !inTunnel)
                    Assert.InRange(MathF.Abs(now - strength[i]), 0f, slope);
                sawPost |= !lights.InTunnel && now > 0.99f;
                point[i] = lights.PointOf(i);
                strength[i] = now;
            }
            sawTunnel |= lights.InTunnel && strength[0] > 5f && strength[1] > 5f;
            inTunnel = lights.InTunnel;
            first = false;
        }
        Assert.True(sawPost);
        Assert.Equal(tunnel != null, sawTunnel);
    }

    // Dentro: una por lado, con la suma de sus energías y en su media
    [Fact]
    public void Inside_the_tunnel_there_is_one_light_per_side()
    {
        TrackFile file = TrackFile.Load("circuit_tunnel_test");
        TrackFrame frame = file.Frame();
        List<TrackSpan> tunnels = file.Tunnels.Select(t => new TrackSpan(t.X, t.Y)).ToList();
        TunnelLightLayout tunnel = Tunnel(frame, tunnels, frame.LapLength);
        var lights = new CockpitPassLights(null, tunnel, frame.LapLength);
        float s = tunnels[0].Start + 200f;
        tunnel.Update(s, 0f);
        lights.Update(s);
        Assert.True(lights.InTunnel);
        FramePoint here = frame.At(s);
        for (int k = 0; k < 2; k++)
        {
            float sum = 0f;
            for (int m = 0; m < TunnelLightLayout.PerSide; m++)
                sum += tunnel.EnergyOf(k * TunnelLightLayout.PerSide + m);
            Assert.Equal(sum, lights.StrengthOf(k), 4);
            Vector3 to = lights.PositionOf(k) - here.PointAt(0f, 0f);
            Assert.Equal(k == 0 ? 1f : -1f, MathF.Sign(Vector3.Dot(to, here.Right)));
            Assert.InRange(Vector3.Dot(to, here.Tangent), -8f, 24f);
        }
    }

    // Una recolocación lejos no deja luces colgadas
    [Fact]
    public void A_jump_leaves_no_light_behind()
    {
        List<LightPostPoint> points = LightPostLightsTests.Points("circuit_01", PostStyle.Mast, out float lap);
        var lights = new CockpitPassLights(points, null, lap);
        var random = new Random(7);
        for (int k = 0; k < 2000; k++)
        {
            float s = (float)random.NextDouble() * lap;
            lights.Update(s);
            Assert.Equal(0, lights.Unserved);
            float expected = points.Sum(p => CockpitPassLights.Weight(LightPostLights.Distance(p.S, s, lap), Defaults));
            Assert.Equal(expected, lights.StrengthOf(0) + lights.StrengthOf(1), 4);
        }
    }
}
