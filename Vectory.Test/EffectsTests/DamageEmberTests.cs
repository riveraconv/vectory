using System;
using System.Linq;
using System.Numerics;
using Vectory.Effects;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Brasas del nivel 2 (spec docs/efectos-4-humo-danos.md, 6). Las del 3, en SevereDamageTests
public class DamageEmberTests
{
    private const float Kmh = 1f / 3.6f;
    private static readonly DamageSmokeFoci Foci = ShipDefinitions.Find(ShipCatalog.Ship01).Visual.SmokeFoci;
    private static readonly ShipPose Pose = ShipPose.Flat(new Vector3(0f, 2f, 0f));
    private static readonly Vector3 Velocity = new(0f, 0f, -300f * Kmh);

    private static DamageEmbers Embers(int seed = 1) => new(DamageSmokeSettings.Default, new Random(seed));

    private static int EmitFor(DamageEmbers embers, int level, float seconds, float dt, float quality = 1f, int ship = 0)
    {
        int total = 0;
        for (int i = 0; i < (int)MathF.Round(seconds / dt); i++)
            total += embers.Emit(ship, level, Foci, Pose, Velocity, quality, dt);
        return total;
    }

    [Theory]
    [InlineData(1f / 60f)]
    [InlineData(1f / 30f)]
    public void Embers_per_second_by_level_and_quality(float dt)
    {
        Assert.Equal(0, EmitFor(Embers(), 1, 1f, dt));
        Assert.InRange(EmitFor(Embers(), 2, 1f, dt), 2, 3);
        Assert.InRange(EmitFor(Embers(), 2, 4f, dt, 0.25f), 2, 3);
        Assert.Equal(0, EmitFor(Embers(), 3, 1f, dt));   // las del 3 ya no son de aquí
    }

    [Fact]
    public void Embers_lag_behind_rise_and_fall_slowly()
    {
        var embers = Embers();
        EmitFor(embers, 2, 3f, 1f / 60f);
        float lag = MathF.Min(9f, 0.1f * Velocity.Length());
        for (int i = 0; i < embers.Count; i++)
        {
            DamageEmber e = embers[i];
            Assert.InRange(e.Velocity.Z, Velocity.Z + lag * 0.6f - 1e-3f, Velocity.Z + lag * 1.4f + 1e-3f);
            Assert.InRange(e.Velocity.Y, 1f, 3f);
            Assert.InRange(e.Life, 0.5f, 1f);
        }
        DamageEmber before = embers[0];
        embers.Update(0.1f);
        Assert.True(embers[0].Velocity.Y < before.Velocity.Y);
        Assert.Equal(before.Velocity.Y - 2f * 0.1f, embers[0].Velocity.Y, 3);
        // Con la pausa, nada cambia
        DamageEmber now = embers[0];
        embers.Update(0f);
        Assert.Equal(now.Position, embers[0].Position);
        Assert.Equal(0, embers.Emit(0, 2, Foci, Pose, Velocity, 1f, 0f));
    }

    [Fact]
    public void No_more_than_400_embers()
    {
        var embers = Embers();
        for (int ship = 0; ship < 40; ship++)
            EmitFor(embers, 2, 5f, 1f / 60f, 1f, ship);
        Assert.Equal(400, embers.Count);
    }

    // Prueba 15 de docs/naves-13-destruccion.md: las brasas del nivel 2, con la ley de antes (ver DamageSmokeTests).
    // Valores regenerados al quitar un número al azar que ya no se usaba (el del foco): cambia el sorteo, no la ley. Con aquel
    // número de más, este código daba los mismos valores que el anterior
    [Theory]
    [InlineData(0, 1.7342223f, 4.3350816f, -60.551727f, 0.72584623f, 1.2079391f, -73.82554f, 0.84999985f, 0.9217833f, 0.07775324f, -0.048317567f)]
    [InlineData(1, 0.045854997f, 3.300755f, -36.725605f, -1.7259748f, 0.8563003f, -75.33987f, 0.5166668f, 0.5556494f, 0.06762664f, -0.03425201f)]
    [InlineData(2, 0.56463206f, 2.8696258f, -11.669762f, -1.1309625f, 1.3040185f, -75.653244f, 0.18333334f, 0.9333369f, 0.7878282f, -0.05216074f)]
    public void Level_2_embers_are_the_ones_before_naves_13(int index, float x, float y, float z, float vx, float vy, float vz,
        float age, float life, float red, float tail)
    {
        var embers = Embers(7);
        int emitted = 0;
        for (int i = 0; i < 90; i++)
        {
            emitted += embers.Emit(0, 2, Foci, Pose, Velocity, 1f, 1f / 60f);
            embers.Update(1f / 60f);
        }
        Assert.Equal((4, 3), (emitted, embers.Count));
        DamageEmber e = Enumerable.Range(0, 3).Select(i => embers[i]).OrderByDescending(q => q.Age).ElementAt(index);
        Assert.Equal(x, e.Position.X, 3);
        Assert.Equal(y, e.Position.Y, 3);
        Assert.Equal(z, e.Position.Z, 3);
        Assert.Equal(vx, e.Velocity.X, 3);
        Assert.Equal(vy, e.Velocity.Y, 3);
        Assert.Equal(vz, e.Velocity.Z, 3);
        Assert.Equal(age, e.Age, 4);
        Assert.Equal(life, e.Life, 4);
        Assert.Equal(red, embers.ColorOf(e).X, 3);
        Assert.Equal(tail, embers.Tail(e, Velocity).Y, 4);
    }

    [Fact]
    public void Ember_color_fades_and_its_tail_is_relative_to_your_ship()
    {
        var embers = Embers();
        var e = new DamageEmber { Age = 0f, Life = 1f, Phase = 0f, Velocity = new Vector3(1f, 2f, -80f) };
        Assert.Equal(new Vector3(1f, 0.55f, 0.14f) * 0.7f, embers.ColorOf(e));
        e.Age = 1f;
        Assert.Equal(Vector3.Zero, embers.ColorOf(e));
        Assert.Equal(new Vector3(-1f, -2f, -3f) * 0.04f, embers.Tail(e, new Vector3(0f, 0f, -83f)));
    }
}
