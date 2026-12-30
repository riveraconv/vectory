using System;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.ShipTests;

// Cámaras del trompo y de la nave cruzada (spec docs/naves-12-choques.md, 9.1; pruebas 19, 23 y 24 de 14)
public class CrashCameraTests
{
    private const float Dt = 1f / 60f;
    private const float Deg = MathF.PI / 180f;
    private const float Rate = 83f;   // FollowRate del juego

    private static float Angle(float a) => MathF.IEEERemainder(a, 2f * MathF.PI) / Deg;
    private static Vector2 Going(float yaw, float speed) => new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw)) * speed;

    [Fact]
    public void Without_hits_it_does_nothing()
    {
        var crash = new CrashCamera();
        for (int i = 0; i < 100; i++)
            crash.Update(new CrashCameraInput { Velocity = Going(1f, 80f), CockpitShake = 1f, ShowOutside = true }, Dt);
        Assert.False(crash.Active || crash.Outside);
        Assert.Equal((0f, 0f, 0f, 0f), (crash.RealSpeedShare, crash.HeadTurn, crash.HeadPitch, crash.HeadRoll));
        Assert.Equal(Vector3.Zero, crash.Limit(Straight, 5f, new Vector3(300f, -50f, -500f), Dt));
    }

    // En trompo va hacia donde va la nave, con 0,3 s; por debajo de 6 m/s se queda
    [Fact]
    public void In_a_spin_it_looks_where_the_ship_goes()
    {
        var crash = new CrashCamera();
        float camera = 0f;
        for (int i = 0; i < 18; i++)
        {
            crash.Update(new CrashCameraInput { Spinning = true, Hits = 1, Rate = 7f, Velocity = Going(1f, 50f) }, Dt);
            camera = crash.Follow(camera, 7f * i * Dt, Rate, Dt);
        }
        Assert.Equal(1f - MathF.Exp(-1f), camera, 0.001f);
        crash.Update(new CrashCameraInput { Spinning = true, Hits = 1, Velocity = Going(2f, 5.9f) }, Dt);
        Assert.Equal(camera, crash.Follow(camera, 3f, Rate, Dt));
    }

    // Al acabar vuelve detrás del morro en 1,7 s, sin saltos, y queda la cámara de siempre. Tras cruzarse, en la mitad
    [Theory]
    [InlineData(true, 1.7f)]
    [InlineData(false, 0.85f)]
    public void It_goes_back_behind_the_nose_little_by_little(bool spin, float time)
    {
        var crash = new CrashCamera();
        float camera = 0f, yaw = 170f * Deg;
        if (spin)
            crash.Update(new CrashCameraInput { Spinning = true, Hits = 1, Velocity = Going(0f, 50f) }, Dt);
        else
            yaw = 35f * Deg;
        int active = 0;
        float last = camera, first = 0f;
        for (int i = 0; i < 180; i++)
        {
            crash.Update(new CrashCameraInput { Hits = 1, Velocity = Going(0f, 50f) }, Dt);
            if (!crash.Active)
                break;
            active++;
            camera = crash.Follow(camera, yaw, Rate, Dt);
            Assert.InRange(MathF.Abs(Angle(camera - last)), 0f, 12f);
            last = camera;
            if (i == 5)
                first = Angle(camera) / Angle(yaw);
        }
        Assert.InRange(active * Dt, time - 0.05f, time + 0.05f);
        Assert.InRange(first, 0.1f, 0.4f);
        Assert.Equal(Angle(yaw), Angle(camera), 0.2f);
    }

    // 19. A 60, 144 y 240 fps, lo mismo: persecución y cabina
    [Fact]
    public void The_cameras_move_the_same_at_any_frame_rate()
    {
        float[] fps = { 60f, 144f, 240f };
        var crash = fps.Select(_ => new CrashCamera()).ToArray();
        var camera = new float[3];
        // Trompo de 1,5 s frenando de 7 a 1 rad/s; luego la nave gira a 1 rad/s
        float Yaw(float t) => t < 1.5f ? 7f * t - 2f * t * t : 6f + (t - 1.5f);
        for (int twelfth = 0; twelfth < 48; twelfth++)
        {
            for (int k = 0; k < 3; k++)
                for (int i = 1; i <= (int)fps[k] / 12; i++)
                {
                    float t = twelfth / 12f + i / fps[k];
                    bool spin = twelfth < 18;
                    crash[k].Update(new CrashCameraInput
                    {
                        Spinning = spin, Hits = 1, Rate = spin ? 7f - 4f * t : 0f, Velocity = Going(0.3f * t, spin ? 60f - 12f * t : 40f), CockpitShake = 1f
                    }, 1f / fps[k]);
                    camera[k] = crash[k].Active ? crash[k].Follow(camera[k], Yaw(t), Rate, 1f / fps[k])
                        : camera[k] + MathF.IEEERemainder(Yaw(t) - camera[k], 2f * MathF.PI) * (1f - MathF.Exp(-Rate / fps[k]));
                }
            for (int k = 1; k < 3; k++)
            {
                Assert.True(MathF.Abs(Angle(camera[k] - camera[0])) < 0.5f, $"{fps[k]} fps, {twelfth}/12 s: {Angle(camera[k] - camera[0]):0.00} deg");
                Assert.True(MathF.Abs(Angle(crash[k].HeadTurn - crash[0].HeadTurn)) < 0.5f);
            }
        }
    }

    // Cabina: la cabeza se adelanta al giro, con tope, y del casco llega una parte. A COCKPIT SHAKE 0, solo el giro
    [Fact]
    public void The_head_leads_the_turn()
    {
        foreach (float shake in new[] { 1f, 0.5f, 0f })
        {
            var crash = new CrashCamera();
            for (int i = 0; i < 60; i++)
                crash.Update(new CrashCameraInput { Spinning = true, Hits = 1, Rate = 6f, HullPitch = -0.1f, HullRoll = 0.1f, CockpitShake = shake }, Dt);
            Assert.Equal(0.3f, crash.HeadTurn, 0.001f);
            Assert.Equal(-0.045f * shake, crash.HeadPitch, 5);
            Assert.Equal(0.03f * shake, crash.HeadRoll, 5);
            for (int i = 0; i < 60; i++)
                crash.Update(new CrashCameraInput { Spinning = true, Hits = 1, Rate = -14f, HullPitch = -1f, HullRoll = 1f, CockpitShake = shake }, Dt);
            Assert.Equal(-0.5f, crash.HeadTurn, 0.001f);
            Assert.Equal(-0.06f * shake, crash.HeadPitch, 5);
            Assert.Equal(0.07f * shake, crash.HeadRoll, 5);
            for (int i = 0; i < 120; i++)
                crash.Update(new CrashCameraInput { Hits = 1, CockpitShake = shake }, Dt);
            Assert.Equal((0f, 0f, 0f), (crash.HeadTurn, crash.HeadPitch, crash.HeadRoll));
        }
    }

    [Fact]
    public void The_outside_view_lasts_half_a_second_more()
    {
        var crash = new CrashCamera();
        crash.Update(new CrashCameraInput { Spinning = true, Hits = 1 }, Dt);
        Assert.False(crash.Outside);
        crash.Update(new CrashCameraInput { Spinning = true, Hits = 1, ShowOutside = true }, Dt);
        Assert.True(crash.Outside);
        int steps = 0;
        while (crash.Outside && steps < 100)
        {
            crash.Update(new CrashCameraInput { Hits = 1, ShowOutside = true }, Dt);
            steps++;
        }
        Assert.InRange(steps, 29, 31);
    }

    // 23. Sin tiempo no cambia nada, y Reset lo deja a cero sin volver a contar el golpe
    [Fact]
    public void No_time_changes_nothing_and_reset_cleans()
    {
        var crash = new CrashCamera();
        crash.Update(new CrashCameraInput { Spinning = true, Hits = 3, Rate = 7f, Velocity = Going(1f, 50f), HullPitch = 0.1f, CockpitShake = 1f, ShowOutside = true }, Dt);
        var before = (crash.HeadTurn, crash.HeadPitch, crash.RealSpeedShare, crash.Outside);
        crash.Update(default, 0f);
        Assert.Equal(before, (crash.HeadTurn, crash.HeadPitch, crash.RealSpeedShare, crash.Outside));
        Assert.Equal(0.4f, crash.Follow(0.4f, 2f, Rate, 0f));
        crash.Reset();
        Assert.Equal((0f, 0f, 0f, false), (crash.HeadTurn, crash.HeadPitch, crash.RealSpeedShare, crash.Outside));
        crash.Update(new CrashCameraInput { Hits = 3 }, Dt);
        Assert.False(crash.Active);
    }

    private static readonly TrackFrame Straight = new(Enumerable.Range(0, 400).Select(i => new Vector3(0f, 0f, -5f * i))
        .Concat(Enumerable.Range(0, 400).Select(i => new Vector3(1000f, 0f, -2000f + 5f * i))).ToArray());

    // Nunca pasa de la barrera ni baja de la pista, también con peralte y cuestas, y no da saltos al entrar ni al salir
    [Theory]
    [InlineData("test_hills")]
    [InlineData("circuit_01")]
    public void It_never_crosses_the_barrier_or_the_track(string circuit)
    {
        TrackFile file = TrackFile.Load(circuit);
        TrackFrame track = file.Frame();
        float barrier = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap);
        int cut = 0;
        for (float at = 0f; at < track.LapLength; at += track.LapLength / 40f)
            foreach (float side in new[] { 1f, -1f })
            {
                // La nave rebota en el muro y sale girando: la cámara, detrás de su velocidad, queda fuera
                var crash = new CrashCamera();
                float lateral = side * (barrier - 3f), distance = at;
                FramePoint f = track.At(distance);
                float yaw = MathF.Atan2(-f.PlanTangent.X, -f.PlanTangent.Z);
                float camera = yaw, lastCut = 0f;
                for (int i = 0; i < 260; i++)
                {
                    bool spin = i is > 5 and < 90;
                    distance += (spin ? 30f : 10f) * Dt;
                    lateral -= side * 5f * Dt;
                    f = track.At(distance);
                    var tangent = Vector2.Normalize(new Vector2(f.PlanTangent.X, f.PlanTangent.Z));
                    var right = Vector2.Normalize(new Vector2(f.PlanRight.X, f.PlanRight.Z));
                    crash.Update(new CrashCameraInput { Spinning = spin, Hits = i > 5 ? 1 : 0, Rate = 7f, Velocity = tangent * 12f - right * (side * 30f) }, Dt);
                    float nose = MathF.Atan2(-tangent.X, -tangent.Y) + (i > 5 ? side * 2f : 0f);
                    camera = crash.Active ? crash.Follow(camera, nose, Rate, Dt) : nose;
                    Vector3 ship = f.PointAt(lateral, Track.ShipHover);
                    Vector3 position = ship + new Vector3(MathF.Sin(camera), 0f, MathF.Cos(camera)) * 9f + Vector3.UnitY * 1.8f;
                    Vector3 moved = crash.Limit(track, barrier, position, Dt);
                    if (i <= 5)
                        Assert.Equal(Vector3.Zero, moved);
                    if (moved.Length() > 0.5f)
                        cut++;

                    Vector3 placed = position + moved;
                    SurfacePoint surface = track.SurfaceUnder(placed.X, placed.Z, placed.Y);
                    float over = MathF.Abs(Vector3.Dot(placed - surface.Frame.Position, surface.Frame.Right)) - (barrier - ChaseCameraLife.BarrierMargin);
                    float height = surface.Height * surface.Frame.Normal.Y;
                    string what = $"{circuit}: {at:0} m, side {side}, step {i}";
                    if (crash.Active && i > 6)
                    {
                        Assert.True(over < ChaseCameraLife.BarrierMargin, $"{what}: {over:0.00} m over");
                        Assert.True(height > 0f, $"{what}: height {height:0.00}");
                    }
                    if (i > 60 && spin)
                    {
                        Assert.True(over < 0.1f, $"{what}: {over:0.00} m over");
                        Assert.True(height > ChaseCameraLife.MinHeight - 0.05f, $"{what}: height {height:0.00}");
                    }
                    if (i > 0)
                        Assert.True(MathF.Abs(moved.Length() - lastCut) < 0.6f, $"{what}: the limit jumps {moved.Length() - lastCut:0.00} m");
                    lastCut = moved.Length();
                }
            }
        Assert.True(cut > 100);
    }

    // Lo que la cámara de siempre ya se pasaba al llegar el golpe se quita poco a poco; al terminar, se suelta igual
    [Fact]
    public void The_limit_comes_in_and_out_smoothly()
    {
        var limit = new CameraLimit();
        Assert.Equal(0f, limit.Apply(3f, false, Dt));
        float last = 0f;
        for (int i = 0; i < 60; i++)
        {
            float cut = limit.Apply(3f, true, Dt);
            Assert.InRange(cut - last, 0f, 0.45f);
            last = cut;
        }
        Assert.Equal(3f, last, 0.02f);
        Assert.Equal(1f, limit.Apply(-1f, true, Dt) + 1f);
        Assert.Equal(0.5f, limit.Apply(0.5f, true, Dt), 3);
        for (int i = 0; i < 60; i++)
            limit.Apply(3f, true, Dt);
        last = 3f;
        int steps = 0;
        for (; steps < 300 && !limit.Released; steps++)
        {
            float cut = limit.Apply(3f, false, Dt);
            Assert.InRange(last - cut, -0.001f, 0.21f);
            last = cut;
        }
        Assert.Equal(0f, last);
        Assert.True(limit.Released);
    }

    // ---------- 9.2 Golpe de cámara ----------

    private static CrashImpulse Blow(float right, float forward, ImpactLevel level = ImpactLevel.Strong) =>
        new(Vector2.Zero, new Vector2(right, forward), 30f, level, 0f);

    // La nave mira a −Z
    private static CameraKick Kick(float right, float forward, ImpactLevel level = ImpactLevel.Strong) =>
        CameraKick.From(Blow(right, forward, level), Vector2.UnitX, -Vector2.UnitY);

    // Contra el golpe, con la fuerza de la tabla sea cual sea la del golpe, y un 25 % hacia arriba. Izquierda y derecha, en espejo
    [Theory]
    [InlineData(ImpactLevel.Medium, 10.8f, 0.7f)]
    [InlineData(ImpactLevel.Strong, 27f, 1.5f)]
    public void The_kick_goes_against_the_hit(ImpactLevel level, float push, float roll)
    {
        // El muro de la derecha empuja a la izquierda: la cámara sigue hacia la derecha
        CameraKick right = Kick(-8f, 0f, level), left = Kick(20f, 0f, level);
        Assert.Equal(new Vector3(push, push * 0.25f, 0f), right.Velocity);
        Assert.Equal(new Vector3(-push, push * 0.25f, 0f), left.Velocity);
        Assert.Equal((roll, -roll), (right.Roll, left.Roll));

        // De frente: hacia delante, sin giro
        CameraKick front = Kick(0f, -30f, level);
        Assert.Equal(new Vector3(0f, push * 0.25f, -push), front.Velocity);
        Assert.Equal(0f, front.Roll);

        // Con la nave mirando a +X, su derecha es +Z
        CameraKick turned = CameraKick.From(Blow(-8f, 0f, level), Vector2.UnitY, Vector2.UnitX);
        Assert.Equal(new Vector3(0f, push * 0.25f, push), turned.Velocity);
    }

    [Fact]
    public void Several_hits_add_up_to_one_strong_hit()
    {
        Assert.Equal(new Vector3(0f, 6.75f, 0f), Kick(-8f, 0f).With(Kick(8f, 0f)).Velocity);
        CameraKick both = Kick(-8f, 0f).With(Kick(-8f, 0f));
        Assert.Equal(new Vector3(27f, 6.75f, 0f), both.Velocity);
        Assert.Equal(1.5f, both.Roll);
    }

    [Fact]
    public void The_ship_gives_the_kick_once_and_only_with_crash_on()
    {
        var physics = new ShipPhysics();
        physics.Hit(Blow(-8f, 0f));
        Vector3 taken = physics.TakeCameraKick().Velocity;
        Assert.Equal(27f, new Vector2(taken.X, taken.Z).Length(), 3);
        Assert.Equal(default, physics.TakeCameraKick());
        physics.Hit(Blow(-8f, 0f));
        physics.ClearCrash();
        Assert.Equal(default, physics.TakeCameraKick());
        physics.UseCrash = false;
        physics.Hit(Blow(-8f, 0f));
        Assert.Equal(default, physics.TakeCameraKick());
    }

    // Sale hacia donde iba la nave, vuelve con rebote y acaba quieta del todo
    [Fact]
    public void The_kick_comes_back_and_stops()
    {
        var crash = new CrashCamera();
        crash.Update(new CrashCameraInput { Kick = Kick(-8f, 0f), CockpitShake = 1f }, Dt);
        float most = crash.Shift.X, least = 0f, roll = crash.ShiftRoll;
        Assert.True(most > 0f && crash.Shift.Y > 0f && roll > 0f);
        int moving = 1;
        for (; moving < 300 && (crash.Shift != Vector3.Zero || crash.ShiftRoll != 0f); moving++)
        {
            crash.Update(new CrashCameraInput { CockpitShake = 1f }, Dt);
            most = MathF.Max(most, crash.Shift.X);
            least = MathF.Min(least, crash.Shift.X);
        }
        Assert.InRange(most, 0.65f, 0.85f);
        Assert.InRange(least, -most * 0.45f, -most * 0.25f);
        Assert.InRange(moving, 30, 150);
        Assert.Equal((Vector3.Zero, 0f), (crash.CockpitShift, crash.CockpitShiftRoll));
    }

    // 19. Igual a 60, 144 y 240 fps
    [Fact]
    public void The_kick_is_the_same_at_any_frame_rate()
    {
        float[] fps = { 60f, 144f, 240f };
        var crash = fps.Select(_ => new CrashCamera()).ToArray();
        for (int twelfth = 0; twelfth < 24; twelfth++)
        {
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < (int)fps[k] / 12; i++)
                    crash[k].Update(new CrashCameraInput { Kick = i == 0 && twelfth is (0 or 3) ? Kick(-8f, 5f) : default, CockpitShake = 1f }, 1f / fps[k]);
            for (int k = 1; k < 3; k++)
            {
                Assert.True(Vector3.Distance(crash[k].Shift, crash[0].Shift) < 0.001f, $"{fps[k]} fps, {twelfth}/12 s");
                Assert.True(Vector3.Distance(crash[k].CockpitShift, crash[0].CockpitShift) < 0.001f);
                Assert.Equal(crash[0].ShiftRoll, crash[k].ShiftRoll, 0.0005f);
            }
        }
    }

    // 24. En cabina, el 10 % y la mitad del giro, por COCKPIT SHAKE; a 0, nada. La de persecución no cambia con él
    [Theory]
    [InlineData(1f)]
    [InlineData(0.5f)]
    [InlineData(0f)]
    public void The_cockpit_gets_a_part_of_the_kick(float shake)
    {
        var crash = new CrashCamera();
        for (int i = 0; i < 20; i++)
        {
            crash.Update(new CrashCameraInput { Kick = i == 0 ? Kick(-8f, 3f) : default, CockpitShake = shake }, Dt);
            Assert.NotEqual(Vector3.Zero, crash.Shift);
            Assert.Equal(crash.Shift * (0.1f * shake), crash.CockpitShift);
            Assert.Equal(crash.ShiftRoll * 0.5f * shake, crash.CockpitShiftRoll, 6);
        }
    }

    [Fact]
    public void No_time_keeps_the_kick_and_reset_removes_it()
    {
        var crash = new CrashCamera();
        crash.Update(new CrashCameraInput { Kick = Kick(-8f, 0f), CockpitShake = 1f }, Dt);
        Vector3 before = crash.Shift;
        crash.Update(new CrashCameraInput { CockpitShake = 1f }, 0f);
        Assert.Equal(before, crash.Shift);
        crash.Reset();
        crash.Update(new CrashCameraInput { CockpitShake = 1f }, Dt);
        Assert.Equal((Vector3.Zero, 0f, Vector3.Zero, 0f), (crash.Shift, crash.ShiftRoll, crash.CockpitShift, crash.CockpitShiftRoll));
    }

    // El golpe queda dentro del tope aunque no haya trompo: ni pasa de la barrera más que la cámara de siempre, ni baja de la pista
    [Theory]
    [InlineData("test_hills")]
    [InlineData("circuit_01")]
    public void The_kick_never_crosses_the_barrier_or_the_track(string circuit)
    {
        TrackFile file = TrackFile.Load(circuit);
        TrackFrame track = file.Frame();
        float barrier = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap);
        float limit = barrier - ChaseCameraLife.BarrierMargin;
        int cut = 0;
        for (float at = 0f; at < track.LapLength; at += track.LapLength / 60f)
            foreach (float side in new[] { 1f, -1f })
                foreach (float height in new[] { 1.8f, -1f })
                {
                    var crash = new CrashCamera();
                    for (int i = 0; i < 60; i++)
                    {
                        FramePoint f = track.At(at + i * 0.5f);
                        var right = new Vector2(f.PlanRight.X, f.PlanRight.Z);
                        var forward = new Vector2(f.PlanTangent.X, f.PlanTangent.Z);
                        CameraKick kick = i == 1 ? CameraKick.From(Blow(-side * 20f, -5f), right, forward) : default;
                        crash.Update(new CrashCameraInput { Kick = kick, Velocity = forward * 30f }, Dt);
                        Vector3 camera = f.PointAt(side * (limit - 0.1f), Track.ShipHover + height);
                        Vector3 placed = camera + crash.Limit(track, barrier, camera, Dt);
                        if (Vector3.Distance(placed, camera + crash.Shift) > 0.2f)
                            cut++;
                        SurfacePoint surface = track.SurfaceUnder(placed.X, placed.Z, placed.Y);
                        float over = MathF.Abs(Vector3.Dot(placed - surface.Frame.Position, surface.Frame.Right)) - limit;
                        string what = $"{circuit}: {at:0} m, side {side}, step {i}";
                        Assert.True(over < 0.1f, $"{what}: {over:0.00} m over");
                        Assert.True(surface.Height * surface.Frame.Normal.Y > ChaseCameraLife.MinHeight - 0.05f, $"{what}: height {surface.Height:0.00}");
                    }
                }
        Assert.True(cut > 100);
    }
}
