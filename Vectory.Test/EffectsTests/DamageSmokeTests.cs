using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Vectory.Effects;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Humo de daños del nivel 2: emisor y penacho (spec docs/efectos-4-humo-danos.md, pruebas 1–9). El del 3, en SevereDamageTests
public class DamageSmokeTests
{
    private const float Kmh = 1f / 3.6f;
    private static readonly DamageSmokeFoci Foci = ShipDefinitions.Find(ShipCatalog.Ship01).Visual.SmokeFoci;
    private static readonly ShipPose Pose = ShipPose.Flat(new Vector3(0f, 2f, 0f));

    // A · PENACHO (casi todas las pruebas son suyas); la B · ENVUELTO, con Wrap
    private static DamageSmokeSettings Plume()
    {
        var s = DamageSmokeSettings.Default;
        s.Wrap = false;
        return s;
    }

    private static DamageSmoke Smoke(int seed = 1, DamageSmokeSettings? settings = null) =>
        new(settings ?? Plume(), new Random(seed));

    private static DamageSmoke Wrapped(int seed = 1) => new(DamageSmokeSettings.Default, new Random(seed));

    [Fact]
    public void Wrap_is_the_default_and_goes_with_the_ship()
    {
        Assert.True(DamageSmokeSettings.Default.Wrap);
        var smoke = Wrapped();
        for (int i = 0; i < 120; i++)
            smoke.Emit(0, 2, Foci, Pose, Forward(300f), 1f, 1f / 60f);
        Assert.True(smoke.Count > 10);
        var s = DamageSmokeSettings.Default;
        for (int i = 0; i < smoke.Count; i++)
        {
            DamagePuff p = smoke[i];
            Assert.True(p.Wrap);
            // Nace junto a su foco, en los ejes de la nave, y va hacia la popa y hacia fuera por su lado
            Assert.InRange(p.LocalVelocity.Z, s.WrapBackMin, s.WrapBackMax);
            Assert.InRange(p.Life, s.Medium.LifeMin * 0.85f - 1e-4f, s.Medium.LifeMax * 0.85f + 1e-4f);
            Assert.True(p.EndRadius <= s.Medium.EndRadius * 1.2f * 0.85f + 1e-4f);
        }
        // Va con la nave: si la nave avanza 10 m, la bocanada también, aunque no pase el tiempo
        DamagePuff first = smoke[0];
        var moved = new ShipPose(Pose.Origin - Vector3.UnitZ * 10f, Pose.Right, Pose.Up, Pose.Back);
        Assert.Equal(DamageSmoke.WorldPosition(first, Pose) - Vector3.UnitZ * 10f, DamageSmoke.WorldPosition(first, moved));

        // Con el tiempo se aleja de la nave hacia atrás, por los lados
        Vector3 before = first.Local;
        smoke.Update(0.3f);
        DamagePuff later = smoke[0];
        Assert.True(later.Local.Z > before.Z + 0.3f * s.WrapBackMin - 1e-3f);
        Assert.True(later.Local.Y > before.Y);
    }

    // Hacia el lado de su foco: el de VECTOR, a la derecha; con el foco cambiado de lado, a la izquierda
    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void Wrap_opens_outward_by_the_side_of_its_focus(float side)
    {
        var foci = Foci with { Smoke = Foci.Smoke with { X = side * MathF.Abs(Foci.Smoke.X) } };
        var smoke = Wrapped(3);
        for (int i = 0; i < 600; i++)
            smoke.Emit(0, 2, foci, Pose, Forward(300f), 1f, 1f / 60f);
        float sum = 0f;
        for (int i = 0; i < smoke.Count; i++)
            sum += smoke[i].LocalVelocity.X;
        Assert.True(side * sum / smoke.Count > 0.1f);
    }

    // Velocidad hacia −Z (el morro con rumbo 0)
    private static Vector3 Forward(float kmh) => new(0f, 0f, -kmh * Kmh);

    private static int EmitFor(DamageSmoke smoke, int level, float seconds, float dt, float quality = 1f)
    {
        int total = 0;
        int steps = (int)MathF.Round(seconds / dt);
        for (int i = 0; i < steps; i++)
            total += smoke.Emit(0, level, Foci, Pose, Forward(300f), quality, dt);
        return total;
    }

    [Theory]
    [InlineData(1f / 60f)]
    [InlineData(1f / 30f)]
    public void Puffs_per_second_do_not_depend_on_fps(float dt)
    {
        Assert.InRange(EmitFor(Smoke(), 2, 1f, dt), 5, 7);
        // LOW: una cuarta parte
        Assert.InRange(EmitFor(Smoke(), 2, 4f, dt, 0.25f), 6, 7);
    }

    [Fact]
    public void Lag_is_6_percent_between_1_5_and_7()
    {
        var smoke = Smoke();
        Assert.Equal(6.667f, smoke.Lag(400f * Kmh), 2);
        Assert.Equal(3.333f, smoke.Lag(200f * Kmh), 2);
        Assert.Equal(1.5f, smoke.Lag(0f));
        Assert.Equal(7f, smoke.Lag(500f * Kmh));
    }

    [Fact]
    public void A_new_puff_carries_the_ship_velocity_minus_the_lag()
    {
        var smoke = Smoke();
        Vector3 v = Forward(400f);
        for (int i = 0; i < 120; i++)
            smoke.Emit(0, 2, Foci, Pose, v, 1f, 1f / 60f);
        float lag = smoke.Lag(v.Length());
        Assert.True(smoke.Count > 10);
        for (int i = 0; i < smoke.Count; i++)
        {
            DamagePuff p = smoke[i];
            Assert.InRange(p.Carry.Z, v.Z + lag * 0.8f - 1e-3f, v.Z + lag * 1.2f + 1e-3f);
            Assert.Equal(0f, p.Carry.X, 4);
            Assert.Equal(0f, Vector3.Dot(p.SideAxis, Vector3.UnitZ), 4);
        }
    }

    [Fact]
    public void A_puff_is_born_at_its_focus_and_stays_where_it_goes()
    {
        var smoke = Smoke();
        while (smoke.Count == 0)
            smoke.Emit(0, 2, Foci, Pose, Forward(300f), 1f, 1f / 60f);
        DamagePuff p = smoke[0];
        Vector3 focus = Pose.Point(Foci.Smoke);
        Assert.InRange(p.Position.X, focus.X - 0.08f, focus.X + 0.08f);
        Assert.Equal(focus.Y, p.Position.Y, 4);
        Assert.Equal(focus.Z, p.Position.Z, 4);
        // Sin seguir a la nave: avanza con su propia velocidad
        smoke.Update(0.5f);
        Assert.True(smoke[0].Position.Z < focus.Z - 0.5f * 70f);
        Assert.True(smoke[0].Position.Y > focus.Y);
    }

    [Fact]
    public void Opacity_fades_in_in_0_08_and_out_at_the_end()
    {
        var s = DamageSmokeSettings.Default;
        var smoke = Smoke();
        var p = new DamagePuff { Life = 1.2f };
        Assert.Equal(0f, smoke.Opacity(p));
        p.Age = 0.08f;
        Assert.Equal(0.42f * MathF.Pow(1f - 0.08f / 1.2f, 1.4f), smoke.Opacity(p), 4);
        p.Age = 1.2f;
        Assert.Equal(0f, smoke.Opacity(p));
        Assert.Equal(s.Medium.Color, smoke.Color(new DamagePuff { Shade = 1f }));
        Assert.Equal(s.Medium.Color * 0.9f, smoke.Color(new DamagePuff { Shade = 0.9f }));
    }

    [Fact]
    public void Radius_at_half_life_is_nearer_the_end()
    {
        var smoke = Smoke();
        var p = new DamagePuff { Life = 1f, Age = 0.5f, StartRadius = 0.35f, EndRadius = 1.5f };
        float r = smoke.Radius(p);
        Assert.True(r - 0.35f > 1.5f - r);
    }

    [Fact]
    public void No_more_than_the_maximum()
    {
        var settings = DamageSmokeSettings.Default;
        Assert.Equal(1500, settings.MaxPuffs);
        settings.MaxPuffs = 30;
        var smoke = Smoke(settings: settings);
        for (int ship = 0; ship < 8; ship++)
            for (int i = 0; i < 60; i++)
                smoke.Emit(ship, 2, Foci, Pose, Forward(300f), 1f, 1f / 60f);
        Assert.Equal(30, smoke.Count);
        // Con las del nivel 3 ocupando el resto, ni una más
        settings.MaxPuffs = 60;
        for (int i = 0; i < 60; i++)
            smoke.Emit(0, 2, Foci, Pose, Forward(300f), 1f, 1f / 60f, 30);
        Assert.Equal(30, smoke.Count);
    }

    [Fact]
    public void Nothing_changes_with_zero_delta()
    {
        var smoke = Smoke();
        EmitFor(smoke, 2, 0.5f, 1f / 60f);
        smoke.Update(0.2f);
        DamagePuff before = smoke[0];
        int count = smoke.Count;
        smoke.Update(0f);
        Assert.Equal(0, smoke.Emit(0, 2, Foci, Pose, Forward(300f), 1f, 0f));
        Assert.Equal(count, smoke.Count);
        Assert.Equal(before.Position, smoke[0].Position);
        Assert.Equal(before.Age, smoke[0].Age);
    }

    [Fact]
    public void Same_seed_same_puffs()
    {
        var a = Smoke(9);
        var b = Smoke(9);
        EmitFor(a, 2, 1f, 1f / 60f);
        EmitFor(b, 2, 1f, 1f / 60f);
        a.Update(0.3f);
        b.Update(0.3f);
        Assert.Equal(a.Count, b.Count);
        for (int i = 0; i < a.Count; i++)
        {
            Assert.Equal(a[i].Position, b[i].Position);
            Assert.Equal(a[i].Texture, b[i].Texture);
            Assert.Equal(DamageSmoke.RotationOf(a[i]), DamageSmoke.RotationOf(b[i]));
        }
    }

    // Los niveles 0 y 1 no echan humo, y el 3 ya no es de aquí
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void Only_level_2_smokes(int level)
    {
        Assert.Equal(0, EmitFor(Smoke(), level, 2f, 1f / 60f));
        Assert.Equal(0, EmitFor(Wrapped(), level, 2f, 1f / 60f));
    }

    // Prueba 15 de docs/naves-13-destruccion.md: el nivel 2, el de antes de esa spec. Los números salen de aquel código: 90
    // pasos a 60 fps con la semilla 7, a 300 km/h; las bocanadas, de la más vieja a la más nueva
    [Theory]
    [InlineData(true, 0, 1.1151527f, 2.8778796f, 3.726163f, 0.8999998f, 0.9682349f, 1.3504525f, 0.010244422f, 0.38513944f, 0.40347943f, 0.45849934f, 3.9784074f, 0)]
    [InlineData(true, 1, 1.4892972f, 2.9569218f, 4.2508883f, 0.7333333f, 0.82718337f, 1.143089f, 0.01995332f, 0.37274238f, 0.39049202f, 0.44374093f, 4.0524273f, 1)]
    [InlineData(true, 2, 1.0338721f, 2.747696f, 3.9478805f, 0.58333343f, 0.9598791f, 1.1874504f, 0.11331589f, 0.41261944f, 0.432268f, 0.49121362f, 5.5831676f, 0)]
    [InlineData(true, 3, 0.67144084f, 2.735953f, 2.9784014f, 0.4333335f, 0.878494f, 1.1367655f, 0.16215794f, 0.39091113f, 0.40952596f, 0.46537042f, 3.5241194f, 2)]
    [InlineData(true, 4, 0.88694197f, 2.6449764f, 3.0369747f, 0.28333336f, 0.8286062f, 1.0491378f, 0.23378748f, 0.4253574f, 0.44561252f, 0.5063779f, 2.6584933f, 1)]
    [InlineData(true, 5, 0.81056094f, 2.5827496f, 2.541314f, 0.11666667f, 0.93848795f, 0.67204523f, 0.34876862f, 0.39962488f, 0.41865465f, 0.47574392f, 1.8587236f, 0)]
    [InlineData(false, 0, 0.4368376f, 3.086693f, -91.932495f, 1.1999996f, 1.2219534f, 1.7073278f, 0.0015117723f, 0.3790421f, 0.39709172f, 0.4512406f, 0.57220536f, 2)]
    [InlineData(false, 1, 0.28334406f, 2.9310071f, -80.28947f, 1.0499997f, 1.0921226f, 1.637361f, 0.004405487f, 0.36795542f, 0.38547713f, 0.4380422f, 1.2969036f, 0)]
    [InlineData(false, 2, 0.5090371f, 3.1804776f, -67.70808f, 0.8999998f, 1.2516003f, 1.1337752f, 0.07100135f, 0.44755742f, 0.4688697f, 0.53280646f, 0.53533846f, 3)]
    [InlineData(false, 3, 1.2760512f, 3.1588135f, -54.759445f, 0.7333333f, 1.1828532f, 1.3066111f, 0.10839136f, 0.44095126f, 0.46194893f, 0.524942f, 5.340017f, 0)]
    [InlineData(false, 4, 0.555668f, 2.8766775f, -43.233353f, 0.58333343f, 0.93343735f, 1.3996929f, 0.106415726f, 0.4292199f, 0.44965893f, 0.5109761f, 1.3757356f, 3)]
    [InlineData(false, 5, 0.97255516f, 2.7978034f, -31.490137f, 0.4333335f, 1.0765696f, 1.2029779f, 0.20422497f, 0.38146856f, 0.39963374f, 0.45412925f, 2.5659122f, 1)]
    [InlineData(false, 6, 0.61228293f, 2.6549768f, -19.99711f, 0.28333336f, 1.1270068f, 0.866694f, 0.28002465f, 0.38324335f, 0.40149307f, 0.4562421f, 4.0527415f, 0)]
    [InlineData(false, 7, 0.55751055f, 2.5990639f, -7.0119047f, 0.11666667f, 0.95558757f, 0.74511284f, 0.35000968f, 0.3671043f, 0.38458547f, 0.43702894f, 0.1065788f, 2)]
    public void Level_2_is_the_one_before_naves_13(bool wrap, int index, float x, float y, float z, float age, float life,
        float radius, float opacity, float r, float g, float b, float rotation, int texture)
    {
        var smoke = new DamageSmoke(wrap ? DamageSmokeSettings.Default : Plume(), new Random(7));
        int emitted = 0;
        for (int i = 0; i < 90; i++)
        {
            emitted += smoke.Emit(0, 2, Foci, Pose, Forward(300f), 1f, 1f / 60f);
            smoke.Update(1f / 60f);
        }
        Assert.Equal(9, emitted);
        Assert.Equal(wrap ? 6 : 8, smoke.Count);
        DamagePuff p = Enumerable.Range(0, smoke.Count).Select(i => smoke[i]).OrderByDescending(q => q.Age).ElementAt(index);
        Vector3 at = DamageSmoke.WorldPosition(p, Pose), color = smoke.Color(p);
        Assert.Equal(x, at.X, 3);
        Assert.Equal(y, at.Y, 3);
        Assert.Equal(z, at.Z, 3);
        Assert.Equal(age, p.Age, 4);
        Assert.Equal(life, p.Life, 4);
        Assert.Equal(radius, smoke.Radius(p), 4);
        Assert.Equal(opacity, smoke.Opacity(p), 4);
        Assert.Equal(r, color.X, 4);
        Assert.Equal(g, color.Y, 4);
        Assert.Equal(b, color.Z, 4);
        Assert.Equal(rotation, DamageSmoke.RotationOf(p), 4);
        Assert.Equal(texture, p.Texture);
    }

    [Fact]
    public void Smoke_focus_is_the_manifest_empty_of_each_hull()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        foreach ((string id, string hull) in new[] { (ShipCatalog.Ship01, "hull_vector"), (ShipCatalog.Ship02, "hull_blade"), (ShipCatalog.Ship03, "hull_hammer") })
        {
            HullManifest manifest = HullManifest.Parse(File.ReadAllText(Path.Combine(dir!.FullName, "assets", "ships", hull + ".manifest.json")))!;
            var empty = manifest.Empties.Single(e => e.Name == "Smoke");
            DamageSmokeFoci foci = ShipDefinitions.Find(id).Visual.SmokeFoci;
            Assert.Equal(empty.Position[0], foci.Smoke.X, 2);
            Assert.Equal(empty.Position[1], foci.Smoke.Y, 2);
            Assert.Equal(empty.Position[2], foci.Smoke.Z, 2);
        }
    }

    [Fact]
    public void Cloud_texture_is_round_and_lighter_on_top()
    {
        var pixels = CloudTexture.Pixels(3);
        int n = CloudTexture.Size;
        Assert.Equal(n * n, pixels.Length);
        Assert.Equal(0f, pixels[0].Alpha);
        Assert.True(pixels[n / 2 * n + n / 2].Alpha > 0.3f);
        float top = Enumerable.Range(0, n).Average(i => pixels[10 * n + i].Light);
        float bottom = Enumerable.Range(0, n).Average(i => pixels[(n - 10) * n + i].Light);
        Assert.True(top > bottom);
        Assert.NotEqual(pixels[n / 2 * n + n / 2], CloudTexture.Pixels(17)[n / 2 * n + n / 2]);
    }
}
