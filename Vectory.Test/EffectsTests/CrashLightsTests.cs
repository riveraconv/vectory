using System;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Effects;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Luz de los golpes (spec docs/naves-12-choques.md, 10.1)
public class CrashLightsTests
{
    private const float Dt = 1f / 60f;

    private static CrashEvent Hit(CrashKind kind, ImpactLevel level, bool start = true, float x = 0f) =>
        new(kind, level, GrazeKind.None, start, 1, new Vector3(x, 0.75f, 0f), -Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero, 0f);

    private static int On(CrashLights lights)
    {
        int on = 0;
        for (int i = 0; i < lights.Count; i++)
            on += lights.StrengthOf(i) > 0f ? 1 : 0;
        return on;
    }

    [Theory]
    [InlineData(CrashKind.Ships, ImpactLevel.Medium, 1.3f)]
    [InlineData(CrashKind.Ships, ImpactLevel.Strong, 2.5f)]
    [InlineData(CrashKind.Barrier, ImpactLevel.Medium, 0.585f)]
    [InlineData(CrashKind.Barrier, ImpactLevel.Strong, 1.125f)]
    public void Each_hit_has_its_strength(CrashKind kind, ImpactLevel level, float strength)
    {
        var lights = new CrashLights(4);
        lights.Hit(Hit(kind, level), 1f);
        Assert.Equal(1, On(lights));
        Assert.Equal(strength, lights.StrengthOf(0), 4);
        // 1,7 m hacia dentro de la pista contra el muro; hacia arriba entre naves
        Assert.Equal(kind == CrashKind.Barrier ? new Vector3(-1.7f, 0.75f, 0f) : new Vector3(0f, 2.45f, 0f), lights.PositionOf(0));

        lights = new CrashLights(4);
        lights.Hit(Hit(kind, level), 0.5f);
        Assert.Equal(strength * 0.5f, lights.StrengthOf(0), 4);
    }

    [Fact]
    public void Grazes_and_no_amount_light_nothing()
    {
        var lights = new CrashLights(4);
        lights.Hit(Hit(CrashKind.Barrier, ImpactLevel.Graze, false), 1f);
        lights.Hit(Hit(CrashKind.Ships, ImpactLevel.Graze, false), 1f);
        lights.Hit(Hit(CrashKind.Ships, ImpactLevel.Strong), 0f);
        Assert.Equal(0, On(lights));
    }

    // Igual a cualquier fps, y se apaga del todo
    [Theory]
    [InlineData(60)]
    [InlineData(144)]
    [InlineData(240)]
    public void It_fades_and_goes_off(int fps)
    {
        var lights = new CrashLights(4);
        lights.Hit(Hit(CrashKind.Ships, ImpactLevel.Strong), 1f);
        lights.Update(0f);
        Assert.Equal(2.5f, lights.StrengthOf(0));
        for (int i = 0; i < fps / 4; i++)
            lights.Update(1f / fps);
        Assert.Equal(2.5f * MathF.Exp(-0.25f / 0.12f), lights.StrengthOf(0), 3);
        for (int i = 0; i < fps * 35 / 100; i++)
            lights.Update(1f / fps);
        Assert.Equal(0f, lights.StrengthOf(0));
    }

    [Fact]
    public void Without_a_free_one_the_weakest_is_reused()
    {
        var lights = new CrashLights(3);
        lights.Hit(Hit(CrashKind.Ships, ImpactLevel.Strong, x: 1f), 1f);
        lights.Hit(Hit(CrashKind.Barrier, ImpactLevel.Medium, x: 2f), 1f);
        lights.Hit(Hit(CrashKind.Ships, ImpactLevel.Medium, x: 3f), 1f);
        lights.Update(Dt);
        lights.Hit(Hit(CrashKind.Ships, ImpactLevel.Strong, x: 4f), 1f);
        Assert.Equal(3, On(lights));
        Assert.Equal((1f, 4f, 3f), (lights.PositionOf(0).X, lights.PositionOf(1).X, lights.PositionOf(2).X));
        Assert.Equal(2.5f, lights.StrengthOf(1));
    }

    // Dos naves que chocan: un solo contacto, una luz
    [Fact]
    public void Two_ships_that_hit_light_one()
    {
        var frame = new TrackFrame(new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, -500f), new Vector3(100f, 0f, -500f), new Vector3(100f, 0f, 0f) });
        var lights = new CrashLights(4);
        CrashEvent? e = CrashEvent.Ships(frame, 0, 3, ImpactLevel.Strong, true, GrazeKind.None, GrazeKind.Side, new Vector3(2f, 0f, -200f),
            new Vector2(0f, -60f), CollisionFxSettings.Default);
        lights.Hit(e!.Value, 1f);
        Assert.Equal(1, On(lights));
        Assert.Equal(0.7f + 1.7f, lights.PositionOf(0).Y, 2);
        for (int i = 0; i < 5; i++)
        {
            e = CrashEvent.Ships(frame, 0, 3, ImpactLevel.Graze, false, GrazeKind.Side, GrazeKind.Side, new Vector3(2f, 0f, -200f), Vector2.Zero,
                CollisionFxSettings.Default);
            lights.Hit(e!.Value, 1f);
        }
        Assert.Equal(1, On(lights));
    }
}
