using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Vectory.Ship;
using Xunit;
using Xunit.Abstractions;

namespace Vectory.Test.ShipTests;

// Movimiento del casco en marcha (spec docs/naves-8-movimiento.md, 3 y 8)
public class RideMotionTests
{
    private const float Dt60 = 1f / 60f;
    private const float RadToDeg = 180f / MathF.PI;
    private const float Far = 1000f;

    private readonly ITestOutputHelper _output;

    public RideMotionTests(ITestOutputHelper output) => _output = output;

    // Sin la vida a tope, para ver solo lo que se mide
    private static readonly RideSettings Calm = RideSettings.Default with { Life = 0f };

    private static ShipVisualProfile Visual(string ship) => ship switch
    {
        "vector" => VectorShip.Definition.Visual,
        "blade" => BladeShip.Definition.Visual,
        "hammer" => HammerShip.Definition.Visual,
        // Una nave nueva: sin ficha ni puntos
        _ => VectorShip.Definition.Visual with { Ride = new RideProfile(), Extremes = null }
    };

    private static RideMotion Motion(string ship, int participant = 0) =>
        new(Visual(ship).Ride, Visual(ship).RideExtremes, participant);

    private static RideInput Input(float steer, float ratio = 1f, bool drifting = false, float gap = Far) => new()
    {
        Steer = steer,
        Order = steer,
        Speed = 110f * ratio,
        TopSpeed = 110f,
        Drifting = drifting,
        WallGap = gap,
        Height = 2f
    };

    private static void Run(RideMotion motion, RideInput input, float seconds, float dt = Dt60, Action? each = null, RideSettings? settings = null)
    {
        int frames = (int)MathF.Round(seconds / dt);
        for (int i = 0; i < frames; i++)
        {
            motion.Update(input, settings ?? Calm, dt);
            each?.Invoke();
        }
    }

    private static float Roll(RideMotion motion) => motion.Pose.Roll * RadToDeg;

    // Prueba 1. Los picos valen también para el otro lado
    [Theory]
    [InlineData("vector", 25f, 28.5f)]
    [InlineData("hammer", 25f, 28.5f)]
    [InlineData("blade", 23f, 26.3f)]
    public void FullTurnAtTopSpeed_SettlesAtTheMaximum_AndDoesNotOvershootTooMuch(string ship, float settled, float peak)
    {
        foreach (float side in new[] { 1f, -1f })
        {
            RideMotion motion = Motion(ship);
            float highest = 0f;
            Run(motion, Input(side), 4f, each: () => highest = MathF.Max(highest, side * Roll(motion)), settings: RideSettings.Default);
            _output.WriteLine($"{ship}: peak {highest:0.0}, settled {side * Roll(motion):0.0}");
            Assert.InRange(side * Roll(motion), settled - 2f, settled + 2f);
            Assert.InRange(highest, settled, peak + 0.01f);
        }
    }

    // Prueba 2
    [Theory]
    [InlineData("vector", 37.7f)]
    [InlineData("hammer", 37.7f)]
    [InlineData("blade", 34.7f)]
    public void Drift_LeansMore_WithinItsPeak(string ship, float peak)
    {
        RideMotion motion = Motion(ship);
        float highest = 0f;
        Run(motion, Input(1f, 0.8f, drifting: true), 20f, each: () => highest = MathF.Max(highest, Roll(motion)), settings: RideSettings.Default);
        _output.WriteLine($"{ship}: peak {highest:0.0}");
        Assert.InRange(highest, Visual(ship).Ride.BankScale * 33f, peak + 0.01f);
    }

    // Prueba 3 y respuesta al giro (3.2)
    [Fact]
    public void HalfSpeed_GivesAlmostTheWholeLean_AndSmallTurnsToo()
    {
        Assert.InRange(RideMotion.SpeedFactor(0.5f), 0.84f, 0.86f);
        Assert.Equal(0f, RideMotion.SpeedFactor(0f));
        Assert.Equal(1f, RideMotion.SpeedFactor(1f), 5);
        Assert.Equal(1f, RideMotion.SpeedFactor(3f));

        Assert.Equal(0f, RideMotion.SteerResponse(0f));
        Assert.Equal(1f, RideMotion.SteerResponse(1f), 5);
        Assert.Equal(-1f, RideMotion.SteerResponse(-1f), 5);
        Assert.InRange(RideMotion.SteerResponse(0.3f), 0.42f, 0.5f);
        Assert.Equal(-RideMotion.SteerResponse(0.3f), RideMotion.SteerResponse(-0.3f));
    }

    // Prueba 4: tiempo hasta el 90 % y lo que se pasa del ángulo en que se asienta
    [Fact]
    public void EachShip_HasItsCharacter()
    {
        (float time, float over) Measure(string ship)
        {
            RideMotion motion = Motion(ship);
            float max = 25f * Visual(ship).Ride.BankScale;
            float t = 0f, arrival = -1f, highest = 0f;
            Run(motion, Input(1f), 4f, 1f / 240f, () =>
            {
                t += 1f / 240f;
                if (arrival < 0f && Roll(motion) >= 0.9f * max)
                    arrival = t;
                highest = MathF.Max(highest, Roll(motion));
            });
            return (arrival, highest / max);
        }

        (float time, float over) vector = Measure("vector"), blade = Measure("blade"), hammer = Measure("hammer");
        Assert.True(blade.over < vector.over);
        Assert.True(hammer.time > vector.time);
        Assert.True(hammer.time > blade.time);
    }

    // Prueba 5
    [Theory]
    [InlineData(1f, 1f, 1)]
    [InlineData(-1f, 1f, 1)]
    [InlineData(1f, 0.22f, 0)]    // 87 km/h
    [InlineData(0.12f, 1f, 0)]    // tumbada menos de 11,5°
    public void Whip_NeedsLeanAndSpeed(float from, float ratio, int expected)
    {
        RideMotion motion = Motion("vector");
        RideInput input = Input(from, ratio);
        input.Order = MathF.Sign(from);
        Run(motion, input, 2f);
        input.Order = -input.Order;
        Run(motion, input, 0.4f);
        Assert.Equal(expected, motion.Whips);
    }

    // El giro tarda en llegar al otro lado, pero el latigazo sale con la orden: a la vez que el saltito
    [Fact]
    public void Whip_PushesToTheNewSide_AndHops()
    {
        RideMotion whip = Motion("vector"), plain = Motion("vector");
        Run(whip, Input(1f), 2f);
        Run(plain, Input(1f), 2f);
        RideInput input = Input(1f);
        input.Order = -1f;
        Run(whip, input, 0.1f);
        Run(plain, Input(1f), 0.1f);
        Assert.True(whip.Pose.Roll < plain.Pose.Roll - 0.05f);
        Assert.True(whip.Pose.Rise > plain.Pose.Rise + 0.02f);
    }

    [Fact]
    public void Whip_AtMostOneEveryHalfSecond_AndOnlyWhenTheOrderChanges()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f), 2f);
        // Tumbada a la izquierda (el giro no cambia) y la orden de lado a lado en cada paso
        RideInput input = Input(1f);
        for (int i = 0; i < 29; i++)
        {
            input.Order = -input.Order;
            motion.Update(input, RideSettings.Default, Dt60);
        }
        Assert.Equal(1, motion.Whips);

        // Mantenida, no se repite
        RideMotion held = Motion("vector");
        Run(held, Input(1f), 2f);
        input.Order = -1f;
        Run(held, input, 3f);
        Assert.Equal(1, held.Whips);
    }

    // Pulsar, soltar y pulsar el otro lado también cuenta
    [Fact]
    public void Whip_AfterReleasing()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f), 2f);
        RideInput input = Input(1f);
        input.Order = 0f;
        Run(motion, input, 0.05f);
        input.Order = -1f;
        Run(motion, input, 0.05f);
        Assert.Equal(1, motion.Whips);
    }

    // Convenio de signos (2.1): en una curva a la izquierda, morro a la izquierda y casco hacia la derecha, que es fuera
    [Theory]
    [InlineData("vector", 4f, 0.32f)]
    [InlineData("blade", 5f, 0.16f)]
    [InlineData("hammer", 3f, 0.55f)]
    public void Nose_PointsIn_AndHullSlidesOut(string ship, float yaw, float slide)
    {
        RideMotion motion = Motion(ship);
        Run(motion, Input(1f), 5f);
        Assert.Equal(yaw, motion.Pose.Yaw * RadToDeg, 1);
        Assert.Equal(slide, motion.Pose.Lateral, 2);
        Run(motion, Input(-1f), 5f);
        Assert.Equal(-yaw, motion.Pose.Yaw * RadToDeg, 1);
        Assert.Equal(-slide, motion.Pose.Lateral, 2);
    }

    // Prueba 18
    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void NextToTheWall_NoYawAndNoSlide(string ship)
    {
        foreach (bool drifting in new[] { false, true })
        {
            foreach (float gap in new[] { 0f, 0.2f })
            {
                RideMotion motion = Motion(ship);
                Run(motion, Input(1f, 1f, drifting, gap), 5f, each: () =>
                {
                    Assert.Equal(0f, motion.Pose.Yaw);
                    Assert.Equal(0f, motion.Pose.Lateral);
                });
                Assert.InRange(Roll(motion), 5f, 24f);   // el 55 % del máximo
            }

            RideMotion near = Motion(ship), away = Motion(ship);
            Run(near, Input(1f, 1f, drifting, 3f), 5f);
            Run(away, Input(1f, 1f, drifting), 5f);
            Assert.Equal(away.Pose, near.Pose);
        }
    }

    // Pegarse al muro de golpe, ya girando: no llega tarde
    [Fact]
    public void ReachingTheWall_CutsYawAndSlideAtOnce()
    {
        RideMotion motion = Motion("hammer");
        Run(motion, Input(1f, 1f, drifting: true), 3f);
        motion.Update(Input(1f, 1f, drifting: true, gap: 0.1f), RideSettings.Default, Dt60);
        Assert.Equal(0f, motion.Pose.Yaw);
        Assert.Equal(0f, motion.Pose.Lateral);
    }

    private static float Pitch(RideMotion motion) => motion.Pose.Pitch * RadToDeg;

    // Prueba 6: gas a fondo desde parado y frenada a fondo desde la punta
    [Fact]
    public void Throttle_LiftsTheNose_AndBraking_DropsIt()
    {
        float Brake(string ship, float brake)
        {
            RideMotion motion = Motion(ship);
            float up = 0f, down = 0f, back = 0f, forward = 0f;
            RideInput input = Input(0f, 0.1f);
            input.Acceleration = 25f;
            Run(motion, input, 1.5f, each: () => { up = MathF.Max(up, Pitch(motion)); forward = MathF.Min(forward, motion.Pose.Back); });
            // Desde la punta y con la vida a tope, como se midió la maqueta
            input = Input(0f);
            Run(motion, input, 3f, settings: RideSettings.Default);
            input.Acceleration = -brake;
            Run(motion, input, 1.5f, settings: RideSettings.Default, each: () => { down = MathF.Min(down, Pitch(motion)); back = MathF.Max(back, motion.Pose.Back); });
            _output.WriteLine($"{ship}: up {up:0.0}, down {down:0.0}, forward {forward:0.00}, back {back:0.00}");
            Assert.InRange(up, 3f, 6.5f);
            Assert.InRange(-down, 5f, 9.5f);
            Assert.InRange(-forward, 0.2f, 0.35f);
            Assert.InRange(back, 0.3f, 0.55f);
            return -down;
        }

        float vector = Brake("vector", 45f), blade = Brake("blade", 45.9f), hammer = Brake("hammer", 43.2f);
        Assert.True(hammer > vector);
        Assert.True(vector > blade);
    }

    private static RideInput Boost(int starts, bool boosting = true, bool braked = false)
    {
        RideInput input = Input(0f, 0.5f);
        input.Boosting = boosting;
        input.BoostStarts = starts;
        input.BoostBraked = braked;
        return input;
    }

    // Prueba 7
    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void Boost_CrouchesFirst_ThenShootsForward_AndComesBack(string ship)
    {
        RideMotion motion = Motion(ship);
        Run(motion, Boost(1), 0.1f);
        Assert.True(motion.Pose.Rise < -0.08f);
        Assert.True(motion.Pose.Back > 0.1f);
        Assert.True(motion.Pose.Pitch < 0f);

        float forward = 0f;
        Run(motion, Boost(1), 2.4f, each: () => forward = MathF.Max(forward, -motion.Pose.Back));
        _output.WriteLine($"{ship}: forward {forward:0.00}");
        Assert.InRange(forward, 0.7f, 1.2f);
        Run(motion, Boost(1, false), 0.5f);
        Assert.InRange(motion.Pose.Back, -0.05f, 0.05f);
        Assert.InRange(motion.Pose.Rise, -0.05f, 0.05f);
    }

    // Con el boost activo, el gas no cabecea: manda el tirón
    [Fact]
    public void Boost_IgnoresTheAcceleration()
    {
        RideMotion a = Motion("vector"), b = Motion("vector");
        RideInput pushing = Boost(1);
        pushing.Acceleration = 100f;
        Run(a, Boost(1), 1f);
        Run(b, pushing, 1f);
        Assert.Equal(a.Pose, b.Pose);
    }

    [Fact]
    public void Boost_CancelledByBraking_GoesAwayFast_WithoutAJump()
    {
        RideMotion cancelled = Motion("vector"), whole = Motion("vector");
        Run(cancelled, Boost(1), 0.3f);
        Run(whole, Boost(1), 0.3f);
        float before = cancelled.Pose.Back;
        Assert.True(before < -0.6f);
        Run(cancelled, Boost(1, false, true), Dt60);
        Assert.InRange(cancelled.Pose.Back - before, 0f, 0.2f);
        Run(cancelled, Boost(1, false, true), 0.4f);
        Assert.InRange(cancelled.Pose.Back, -0.05f, 0.05f);

        // Si acaba solo, el tirón sigue hasta el final
        Run(whole, Boost(1, false), 0.4f);
        Assert.True(whole.Pose.Back < -0.2f);
    }

    // Otro boost antes de que acabe el tirón: sigue desde donde estaba
    [Fact]
    public void Boost_Again_DoesNotJump()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Boost(1), 0.4f);
        float before = motion.Pose.Back;
        Run(motion, Boost(2), Dt60);
        Assert.InRange(motion.Pose.Back - before, 0f, 0.25f);
    }

    // 3.7: a tope no para quieta; despacio, sí
    [Fact]
    public void Life_OnlyAtSpeed_AndLessInBlade()
    {
        float Range(string ship, float ratio)
        {
            RideMotion motion = Motion(ship);
            float highest = 0f;
            Run(motion, Input(0f, ratio), 10f, each: () => highest = MathF.Max(highest, MathF.Abs(motion.Pose.Rise)), settings: RideSettings.Default);
            return highest;
        }

        Assert.Equal(0f, Range("vector", 0.3f));   // 119 km/h
        float vector = Range("vector", 1f);
        Assert.InRange(vector, 0.06f, 0.12f);
        Assert.True(Range("blade", 1f) < vector * 0.7f);
    }

    // 3.8: el valle la comprime y levanta el morro menos; la cresta, al revés
    [Fact]
    public void Suspension_ValleyCompresses_AndCrestStretches()
    {
        RideInput valley = Input(0f), crest = Input(0f);
        valley.SurfaceAcceleration = 20f;
        crest.SurfaceAcceleration = -12f;
        RideMotion a = Motion("vector"), b = Motion("vector");
        Run(a, valley, 4f);
        Run(b, crest, 4f);
        Assert.Equal(-0.26f, a.Pose.Rise, 2);
        Assert.Equal(0.156f, b.Pose.Rise, 2);
        Assert.Equal(-0.022f * RadToDeg, Pitch(a), 1);
        Assert.Equal(0.0132f * RadToDeg, Pitch(b), 1);
    }

    // La curvatura de la pista da saltos: el cabeceo, no
    [Fact]
    public void SuspensionPitch_DoesNotJump()
    {
        RideMotion motion = Motion("vector");
        RideInput input = Input(0f);
        input.SurfaceAcceleration = 25f;
        Run(motion, input, 2f);
        float before = Pitch(motion);
        input.SurfaceAcceleration = -14f;
        Run(motion, input, Dt60);
        Assert.InRange(Pitch(motion) - before, 0f, 0.7f);
    }

    [Theory]
    [InlineData(0.2f, 0f, 0.001f)]
    [InlineData(4f, 0.1f, 0.45f)]
    [InlineData(30f, 0.25f, 0.76f)]
    public void Landing_SinksAndBounces(float speed, float min, float max)
    {
        foreach (string ship in new[] { "vector", "blade", "hammer" })
        {
            RideMotion motion = Motion(ship);
            RideInput input = Input(0f);
            input.LandingSpeed = speed;
            motion.Update(input, Calm, Dt60);
            input.LandingSpeed = 0f;
            float lowest = motion.Pose.Rise;
            Run(motion, input, 3f, each: () => lowest = MathF.Min(lowest, motion.Pose.Rise));
            Assert.InRange(-lowest, min, max);
            Assert.InRange(motion.Pose.Rise, -0.02f, 0.02f);
        }
    }

    // El motor frena en el paso; un golpe contra el muro no cuenta, y en el aire tampoco hay gas
    [Fact]
    public void MotorAcceleration_IsThrottleAndBrake()
    {
        var physics = new ShipPhysics();
        physics.Place(Vector3.Zero, 0f, 50f, default);
        ShipTuning tuning = VectorTuning.Values;
        physics.BeginStep(new ShipInput { Brake = true }, false, true, tuning, ShipPhysicsSettings.Default, Dt60);
        Assert.Equal(-45f, physics.MotorAcceleration, 1);
        physics.BeginStep(new ShipInput { Accelerate = true }, false, true, tuning, ShipPhysicsSettings.Default, Dt60);
        Assert.InRange(physics.MotorAcceleration, 5f, 25f);
        physics.ApplyShipContact(default, 0.5f, 0f, false, false, 0f, 0f);
        physics.BeginStep(default, false, true, tuning, ShipPhysicsSettings.Default, Dt60);
        Assert.Equal(-5f, physics.MotorAcceleration, 1);
    }

    // Órdenes al azar, como las da el teclado: el giro va hacia la orden a 8 por segundo
    private static IEnumerable<RideInput> RandomDrive(int seed, float seconds, float dt)
    {
        var random = new Random(seed);
        float steer = 0f, order = 0f, ratio = 1f, left = 0f, gap = 5f, accel = 0f, surface = 0f, landing = 0f, climb = 0f;
        bool drifting = false, boosting = false, airborne = false;
        int boosts = 0;
        for (float t = 0f; t < seconds; t += dt)
        {
            left -= dt;
            if (left <= 0f)
            {
                left = 0.05f + 1.2f * (float)random.NextDouble();
                order = random.Next(3) - 1;
                ratio = 0.1f + 1.15f * (float)random.NextDouble();
                drifting = random.Next(3) == 0;
                gap = 6f * (float)random.NextDouble();
                accel = random.Next(3) switch { 0 => -46f, 1 => 25f, _ => 0f };
                bool boost = random.Next(4) == 0;
                boosts += boost && !boosting ? 1 : 0;
                boosting = boost;
                airborne = random.Next(4) == 0;
                climb = airborne ? -15f + 30f * (float)random.NextDouble() : 0f;
                surface = airborne ? -14f : -14f + 45f * (float)random.NextDouble();
                landing = random.Next(5) == 0 ? 8f * (float)random.NextDouble() : 0f;
            }
            steer += Math.Clamp(order - steer, -8f * dt, 8f * dt);
            RideInput input = Input(steer, ratio, drifting, gap);
            input.Order = order;
            input.Acceleration = accel;
            input.Boosting = boosting;
            input.BoostStarts = boosts;
            input.SurfaceAcceleration = surface;
            input.Airborne = airborne;
            input.ClimbSpeed = climb;
            input.LandingSpeed = landing;
            landing = 0f;
            yield return input;
        }
    }

    // Pruebas 8 y 9
    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    [InlineData("new")]
    public void RandomDrive_NeverTouchesTheTrack_AndStaysFinite(string ship)
    {
        ShipVisualProfile visual = Visual(ship);
        RideMotion motion = Motion(ship);
        float lowest = float.MaxValue;
        foreach (RideInput input in RandomDrive(8, 60f, Dt60))
        {
            motion.Update(input, RideSettings.Default, Dt60);
            RidePose p = motion.Pose;
            Assert.True(float.IsFinite(p.Lateral + p.Rise + p.Back + p.Roll + p.Pitch + p.Yaw));
            Assert.InRange(p.Pitch * RadToDeg, -12f, 12f);
            Assert.InRange(MathF.Abs(p.Roll) * RadToDeg, 0f, 33f * 1.14f + 0.01f);
            lowest = MathF.Min(lowest, input.Height + p.Rise + HullClearance.LowestPoint(visual.RideExtremes, p.Roll, p.Pitch));
        }
        _output.WriteLine($"{ship}: lowest {lowest:0.00} m");
        Assert.True(lowest >= 0.35f, $"{lowest}");
    }

    // Prueba 10: el giro del juego va siempre a 60 Hz; lo que cambia es cada cuánto se calcula el casco
    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void SameResult_At60_144_And240Fps(string ship)
    {
        RidePose[] At(int fps)
        {
            RideMotion motion = Motion(ship);
            var poses = new List<RidePose>();
            // Tramos de 0,75 s: izquierda, derecha, recta y derrape
            for (int k = 0; k < 8; k++)
            {
                float side = (k % 4) switch { 0 => 1f, 1 => -1f, 2 => 0f, _ => 1f };
                for (int i = 0; i < fps * 3 / 4; i++)
                {
                    RideInput input = Input(side, 0.9f, k % 4 == 3);
                    // Y el peso: freno, gas, boost en un valle y aterrizaje
                    input.Acceleration = (k % 4) switch { 0 => -46f, 1 => 25f, _ => 0f };
                    input.Boosting = k % 4 == 2;
                    input.BoostStarts = (k + 2) / 4;
                    input.SurfaceAcceleration = k % 4 == 2 ? 15f : 0f;
                    input.LandingSpeed = k % 4 == 3 && i == 0 ? 4f : 0f;
                    motion.Update(input, RideSettings.Default, 1f / fps);
                    if ((i + 1) % (fps / 12) == 0)
                        poses.Add(motion.Pose);
                }
            }
            return poses.ToArray();
        }

        RidePose[] a = At(60), b = At(144), c = At(240);
        Assert.Equal(a.Length, b.Length);
        Assert.Equal(a.Length, c.Length);
        for (int i = 0; i < a.Length; i++)
        {
            foreach (RidePose other in new[] { b[i], c[i] })
            {
                Assert.InRange((a[i].Roll - other.Roll) * RadToDeg, -0.5f, 0.5f);
                Assert.InRange((a[i].Yaw - other.Yaw) * RadToDeg, -0.5f, 0.5f);
                Assert.InRange(a[i].Lateral - other.Lateral, -0.02f, 0.02f);
                Assert.InRange(a[i].Rise - other.Rise, -0.02f, 0.02f);
                Assert.InRange((a[i].Pitch - other.Pitch) * RadToDeg, -0.5f, 0.5f);
                Assert.InRange(a[i].Back - other.Back, -0.02f, 0.02f);
            }
        }
    }

    // Prueba 11
    [Fact]
    public void ZeroDelta_ChangesNothing_AndResetStartsFromZero()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f, 1f, true), 1f);
        RidePose before = motion.Pose;
        motion.Update(Input(-1f), RideSettings.Default, 0f);
        Assert.Equal(before, motion.Pose);

        motion.Reset();
        Assert.Equal(default, motion.Pose);
        motion.Update(Input(0f, 0f), RideSettings.Default, Dt60);
        Assert.Equal(0f, motion.Pose.Roll);
        Assert.Equal(0f, motion.Pose.Rise);
    }

    // Cambiar de nave (F10) girando: sigue desde donde estaba
    [Fact]
    public void ChangingShip_DoesNotJump()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f), 2f);
        RidePose before = motion.Pose;
        motion.SetShip(Visual("hammer").Ride, Visual("hammer").RideExtremes);
        Assert.Equal(before, motion.Pose);
        motion.Update(Input(1f), RideSettings.Default, Dt60);
        Assert.InRange((motion.Pose.Roll - before.Roll) * RadToDeg, -5f, 5f);
        Run(motion, Input(1f), 4f);
        Assert.InRange(Roll(motion), 23f, 27f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Boost_AfterReset_OrChangingShip_DoesNotStartAgain(bool reset)
    {
        RideMotion motion = Motion("vector");
        Run(motion, Boost(3), 0.05f);
        if (reset)
            motion.Reset();
        else
            motion.SetShip(Visual("hammer").Ride, Visual("hammer").RideExtremes);
        float lowest = 0f;
        Run(motion, Boost(3, false), 2f, each: () => lowest = MathF.Min(lowest, motion.Pose.Rise));
        if (reset)
            Assert.InRange(lowest, -0.01f, 0f);
        Assert.InRange(motion.Pose.Back, -0.05f, 0.05f);
    }

    // Boost y freno en el mismo paso: no hay tirón
    [Fact]
    public void Boost_BrakedInTheSameStep_DoesNotKick()
    {
        RideMotion motion = Motion("vector");
        float back = 0f;
        Run(motion, Boost(1, false, true), 1f, each: () => back = MathF.Max(back, MathF.Abs(motion.Pose.Back)));
        Assert.InRange(back, 0f, 0.001f);
    }

    // 3.5: subiendo levanta el morro, cayendo lo baja, con tope, y al despegar no salta
    [Fact]
    public void Air_NoseFollowsTheFall()
    {
        float Settle(float climb, float speedRatio = 1f)
        {
            RideMotion motion = Motion("vector");
            RideInput input = Input(0f, speedRatio);
            Run(motion, input, 1f);
            float before = Pitch(motion);
            input.Airborne = true;
            input.SurfaceAcceleration = -14f;
            input.ClimbSpeed = climb;
            Run(motion, input, Dt60);
            Assert.InRange(Pitch(motion) - before, -1.5f, 1.5f);
            Run(motion, input, 4f);
            return Pitch(motion);
        }

        float up = Settle(10f), level = Settle(0f), down = Settle(-10f);
        Assert.True(up > level + 3f);
        Assert.True(down < level - 3f);
        Assert.Equal(Settle(-60f), Settle(-90f), 2);
        Assert.InRange(Settle(-90f), -12f, -8f);
    }

    [Fact]
    public void Landing_DropsTheNose()
    {
        RideMotion motion = Motion("hammer");
        RideInput input = Input(0f);
        input.LandingSpeed = 6f;
        motion.Update(input, Calm, Dt60);
        input.LandingSpeed = 0f;
        float lowest = 0f;
        Run(motion, input, 1f, each: () => lowest = MathF.Min(lowest, Pitch(motion)));
        Assert.InRange(lowest, -11f, -2f);
    }

    // Cada ajuste a 0 quita lo suyo
    [Fact]
    public void SettingsAtZero_RemoveEachEffect()
    {
        RideMotion motion = Motion("vector");
        RideSettings off = RideSettings.Default with { Pitch = 0f, Boost = 0f, Life = 0f, Suspension = 0f };
        RideInput input = Boost(1);
        input.Speed = input.TopSpeed;
        input.SurfaceAcceleration = 20f;
        input.LandingSpeed = 5f;
        Run(motion, input, 0.5f, settings: off);
        input.Boosting = false;
        input.Acceleration = -46f;
        Run(motion, input, 0.5f, settings: off, each: () =>
        {
            Assert.Equal(0f, motion.Pose.Pitch, 4);
            Assert.Equal(0f, motion.Pose.Back, 4);
            Assert.Equal(0f, motion.Pose.Rise, 4);
        });
    }

    // 5.2: lo que graba el fantasma no lleva lo que vibra deprisa
    [Fact]
    public void SteadyRoll_HasNoTremble()
    {
        RideMotion motion = Motion("vector");
        RideInput input = Boost(1);
        input.Speed = input.TopSpeed;
        Run(motion, input, 1f, settings: RideSettings.Default);
        float difference = 0f, step = 0f, last = motion.SteadyRoll;
        Run(motion, input, 1f, settings: RideSettings.Default, each: () =>
        {
            difference = MathF.Max(difference, MathF.Abs(motion.Pose.Roll - motion.SteadyRoll) * RadToDeg);
            step = MathF.Max(step, MathF.Abs(motion.SteadyRoll - last) * RadToDeg);
            last = motion.SteadyRoll;
        });
        Assert.InRange(difference, 0.2f, 0.8f);
        Assert.InRange(step, 0f, 0.2f);
    }

    // Prueba 15: con la cantidad a 0 sale la pose de antes, sin un bit de diferencia
    [Fact]
    public void AmountZero_IsTheOldPose()
    {
        RideMotion motion = Motion("vector");
        Run(motion, Input(1f, 1f, true), 1f);
        var old = new RidePose(0f, 0f, 0f, 0.3217f, 0f, 0f);
        Assert.Equal(old, RidePose.Lerp(old, motion.Pose, 0f));
        Assert.Equal(motion.Pose.Roll, RidePose.Lerp(old, motion.Pose, 1f).Roll, 5);
    }

    // Prueba 16
    [Fact]
    public void AShipWithoutProfile_UsesTheDefaults()
    {
        ShipVisualProfile visual = Visual("new");
        Assert.Equal(RideProfile.Default, visual.Ride);
        Assert.Equal(4, visual.RideExtremes.Length);
        RideMotion motion = Motion("new");
        Run(motion, Input(1f), 4f);
        Assert.InRange(Roll(motion), 23f, 27f);
    }

    // Dos naves no se mueven a la vez en el derrape
    [Fact]
    public void Participants_AreOutOfStep()
    {
        RideMotion a = Motion("vector", 0), b = Motion("vector", 1);
        float difference = 0f;
        for (int i = 0; i < 600; i++)
        {
            a.Update(Input(0f, 1f, true), RideSettings.Default, Dt60);
            b.Update(Input(0f, 1f, true), RideSettings.Default, Dt60);
            difference = MathF.Max(difference, MathF.Abs(Roll(a) - Roll(b)));
        }
        Assert.True(difference > 1f);
    }

    [Fact]
    public void Update_DoesNotAllocate()
    {
        RideMotion motion = Motion("vector");
        RideInput input = Input(1f, 1f, true);
        motion.Update(input, RideSettings.Default, Dt60);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            motion.Update(input, RideSettings.Default, Dt60);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}

// Los puntos guardados son los de los cascos de ahora (3.9). Si falla: python tools/make_hull_extremes.py
public class HullExtremesTests
{
    private const float DegToRad = MathF.PI / 180f;

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void MatchTheHull(string ship)
    {
        Vector3[] points = ship switch
        {
            "vector" => VectorShip.Definition.Visual.Extremes,
            "blade" => BladeShip.Definition.Visual.Extremes,
            _ => HammerShip.Definition.Visual.Extremes
        };
        Assert.InRange(points.Length, 15, 30);
        Vector3[] hull = ReadVertices(Path.Combine(Root(), "assets", "ships", $"hull_{ship}.glb"));
        for (int roll = -60; roll <= 60; roll += 6)
        {
            foreach (int pitch in new[] { -10, -4, 0, 4, 10 })
            {
                Assert.Equal(HullClearance.LowestPoint(hull, roll * DegToRad, pitch * DegToRad),
                    HullClearance.LowestPoint(points, roll * DegToRad, pitch * DegToRad), 0.001f);
            }
        }
    }

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static Vector3[] ReadVertices(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        int length = BitConverter.ToInt32(data, 12);
        int binary = 28 + length;
        using JsonDocument json = JsonDocument.Parse(data.AsMemory(20, length));
        JsonElement gltf = json.RootElement;
        JsonElement nodes = gltf.GetProperty("nodes");
        var vertices = new List<Vector3>();

        void Visit(int index, Matrix4x4 parent)
        {
            JsonElement node = nodes[index];
            Assert.False(node.TryGetProperty("matrix", out _));
            float[] s = Floats(node, "scale", 1f, 1f, 1f), r = Floats(node, "rotation", 0f, 0f, 0f, 1f), t = Floats(node, "translation", 0f, 0f, 0f);
            Matrix4x4 world = Matrix4x4.CreateScale(s[0], s[1], s[2]) * Matrix4x4.CreateFromQuaternion(new Quaternion(r[0], r[1], r[2], r[3]))
                * Matrix4x4.CreateTranslation(t[0], t[1], t[2]) * parent;
            if (node.TryGetProperty("mesh", out JsonElement mesh))
            {
                foreach (JsonElement primitive in gltf.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    JsonElement accessor = gltf.GetProperty("accessors")[primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32()];
                    JsonElement view = gltf.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
                    int start = binary + Int(view, "byteOffset", 0) + Int(accessor, "byteOffset", 0);
                    int stride = Int(view, "byteStride", 12);
                    for (int i = 0; i < accessor.GetProperty("count").GetInt32(); i++)
                    {
                        int at = start + i * stride;
                        vertices.Add(Vector3.Transform(new Vector3(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4),
                            BitConverter.ToSingle(data, at + 8)), world));
                    }
                }
            }
            if (node.TryGetProperty("children", out JsonElement children))
            {
                foreach (JsonElement child in children.EnumerateArray())
                    Visit(child.GetInt32(), world);
            }
        }

        foreach (JsonElement root in gltf.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray())
            Visit(root.GetInt32(), Matrix4x4.Identity);
        return vertices.Distinct().ToArray();
    }

    private static int Int(JsonElement e, string name, int missing) => e.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : missing;

    private static float[] Floats(JsonElement e, string name, params float[] missing) =>
        e.TryGetProperty(name, out JsonElement v) ? v.EnumerateArray().Select(x => x.GetSingle()).ToArray() : missing;
}
