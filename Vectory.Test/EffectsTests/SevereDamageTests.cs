using System;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Effects;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Daño 3: fuego, humo, brasas, chispazos y luces (spec docs/naves-13-destruccion.md, 3 y 12, pruebas 14, 16 y 17; la 15 está en
// DamageSmokeTests y DamageEmberTests)
public class SevereDamageTests
{
    private const float Dt = 1f / 60f;
    private static readonly DamageSmokeFoci Foci = ShipDefinitions.Find(ShipCatalog.Ship01).Visual.SmokeFoci;
    private static readonly ShipPose Pose = ShipPose.Flat(new Vector3(0f, 2f, 0f));

    private static SevereDamageFx Fx(int max = 1500, SevereDamageSettings? settings = null, int seed = 1) =>
        new(settings ?? SevereDamageSettings.Default, max, new Random(seed));

    private static SevereShip Ship(float speed, int id = 0, bool own = true, float eye = 0f) =>
        new(id, own, true, Pose, Foci, new Vector3(0f, 0f, -speed), Vector3.UnitY, eye, 0f);

    // Bocanadas emitidas en un segundo (nacen y no mueren: solo Step)
    private static int PuffsIn1S(float speed, float dt, float quality = 1f, float eye = 0f)
    {
        var fx = Fx();
        for (int i = 0; i < (int)MathF.Round(1f / dt); i++)
            fx.Step(Ship(speed, eye: eye), quality, 0, null, dt);
        return fx.PuffCount;
    }

    [Theory]
    [InlineData(1f / 60f)]
    [InlineData(1f / 30f)]
    [InlineData(1f / 144f)]
    public void Puffs_per_second_moving_still_and_in_low(float dt)
    {
        Assert.InRange(PuffsIn1S(80f, dt), 83, 87);
        Assert.InRange(PuffsIn1S(0f, dt), 42, 46);
        Assert.InRange(PuffsIn1S(80f, dt, 0.25f), 20, 22);
        Assert.InRange(PuffsIn1S(0f, dt, 0.25f), 10, 12);
        Assert.InRange(PuffsIn1S(80f, dt, 1f, 100f), 41, 43);   // a más de 80 m, la mitad
    }

    [Fact]
    public void Smoke_slider_scales_the_puffs()
    {
        var fx = Fx(settings: new SevereDamageSettings { Smoke = 0f });
        for (int i = 0; i < 60; i++)
            fx.Step(Ship(80f), 1f, 0, null, Dt);
        Assert.Equal(0, fx.PuffCount);
        Assert.InRange(fx.EmberCount, 26, 27);
    }

    [Fact]
    public void Never_more_than_1500_puffs_with_eight_ships_burning()
    {
        Assert.Equal(1500, DamageSmokeSettings.Default.MaxPuffs);
        var fx = Fx();
        int most = 0;
        for (int i = 0; i < 600; i++)
        {
            for (int ship = 0; ship < 8; ship++)
                fx.Step(Ship(ship < 4 ? 80f : 0f, ship, ship == 0), 1f, 0, null, Dt);
            most = Math.Max(most, fx.PuffCount);
            Assert.InRange(fx.PuffCount, 0, 1500);
            fx.Update(Dt);
        }
        Assert.True(most > 1000);

        // Sin que muera ninguna, se llena y se para; y las del nivel 2 cuentan para el mismo máximo
        var full = Fx();
        var shared = Fx();
        for (int i = 0; i < 600; i++)
            for (int ship = 0; ship < 8; ship++)
            {
                full.Step(Ship(80f, ship), 1f, 0, null, Dt);
                shared.Step(Ship(80f, ship), 1f, 200, null, Dt);
            }
        Assert.Equal(1500, full.PuffCount);
        Assert.Equal(1300, shared.PuffCount);
        Assert.Equal(SevereDamageSettings.Default.MaxEmbers, full.EmberCount);
    }

    [Fact]
    public void A_ship_with_a_single_flame_loses_only_the_second_one_of_its_first_focus()
    {
        var fx = Fx();
        fx.Step(Ship(0f) with { Foci = Foci with { SingleFlame = true } }, 1f, 0, null, Dt);
        var sheets = new SevereFlame[fx.SheetsPerShip];
        Assert.Equal(4, fx.Flames(0, sheets));
        Assert.Equal(Pose.Point(Foci.Smoke) - Vector3.UnitY * 0.22f, sheets[0].Base);
        Assert.Equal(Pose.Point(Foci.Smoke2) - Vector3.UnitY * Foci.SkinGaps.Y, sheets[1].Base);
        Assert.True(HammerShip.Definition.Visual.SmokeFoci.SingleFlame);
        Assert.False(VectorShip.Definition.Visual.SmokeFoci.SingleFlame);
        Assert.False(BladeShip.Definition.Visual.SmokeFoci.SingleFlame);
    }

    [Fact]
    public void Only_your_smoke_seen_from_outside_clears_the_track_and_only_with_speed()
    {
        float Clear(float speed, bool own, bool outside)
        {
            var fx = Fx();
            fx.Step(Ship(speed) with { Own = own, ShowFire = outside }, 1f, 0, null, Dt);
            return fx.ClearOf(0);
        }
        Assert.Equal(0f, Clear(0f, true, true));
        Assert.Equal(0.5f, Clear(20f, true, true), 4);
        Assert.Equal(1f, Clear(80f, true, true));
        Assert.Equal(0f, Clear(80f, false, true));   // un rival
        Assert.Equal(0f, Clear(80f, true, false));   // en cabina
    }

    [Fact]
    public void Flames_lie_down_against_the_speed_and_never_pass_80_degrees()
    {
        var fx = Fx();
        foreach (Vector3 v in new[] { new Vector3(0f, 0f, -100f), new Vector3(70f, 0f, -70f), new Vector3(0f, 40f, -100f), new Vector3(0f, -40f, -100f) })
        {
            Vector3 axis = fx.FlameAxis(Vector3.UnitY, v);
            Assert.Equal(1f, axis.Length(), 4);
            float degrees = MathF.Acos(axis.Y) * 180f / MathF.PI;
            Assert.InRange(degrees, 78f, 80f);
            Assert.True(axis.X * v.X + axis.Z * v.Z < 0f);   // hacia atrás
        }
        Assert.Equal(Vector3.UnitY, fx.FlameAxis(Vector3.UnitY, Vector3.Zero));
        // Cada vez más tumbadas: a 10 m/s, 29°; a 30, 60°
        Assert.Equal(29.2f, MathF.Acos(fx.FlameAxis(Vector3.UnitY, new Vector3(0f, 0f, -10f)).Y) * 180f / MathF.PI, 1);
        Assert.Equal(59.5f, MathF.Acos(fx.FlameAxis(Vector3.UnitY, new Vector3(0f, 0f, -30f)).Y) * 180f / MathF.PI, 1);
        // De lado, también hacia el contrario
        Vector3 slide = fx.FlameAxis(Vector3.UnitY, new Vector3(30f, 0f, 0f));
        Assert.True(slide.X < -0.8f && MathF.Abs(slide.Z) < 1e-5f);
    }

    [Fact]
    public void Five_sheets_on_the_skin_half_as_long_as_the_spec()
    {
        var fx = Fx();
        fx.Step(Ship(0f), 1f, 0, null, Dt);
        var sheets = new SevereFlame[fx.SheetsPerShip];
        Assert.Equal(5, fx.Flames(0, sheets));
        float[] size = { 1.1f, 1.1f * 0.7f, 0.95f, 0.95f * 0.7f, 0.8f };
        for (int i = 0; i < 5; i++)
        {
            float z = 0.72f * size[i];
            Assert.Equal(0.84f * z, sheets[i].Width, 4);
            Assert.InRange(sheets[i].Height, 1.025f * z * 0.72f - 1e-4f, 1.025f * z + 1e-4f);
            Assert.Equal(0.62f, sheets[i].Intensity, 4);
        }
        Assert.Equal(5, sheets.Select(s => s.Seed).Distinct().Count());
        // Nacen en la piel, no en el vacío, que flota sobre ella (VECTOR: 22 cm)
        Assert.Equal(Pose.Point(Foci.Smoke) - Vector3.UnitY * 0.22f, sheets[0].Base);
        Assert.Equal(Pose.Point(Foci.Smoke3) - Vector3.UnitY * 0.05f, sheets[4].Base);

        fx.Night = false;
        fx.Flames(0, sheets);
        Assert.Equal(1.05f, sheets[0].Intensity, 4);
        fx.Step(Ship(100f), 1f, 0, null, Dt);
        fx.Flames(0, sheets);
        // A fondo, un 30 % más estrechas y un 25 % más cortas
        Assert.Equal(0.7f * 0.84f * 0.72f * 1.1f, sheets[0].Width, 4);
        Assert.InRange(sheets[0].Height, 0.75f * 1.025f * 0.72f * 1.1f * 0.72f - 1e-4f, 0.75f * 1.025f * 0.72f * 1.1f + 1e-4f);

        fx.PutOut(0);
        Assert.Equal(0, fx.Flames(0, sheets));
        Assert.Equal(0f, fx.LightStrength(0));
        Assert.Equal(0f, fx.HeatAt(0, 5f));
    }

    [Fact]
    public void Fire_at_zero_puts_out_everything_but_the_smoke()
    {
        var fx = Fx(settings: new SevereDamageSettings { Fire = 0f });
        var sparks = new SparkField(CollisionFxSettings.Default);
        for (int i = 0; i < 180; i++)
            fx.Step(Ship(80f), 1f, 0, sparks, Dt);
        Assert.True(fx.PuffCount > 200);
        Assert.Equal((0, 0), (fx.EmberCount, sparks.Count));
        Assert.Equal(0, fx.Flames(0, new SevereFlame[5]));
        Assert.Equal(0f, fx.LightStrength(0));
        Assert.Equal(0f, fx.GlowStrength(0));
        Assert.Equal(0f, fx.TintOf(fx.Puff(0)));
    }

    [Fact]
    public void A_puff_loses_a_part_of_the_speed_and_looks_like_the_spec()
    {
        var s = SevereDamageSettings.Default;
        var fx = Fx();
        for (int i = 0; i < 60; i++)
            fx.Step(Ship(80f), 1f, 0, null, Dt);
        for (int i = 0; i < fx.PuffCount; i++)
        {
            SeverePuff p = fx.Puff(i);
            Assert.InRange(p.Velocity.Z, -(80f - 4.8f) - 0.41f, -(80f - 4.8f) + 0.41f);
            Assert.InRange(p.Life, 1.5f, 2.4f);
            Assert.InRange(p.StartRadius, 0.74f * 0.8f - 1e-4f, 0.74f * 1.2f + 1e-4f);
            Assert.InRange(p.Gray, 0.06f * 0.85f, 0.06f * 1.15f);
            Assert.Equal(0.08f, p.Drag, 4);
        }
        var puff = new SeverePuff { Life = 2f, StartRadius = 0.6f, MaxOpacity = 0.74f };
        Assert.Equal(0f, fx.Opacity(puff));
        Assert.Equal(0.6f, fx.Radius(puff), 4);
        Assert.Equal(0.29f, fx.TintOf(puff), 4);
        puff.Age = 1f;
        Assert.Equal(0.74f * MathF.Pow(0.5f, 1.35f), fx.Opacity(puff), 4);
        Assert.Equal(0.6f * (1f + 3.6f * MathF.Pow(0.5f, 0.62f)), fx.Radius(puff), 4);
        Assert.Equal(0f, fx.TintOf(puff));

        var still = Fx();
        for (int i = 0; i < 60; i++)
            still.Step(Ship(0f), 1f, 0, null, Dt);
        for (int i = 0; i < still.PuffCount; i++)
        {
            Assert.InRange(still.Puff(i).Life, 3.2f, 5.2f);
            Assert.Equal((0.62f, 0.75f), (still.Puff(i).MaxOpacity, still.Puff(i).Drag));
        }
        Assert.Equal(0.42f, s.TintTime);
    }

    private static SevereDamageFx Moving(Vector3 velocity, Vector3 normal)
    {
        var fx = Fx();
        for (int i = 0; i < 60; i++)
            fx.Step(new SevereShip(0, true, true, Pose, Foci, velocity, normal, 0f, 0f), 1f, 0, null, Dt);
        return fx;
    }

    [Theory]
    [InlineData(-10f)]
    [InlineData(-25f)]
    [InlineData(10f)]
    public void Falling_or_jumping_the_smoke_and_the_embers_do_not_go_with_the_ship(float vertical)
    {
        var fx = Moving(new Vector3(0f, vertical, -80f), Vector3.UnitY);
        float inherited = MathF.Max(0.3f * vertical, -1.5f);
        var born = new float[fx.PuffCount];
        for (int i = 0; i < born.Length; i++)
        {
            SeverePuff p = fx.Puff(i);
            born[i] = p.Position.Y;
            Assert.Equal(inherited, p.Velocity.Y, 4);
            Assert.True(p.Velocity.Y + p.Rise > 0f);
            Assert.InRange(p.Velocity.Z, -75.7f, -74.7f);
        }
        for (int i = 0; i < fx.EmberCount; i++)
            Assert.InRange(fx.Ember(i).Velocity.Y, 1.6f, 4.2f);
        for (int k = 0; k < 60; k++)   // un segundo: no muere ninguna, y siguen en su sitio
            fx.Update(Dt);
        Assert.Equal(born.Length, fx.PuffCount);
        for (int i = 0; i < born.Length; i++)
            Assert.True(fx.Puff(i).Position.Y > born[i]);
    }

    // Subiendo o bajando una cuesta sin saltar, va con la nave: solo pierde el retraso
    [Theory]
    [InlineData(10f)]
    [InlineData(-10f)]
    public void On_a_slope_the_smoke_goes_with_the_ship(float degrees)
    {
        float a = degrees * MathF.PI / 180f;
        var ahead = new Vector3(0f, MathF.Sin(a), -MathF.Cos(a));
        var up = new Vector3(0f, MathF.Cos(a), MathF.Sin(a));
        var fx = Moving(ahead * 80f, up);
        for (int i = 0; i < fx.PuffCount; i++)
        {
            Vector3 v = fx.Puff(i).Velocity;
            Assert.Equal(75.2f * ahead.Y, v.Y, 2);
            Assert.InRange(v.Z, 75.2f * ahead.Z - 0.41f, 75.2f * ahead.Z + 0.41f);
        }
        for (int i = 0; i < fx.EmberCount; i++)
            Assert.InRange(fx.Ember(i).Velocity.Y - 68f * ahead.Y, 1.6f - 1e-3f, 4.2f + 1e-3f);
    }

    // La altura de cada bocanada, la de la pista que tiene debajo, no la de su nave: en una curva con cuestas y peralte
    [Fact]
    public void Smoke_knows_the_track_under_it()
    {
        var plan = Enumerable.Range(0, 720).Select(i => 300f * new Vector3(MathF.Cos(i * MathF.Tau / 720f), 0f, MathF.Sin(i * MathF.Tau / 720f))).ToArray();
        float lap = 300f * MathF.Tau;
        var frame = new TrackFrame(plan, new TrackProfile(new[] { new Vector2(0f, 0f), new Vector2(300f, 25f), new Vector2(700f, 0f) }, lap),
            new TrackProfile(new[] { new Vector2(0f, 0f), new Vector2(300f, 20f), new Vector2(700f, 0f) }, lap));
        var fx = Fx();
        fx.Ground = new TrackCrashGround(frame, 20f);
        FramePoint f = frame.At(200f);
        var ship = new SevereShip(0, true, true, new ShipPose(f.PointAt(3f, 2f), f.Right, f.Normal, -f.Tangent), Foci, f.Tangent * 80f,
            f.Normal, 0f, 200f);
        for (int i = 0; i < 12; i++)
            fx.Step(ship, 1f, 0, null, Dt);
        for (int k = 0; k < 80; k++)
        {
            fx.Update(Dt);
            for (int i = 0; i < fx.PuffCount; i++)
            {
                SeverePuff p = fx.Puff(i);
                SurfacePoint truth = frame.SurfaceUnder(p.Position.X, p.Position.Z, p.Position.Y);
                float height = Vector3.Dot(p.Position - truth.Frame.Position, truth.Frame.Normal);
                Assert.InRange(p.Height - height, -0.05f - 0.02f * MathF.Abs(height), 0.05f + 0.02f * MathF.Abs(height));
                Assert.True(Vector3.Dot(p.TrackUp, truth.Frame.Normal) > 0.999f);
            }
        }
        Assert.True(fx.PuffCount > 10);
        Assert.True(MathF.Abs(fx.Puff(0).TrackDistance - 200f) > 60f);
    }

    // El mismo segundo, en 30, 60 o 144 trozos: el humo, las brasas y su aspecto acaban igual
    [Theory]
    [InlineData(30)]
    [InlineData(144)]
    public void Movement_does_not_depend_on_fps(int fps)
    {
        SevereDamageFx Moved(int steps)
        {
            var fx = Fx(seed: 5);
            fx.Step(Ship(60f), 1f, 0, null, 0.2f);
            for (int i = 0; i < steps; i++)
                fx.Update(0.75f / steps);
            return fx;
        }
        SevereDamageFx a = Moved(60), b = Moved(fps);
        Assert.True(a.PuffCount > 10 && a.EmberCount > 2);
        Assert.Equal((a.PuffCount, a.EmberCount), (b.PuffCount, b.EmberCount));
        for (int i = 0; i < a.PuffCount; i++)
        {
            Assert.InRange(Vector3.Distance(a.Puff(i).Position, b.Puff(i).Position), 0f, 2e-3f);
            Assert.Equal(a.Radius(a.Puff(i)), b.Radius(b.Puff(i)), 3);
        }
        for (int i = 0; i < a.EmberCount; i++)
            Assert.InRange(Vector3.Distance(a.PositionOf(a.Ember(i)), b.PositionOf(b.Ember(i))), 0f, 2e-3f);
    }

    [Fact]
    public void Embers_and_sparks_of_the_spec()
    {
        var fx = Fx();
        var sparks = new SparkField(CollisionFxSettings.Default);
        int bursts = 0, before = 0;
        for (int i = 0; i < 600; i++)
        {
            fx.Step(Ship(50f), 1f, 0, sparks, Dt);
            if (sparks.Count > before)
            {
                Assert.InRange(sparks.Count - before, 14, 35);
                bursts++;
            }
            before = sparks.Count;
        }
        Assert.InRange(bursts, 7, 20);   // uno cada 0,35–1,45 s en 10 s
        for (int i = 0; i < sparks.Count; i++)
        {
            Assert.InRange(Vector3.Distance(sparks[i].Velocity, new Vector3(0f, 0f, -50f)), 0f, 5.01f);
            Assert.InRange(sparks[i].Life, 0.25f, 0.8f);
        }
        Assert.InRange(fx.EmberCount, 268, 271);
        for (int i = 0; i < fx.EmberCount; i++)
        {
            Assert.InRange(fx.Ember(i).Velocity.Y, 1.6f, 4.2f);
            Assert.InRange(fx.Ember(i).Velocity.Z, -50f * 0.85f - 0.8f, -50f * 0.85f + 0.8f);
        }

        // A más de 200 m, solo humo
        var far = Fx();
        for (int i = 0; i < 120; i++)
            far.Step(Ship(50f, own: false, eye: 250f), 1f, 0, sparks, Dt);
        Assert.True(far.PuffCount > 0);
        Assert.Equal((0, before), (far.EmberCount, sparks.Count));
    }

    [Fact]
    public void The_light_flickers_and_a_spark_burst_lights_it_up_for_a_moment()
    {
        var fx = Fx();
        float low = 1f, high = 0f, flash = 0f;
        for (int i = 0; i < 600; i++)
        {
            fx.Step(Ship(0f), 1f, 0, null, Dt);
            flash = MathF.Max(flash, fx.Flash(0));
            fx.Update(Dt);
            low = MathF.Min(low, fx.Flicker(0));
            high = MathF.Max(high, fx.Flicker(0));
        }
        Assert.InRange(low, 0.56f, 0.62f);
        Assert.InRange(high, 0.94f, 1f);
        Assert.Equal(0.35f * CrashLights.Medium, flash, 4);
        fx.Update(1f);
        Assert.Equal(0f, fx.Flash(0));
        float night = fx.LightStrength(0);
        fx.Night = false;
        Assert.Equal(0.6f * night, fx.LightStrength(0), 4);
    }

    [Fact]
    public void Lights_go_to_your_ship_and_the_two_nearest_rivals_without_jumps()
    {
        var fx = Fx();
        var lights = new SevereFireLights();
        float[] eye = { 5f, 30f, 60f, 90f };
        void Run(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                for (int id = 0; id < 4; id++)
                    fx.Step(Ship(50f, id, id == 0, eye[id]), 1f, 0, null, Dt);
                float[] last = Enumerable.Range(0, 3).Select(lights.LevelOf).ToArray();
                int[] slots = Enumerable.Range(0, 3).Select(lights.SlotOf).ToArray();
                lights.Update(fx, Dt);
                for (int l = 0; l < 3; l++)
                {
                    Assert.InRange(MathF.Abs(lights.LevelOf(l) - last[l]), 0f, 0.15f);
                    if (lights.SlotOf(l) != slots[l])
                        Assert.InRange(last[l], 0f, 0.03f);   // cambia de nave casi apagada
                }
            }
        }
        Run(120);
        Assert.Equal(new[] { 0, 1, 2 }, Enumerable.Range(0, 3).Select(lights.SlotOf));
        Assert.True(lights.LevelOf(2) > 0.99f);
        eye[3] = 10f;   // el cuarto adelanta a los otros
        Run(120);
        Assert.Equal(new[] { 0, 1, 3 }, Enumerable.Range(0, 3).Select(lights.SlotOf));
        Assert.Equal(1, fx.NearerRivals(1));
        Assert.Equal(2, fx.NearerRivals(2));
    }

    [Fact]
    public void Two_rivals_side_by_side_do_not_take_turns_with_the_light()
    {
        var fx = Fx();
        var lights = new SevereFireLights();
        float[] eye = { 5f, 20f, 30f, 32f };
        void Run(int steps, float sway)
        {
            for (int i = 0; i < steps; i++)
            {
                for (int id = 0; id < 4; id++)
                    fx.Step(Ship(50f, id, id == 0, eye[id] + (id == 3 ? sway * MathF.Sin(0.3f * i) : 0f)), 1f, 0, null, Dt);
                lights.Update(fx, Dt);
            }
        }
        Run(120, 0f);
        for (int i = 0; i < 20; i++)   // el 3, de 28 a 36 m: pasa al 2 una y otra vez
        {
            Run(17, 4f);
            Assert.Equal(new[] { 0, 1, 2 }, Enumerable.Range(0, 3).Select(lights.SlotOf));
            Assert.True(lights.LevelOf(2) > 0.99f);
        }
        eye[3] = 8f;   // claramente más cerca que los dos: se la quita al más lejano
        Run(120, 0f);
        Assert.Equal(new[] { 0, 1, 3 }, Enumerable.Range(0, 3).Select(lights.SlotOf));
    }

    [Fact]
    public void Nothing_changes_with_the_pause()
    {
        var fx = Fx();
        for (int i = 0; i < 60; i++)
        {
            fx.Step(Ship(50f), 1f, 0, null, Dt);
            fx.Update(Dt);
        }
        SeverePuff puff = fx.Puff(0);
        SevereEmber ember = fx.Ember(0);
        (int, int, float) before = (fx.PuffCount, fx.EmberCount, fx.TimeOf(0));
        fx.Update(0f);
        fx.Step(Ship(50f), 1f, 0, null, 0f);
        Assert.Equal(before, (fx.PuffCount, fx.EmberCount, fx.TimeOf(0)));
        Assert.Equal(puff.Position, fx.Puff(0).Position);
        Assert.Equal(ember.Age, fx.Ember(0).Age);
    }

    // Sin basura por paso ni por frame (CLAUDE.md): ocho naves en nivel 3, con sus chispas, láminas y luces
    [Fact]
    public void A_step_and_a_frame_do_not_allocate()
    {
        var fx = Fx();
        var lights = new SevereFireLights();
        var sparks = new SparkField(CollisionFxSettings.Default);
        var sheets = new SevereFlame[fx.SheetsPerShip];
        float sink = 0f;
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                for (int id = 0; id < 8; id++)
                    fx.Step(Ship(50f, id, id == 0, id * 10f), 1f, 0, sparks, Dt);
                sparks.Clear();
                fx.Update(Dt);
                lights.Update(fx, Dt);
                for (int s = 0; s < fx.Ships; s++)
                    sink += fx.Flames(s, sheets) + fx.GlowStrength(s) + fx.LightStrength(s) + fx.HeatAt(s, 8f);
                for (int p = 0; p < fx.PuffCount; p++)
                    sink += fx.Radius(fx.Puff(p)) + fx.Opacity(fx.Puff(p)) + fx.TintOf(fx.Puff(p));
                for (int e = 0; e < fx.EmberCount; e++)
                    sink += fx.PositionOf(fx.Ember(e)).X + fx.BrightnessOf(fx.Ember(e));
            }
        }
        Run(600);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Run(600);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.True(float.IsFinite(sink) && fx.PuffCount > 1000);
    }

    [Fact]
    public void Puff_texture_is_round_uneven_and_has_volume()
    {
        var pixels = PuffTexture.Pixels();
        int n = PuffTexture.Size;
        Assert.Equal(n * n, pixels.Length);
        for (int i = 0; i < n; i++)
            Assert.Equal((0f, 0f), (pixels[i].Alpha, pixels[i * n].Alpha));
        Assert.True(Enumerable.Range(-8, 16).Max(i => pixels[(n / 2 + i) * n + n / 2 + i].Alpha) > 0.3f);
        Assert.InRange(pixels.Min(p => p.Shade), 0f, 0.35f);
        Assert.InRange(pixels.Max(p => p.Shade), 0.65f, 1f);
        Assert.All(pixels, p => Assert.InRange(p.Alpha, 0f, 1f));
    }
}
