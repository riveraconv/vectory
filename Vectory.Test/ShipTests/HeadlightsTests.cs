using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vectory.Settings;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Modos de los faros (spec docs/luces-faros.md, 3)
public class HeadlightsTests
{
    private const float Dt = 1f / 60f;

    private static void Run(Headlights lights, float seconds = 1f)
    {
        for (float t = 0f; t < seconds; t += Dt)
            lights.Update(Dt);
    }

    [Theory]
    [InlineData(true, 1f)]
    [InlineData(false, 0f)]
    public void A_race_starts_on_low_beam_at_night_and_off_by_day(bool night, float on)
    {
        var lights = new Headlights { Night = night };
        lights.Update(Dt);   // sin fundido al empezar
        Assert.Equal(on, lights.On);
        Assert.Equal(0f, lights.High);
        Assert.Null(lights.Chosen);
    }

    [Fact]
    public void By_day_they_come_on_in_a_tunnel_and_go_off_after_it()
    {
        var lights = new Headlights { Night = false };
        lights.Update(Dt);
        lights.Tunnel = 1f;
        Run(lights);
        Assert.Equal(1f, lights.On);
        Assert.Equal(HeadlightMode.Low, lights.Mode);
        lights.Tunnel = 0f;
        Run(lights);
        Assert.Equal(0f, lights.On);
    }

    [Fact]
    public void The_button_goes_low_high_off()
    {
        var lights = new Headlights { Night = true };
        lights.Next();
        Assert.Equal(HeadlightMode.High, lights.Mode);
        lights.Next();
        Assert.Equal(HeadlightMode.Off, lights.Mode);
        lights.Next();
        Assert.Equal(HeadlightMode.Low, lights.Mode);
    }

    [Theory]
    [InlineData(0f, HeadlightMode.Low)]     // apagadas: se encienden
    [InlineData(1f, HeadlightMode.High)]    // ya en cortas por el túnel
    public void By_day_the_button_starts_from_what_is_on(float tunnel, HeadlightMode expected)
    {
        var lights = new Headlights { Night = false, Tunnel = tunnel };
        lights.Next();
        Assert.Equal(expected, lights.Mode);
    }

    [Fact]
    public void Turned_off_by_hand_they_stay_off_in_a_tunnel()
    {
        var lights = new Headlights { Night = true };
        lights.Next();
        lights.Next();
        lights.Tunnel = 1f;
        Run(lights);
        Assert.Equal(0f, lights.On);
    }

    [Fact]
    public void Turned_on_by_hand_by_day_they_stay_on_after_a_tunnel()
    {
        var lights = new Headlights { Night = false };
        lights.Next();
        lights.Tunnel = 1f;
        Run(lights);
        lights.Tunnel = 0f;
        Run(lights);
        Assert.Equal(1f, lights.On);
    }

    [Fact]
    public void Changes_fade_in_a_short_time()
    {
        var lights = new Headlights { Night = true };
        lights.Update(Dt);
        lights.Next();
        lights.Update(Dt);
        Assert.InRange(lights.High, 0.01f, 0.5f);
        Run(lights, Headlights.FadeTime);
        Assert.Equal(1f, lights.High);
        lights.Next();
        lights.Update(Dt);
        Assert.InRange(lights.On, 0.5f, 0.99f);
        Run(lights, Headlights.FadeTime);
        Assert.Equal(0f, lights.On);
        Assert.Equal(0f, lights.High);
    }

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void Off_puts_out_the_pool_the_spots_and_the_lenses(string ship)
    {
        HullManifest manifest = ship == "vector" ? Hull3DTests.Manifest : ship == "blade" ? Hull3DBladeTests.Manifest : Hull3DHammerTests.Manifest;
        var state = new ShipLightState(ShipLightCatalog.From(manifest));
        state.Update(Dt, new ShipLightInput());
        int[] lenses = Enumerable.Range(0, state.Count)
            .Where(i => state.Def(i).Type is ShipLightType.Head or ShipLightType.Work).ToArray();
        Assert.NotEmpty(lenses);
        float[] low = lenses.Select(state.Intensity).ToArray();
        Assert.All(low, v => Assert.True(v > 0f));

        state.Update(Dt, new ShipLightInput { HighBeam = 1f });
        Assert.All(lenses.Select((lens, k) => (lens, k)), x => Assert.True(state.Intensity(x.lens) > low[x.k]));

        state.Update(Dt, new ShipLightInput { HeadlightsOut = 1f });
        Assert.Equal(0f, state.HeadlightFactor);
        Assert.Equal(0f, state.HeadlightPoolFactor);
        Assert.All(lenses, i => Assert.Equal(0f, state.Intensity(i)));
    }

    [Fact]
    public void The_high_beam_reaches_further_and_is_narrower()
    {
        var low = new HeadlightPool();
        HeadlightPool high = HeadlightPool.HighBeam;
        Assert.True(high.At(0f, 90f) > 0f && low.At(0f, 90f) == 0f);
        Assert.True(high.At(10f, 40f) / high.At(0f, 40f) < low.At(10f, 40f) / low.At(0f, 40f));
    }

    [Fact]
    public void The_key_is_L_and_can_be_changed()
    {
        var keys = new KeyBindings();
        Assert.Equal((long)'L', keys.Get("keyLights"));
        Assert.Equal(RebindResult.Assigned, keys.Rebind("keyLights", 'K').Result);
        Assert.NotNull(SettingsCatalog.Find("keyLights"));
    }

    [Fact]
    public void A_file_from_before_with_L_on_another_action_keeps_its_keys()
    {
        var sections = new Dictionary<string, JsonElement>
        {
            ["controls"] = JsonDocument.Parse("{ \"keyAccelerate\": \"I\", \"keyBrake\": \"K\", \"keySteerLeft\": \"J\", \"keySteerRight\": \"L\", \"keyBoost\": \"SHIFT\", \"keyDrift\": \"SPACE\", \"keyCamera\": \"A\" }").RootElement
        };
        KeyBindings keys = SettingsSerializer.Read(sections, new List<string>()).Keys;
        Assert.Equal((long)'I', keys.Get("keyAccelerate"));
        Assert.Equal((long)'L', keys.Get("keySteerRight"));
        Assert.Equal((long)'B', keys.Get("keyLights"));   // la A la tiene CAMERA
        Assert.False(keys.HasDuplicates);
    }

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void The_single_spot_of_a_rival_is_centred_and_keeps_all_the_light(string ship)
    {
        HullManifest manifest = ship == "vector" ? Hull3DTests.Manifest : ship == "blade" ? Hull3DBladeTests.Manifest : Hull3DHammerTests.Manifest;
        HullStyle style = ship == "vector" ? HullStyle.Racing : ship == "blade" ? HullStyle.Military : HullStyle.Industrial;
        var spots = ShipSpots.From(manifest, style).ToList();
        ShipSpotDef one = ShipSpots.Merge(spots);
        Assert.Equal(spots.Sum(s => s.Intensity), one.Intensity, 0.01f);
        Assert.Equal(0f, one.Lens.X, 0.01f);
        Assert.Equal(0f, one.Direction.X, 0.01f);
        Assert.True(one.Direction.Y < 0f);
        Assert.InRange(one.HalfAngle, spots.Min(s => s.HalfAngle) - 0.001f, spots.Max(s => s.HalfAngle) + 0.001f);
    }

    [Fact]
    public void The_pool_boxes_hold_the_steepest_slope_along_all_their_length()
    {
        foreach (HeadlightPool pool in new[] { new HeadlightPool(), HeadlightPool.HighBeam })
            Assert.True(pool.BoxHeight * 0.5f >= pool.Length * System.MathF.Tan(15f * System.MathF.PI / 180f) - 0.1f);
    }
}
