using System;
using System.Linq;
using System.Numerics;
using Vectory.Autopilot;
using Vectory.Circuit;
using Vectory.Game;
using Vectory.Rivals;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.RivalsTests;

// Los rivales tras un golpe (spec docs/naves-12-choques.md, 11): se dan la vuelta y esquivan a las paradas o hacia atrás
public class RivalCrashTests
{
    private const float Dt = 1f / 60f;
    private const float Deg = MathF.PI / 180f;

    private static readonly Lazy<(RivalRaceContext Context, PilotCache Cache)> Circuit = new(() =>
    {
        TrackFile file = TrackFile.Load("circuit_01");
        TrackFrame frame = file.Frame();
        var context = new RivalRaceContext
        {
            Frame = frame,
            TrackWidth = file.TrackWidth,
            BarrierOffset = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap),
            LapLength = frame.LapLength,
            CheckpointIndices = CenterlineBuilder.CheckpointIndices(frame.Plan, file.CheckpointCount),
        };
        return (context, new PilotCache(frame, file.TrackWidth, context.Physics, AutopilotSettings.Default));
    });

    private static RivalCar Car(string shipId) => new(new RivalEntry("r", 1, 1, shipId, 0, HullPaints.ChoiceAt(HullStyle.Racing, 0), PilotCatalog.All[0]),
        ShipDefinitions.Find(shipId), Circuit.Value.Cache, Circuit.Value.Context);

    // 20. A 180°, a 90° y contra el muro, parado y en marcha: va hacia delante en menos de 8 s
    [Theory]
    [InlineData(ShipCatalog.Ship01)]
    [InlineData(ShipCatalog.Ship02)]
    [InlineData(ShipCatalog.Ship03)]
    public void A_rival_facing_any_way_drives_forward_again(string shipId)
    {
        RivalRaceContext context = Circuit.Value.Context;
        for (int point = 0; point < 9; point++)
            foreach (float side in new[] { 1f, -1f })
                foreach (float angle in new[] { 90f, 135f, 180f })
                    foreach (bool wall in new[] { false, true })
                        foreach (float speed in new[] { 0f, 40f })
                        {
                            RivalCar car = Car(shipId);
                            for (int i = 0; i < 90; i++)
                                Step(car);
                            FramePoint f = context.Frame.At(context.LapLength * point / 9f);
                            Vector3 wanted = f.PointAt(side * (wall ? context.BarrierOffset - 3.5f : 3f), 0f);
                            car.MoveBy(new Vector2(wanted.X - car.Position.X, wanted.Z - car.Position.Z));
                            Vector2 forward = Tangent(f) * MathF.Cos(angle * Deg) + Right(f) * (side * MathF.Sin(angle * Deg));
                            car.Dynamics.Reset(MathF.Atan2(-forward.X, -forward.Y), speed);

                            int steps = 0, good = 0;
                            for (; steps < 60 * 12 && good < 30; steps++)
                            {
                                Step(car);
                                Vector2 along = Tangent(car.Physics.Surface.Frame);
                                good = Vector2.Dot(car.Dynamics.Forward, along) > 0.7f && Vector2.Dot(car.Dynamics.Velocity, along) > 10f ? good + 1 : 0;
                            }
                            Assert.True((steps - good) * Dt < 8f, $"{shipId}: point {point}, side {side}, {angle} deg, wall {wall}, {speed} m/s: {(steps - good) * Dt:0.0} s");
                        }
    }

    // Conduciendo solo, sin tocar nada, nunca se da la vuelta y las órdenes son las mismas que sin saber hacerlo
    [Fact]
    public void Driving_normally_it_never_turns_around()
    {
        RivalCar on = Car(ShipCatalog.Ship01), off = Car(ShipCatalog.Ship01);
        off.Physics.UseCrash = false;
        int touched = -1;
        for (int i = 0; i < 60 * 60 && touched < 0; i++)
        {
            Step(on);
            Step(off);
            if (on.LastTouch.Contact)
                touched = i;
            else
            {
                Assert.False(on.Driver.Pilot.TurningAround);
                Assert.Equal(off.LastInput, on.LastInput);
                Assert.Equal(off.Position, on.Position);
            }
        }
        Assert.True(touched < 0 || touched > 600);
    }

    // El lado: el más corto y mantenido hasta tenerlo delante; justo detrás, hacia el centro de la pista. Despacio
    [Fact]
    public void It_turns_to_the_shortest_side_and_keeps_it()
    {
        var recovery = new SpinRecovery();
        Assert.False(recovery.Update(74f * Deg, 1));
        Assert.True(recovery.Update(-100f * Deg, 1));
        Assert.True(recovery.Drive(0f).SteerRight);
        Assert.True(recovery.Update(170f * Deg, 1));   // se pasa por detrás: sigue por el mismo lado
        Assert.True(recovery.Drive(0f).SteerRight);
        Assert.False(recovery.Update(-74f * Deg, 1));
        Assert.True(recovery.Update(-178f * Deg, 1));
        Assert.True(recovery.Drive(0f).SteerLeft);

        Assert.True(recovery.Drive(36f / 3.6f).Accelerate);
        Assert.False(recovery.Drive(36f / 3.6f).Brake);
        Assert.False(recovery.Drive(59f / 3.6f).Accelerate);
        Assert.True(recovery.Drive(61f / 3.6f).Brake);
    }

    // Una nave parada o que va hacia atrás: se aparta y no se queda detrás, tampoco si no hay hueco
    [Theory]
    [InlineData(0f, false)]
    [InlineData(-20f, false)]
    [InlineData(0f, true)]
    [InlineData(-20f, true)]
    public void It_dodges_a_ship_that_is_stopped_or_going_backwards(float speed, bool blocked)
    {
        PilotData pilot = Circuit.Value.Cache.Get(VectorShip.Definition);
        RivalRaceContext context = Circuit.Value.Context;
        ShipVisualProfile v = VectorShip.Definition.Visual;
        const float At = 200f;
        TrafficShip Ship(int id, float ahead, float lateral, float s) => new(id, At + ahead, pilot.Line.LateralAt(At + ahead) + lateral, s,
            v.CollisionHalfWidth, v.CollisionFront, v.CollisionBack, false, Stray: id > 0 && s == 0f);
        ClearLine NewLine(bool dodge)
        {
            var line = new ClearLine(pilot.Line, pilot.Table, context.LapLength, context.BarrierOffset, 40f)
            {
                Duel = new DuelTraits(0.6f, 0.5f, 0.5f),
                DodgeStopped = dodge
            };
            for (int i = 0; i < 6 * 60; i++)
                line.Update(Ship(0, 0f, 0f, 60f), Array.Empty<TrafficShip>(), Dt);
            return line;
        }

        TrafficShip[] others = blocked
            ? Enumerable.Range(0, 9).Select(i => Ship(i + 1, 60f, -20f + i * 5f, speed)).ToArray()
            : new[] { Ship(1, 60f, 0f, speed) };
        ClearLine line = NewLine(true);
        for (int i = 0; i < 30; i++)
        {
            line.Update(Ship(0, 0f, 0f, 60f), others, Dt, new TrackAhead(true, true, 400f, 1, 0));
            Assert.True(line.State is LineState.PassLeft or LineState.PassRight, $"{line.State}");
            Assert.True(line.SpeedCap >= 3f);
        }
        if (blocked)
        {
            line = NewLine(false);
            line.Update(Ship(0, 0f, 0f, 60f), others, Dt);
            Assert.Equal(LineState.Follow, line.State);
        }

        // La que se para sin que le hayan dado ningún golpe: lo mismo que antes de la spec
        if (speed == 0f)
        {
            for (int i = 0; i < others.Length; i++)
                others[i] = others[i] with { Stray = false };
            ClearLine now = NewLine(true), before = NewLine(false);
            for (int i = 0; i < 120; i++)
            {
                now.Update(Ship(0, 0f, 0f, 60f), others, Dt, new TrackAhead(true, true, 400f, 1, 0));
                before.Update(Ship(0, 0f, 0f, 60f), others, Dt, new TrackAhead(true, true, 400f, 1, 0));
                Assert.Equal(before.State, now.State);
                Assert.Equal(before.SpeedCap, now.SpeedCap);
                Assert.Equal(before.Offset, now.Offset);
            }
        }
    }

    private static CrashImpulse Tail(float side, float kmh) =>
        new(new Vector2(-side * 2f, -3f), new Vector2(side * kmh / 3.6f * 0.75f, 0f), kmh / 3.6f, ImpactLevel.Strong, 0f);

    // 20. Viniendo de un trompo de verdad, en marcha y por la pista: en él lo suelta todo y va hacia delante en menos de 8 s
    [Theory]
    [InlineData(ShipCatalog.Ship01)]
    [InlineData(ShipCatalog.Ship02)]
    [InlineData(ShipCatalog.Ship03)]
    public void A_rival_drives_forward_again_after_a_spin(string shipId)
    {
        foreach (float kmh in new[] { 90f, 120f, 150f, 180f, CrashSettings.DefaultWreckSpeed - 1f })
            foreach (float side in new[] { 1f, -1f })
            {
                RivalCar car = Car(shipId);
                int steps = 0;
                for (int spin = 0; spin < 8; spin++)
                {
                    for (int i = 0; i < 500; i++)
                        Step(car);
                    int before = car.Physics.Spin.Spins, boosts = car.Driver.Boosts;
                    car.Physics.Hit(Tail(side, kmh));
                    steps = 0;
                    int good = 0;
                    for (; steps < 60 * 12 && good < 30; steps++)
                    {
                        Step(car);
                        if (car.Physics.Spin.Spinning)
                        {
                            Assert.Equal(default, car.LastInput);
                            Assert.Equal(boosts, car.Driver.Boosts);
                            Assert.False(car.Driver.Pilot.TurningAround || car.Driver.ClearLine.IsAttacking || car.Driver.ErrorActive);
                        }
                        Vector2 along = Tangent(car.Physics.Surface.Frame);
                        good = !car.Physics.Spin.Spinning && Vector2.Dot(car.Dynamics.Forward, along) > 0.7f && Vector2.Dot(car.Dynamics.Velocity, along) > 10f ? good + 1 : 0;
                    }
                    Assert.True(car.Physics.Spin.Spins > before);
                    Assert.True((steps - good) * Dt < 8f, $"{shipId}: {kmh} km/h, side {side}, spin {spin}: {(steps - good) * Dt:0.0} s");
                }
            }
    }

    // Ídem tras un siniestro, por todo el circuito: lo suelta todo hasta que acaba, no se recoloca y vuelve en menos de 8 s
    [Theory]
    [InlineData(ShipCatalog.Ship01)]
    [InlineData(ShipCatalog.Ship02)]
    [InlineData(ShipCatalog.Ship03)]
    public void A_rival_drives_forward_again_after_a_wreck(string shipId)
    {
        foreach (float side in new[] { 1f, -1f })
        {
            RivalCar car = Car(shipId);
            for (int wreck = 0; wreck < 12; wreck++)
            {
                for (int i = 0; i < 430; i++)
                    Step(car);
                WreckState state = car.Physics.Spin.Wreck;
                int before = state.Count, falls = 0, steps = 0, good = 0;
                car.Physics.Hit(Tail(side, 250f));
                for (; steps < 60 * 12 && good < 30; steps++)
                {
                    Vector3 from = car.Position;
                    Step(car);
                    falls += car.Physics.Vertical.Crashed ? 1 : 0;
                    Assert.True(Vector3.Distance(from, car.Position) < 3f);
                    if (state.Active)
                    {
                        Assert.Equal(default, car.LastInput);
                        Assert.False(car.Driver.Pilot.TurningAround || car.Driver.ClearLine.IsAttacking || car.Driver.ErrorActive);
                    }
                    Vector2 along = Tangent(car.Physics.Surface.Frame);
                    good = !car.Physics.Spin.Spinning && Vector2.Dot(car.Dynamics.Forward, along) > 0.7f && Vector2.Dot(car.Dynamics.Velocity, along) > 10f ? good + 1 : 0;
                }
                Assert.Equal((before + 1, 2), (state.Count, falls));
                Assert.True((steps - good) * Dt < 8f, $"{shipId}: side {side}, wreck {wreck}: {(steps - good) * Dt:0.0} s");
            }
        }
    }

    // 17. El rival se lleva por su siniestro contra el muro 6 puntos, y no los 6 más los del fuerte
    [Fact]
    public void A_wreck_against_the_wall_costs_a_rival_6_points()
    {
        foreach (float kmh in new[] { CrashSettings.DefaultWreckSpeed - 30f, CrashSettings.DefaultWreckSpeed + 30f })
        {
            RivalCar car = Car(ShipCatalog.Ship01);
            for (int i = 0; i < 90; i++)
                Step(car);
            FramePoint f = car.Physics.Surface.Frame;
            car.MoveBy(Right(f) * (Circuit.Value.Context.BarrierOffset - 6f - car.Physics.Surface.Lateral));
            int before = car.Damage.Points;
            for (int i = 0; i < 30 && !(car.LastTouch.IsNewImpact && car.LastTouch.Level == ImpactLevel.Strong); i++)
            {
                car.Dynamics.SetVelocity(Right(f) * (kmh / 3.6f));
                Step(car);
            }
            Assert.Equal((ImpactLevel.Strong, kmh >= CrashSettings.DefaultWreckSpeed), (car.LastTouch.Level, car.LastTouch.IsWreck));
            Assert.Equal(kmh >= CrashSettings.DefaultWreckSpeed ? 6 : 3, car.Damage.Points - before);
        }
    }

    // Una nave en trompo, aunque aún vaya más rápida que él: la esquiva, sin seguirla, atacarla, ni defenderse de ella
    [Theory]
    [InlineData(75f)]
    [InlineData(55f)]
    [InlineData(20f)]
    [InlineData(-10f)]
    public void It_dodges_a_ship_in_a_spin(float speed)
    {
        PilotData pilot = Circuit.Value.Cache.Get(VectorShip.Definition);
        RivalRaceContext context = Circuit.Value.Context;
        ShipVisualProfile v = VectorShip.Definition.Visual;
        const float At = 200f;
        TrafficShip Ship(int id, float ahead, float s, bool spinning) => new(id, At + ahead, pilot.Line.LateralAt(At + ahead), s,
            v.CollisionHalfWidth, v.CollisionFront, v.CollisionBack, false, Stray: spinning, Spinning: spinning);
        var straight = new TrackAhead(true, true, 400f, 1, 0);
        ClearLine NewLine(bool dodge = true) => new(pilot.Line, pilot.Table, context.LapLength, context.BarrierOffset, 40f)
        {
            Duel = new DuelTraits(1f, 1f, 0.5f),
            DodgeStopped = dodge
        };

        ClearLine line = NewLine();
        line.Update(Ship(0, 0f, 60f, false), Array.Empty<TrafficShip>(), Dt, straight);
        TrafficShip[] ahead = { Ship(1, 40f, speed, true) };
        for (int i = 0; i < 30; i++)
        {
            line.Update(Ship(0, 0f, 60f, false), ahead, Dt, straight);
            Assert.Equal(1, line.Blocker);
            Assert.True(line.State is LineState.PassLeft or LineState.PassRight, $"{line.State}");
            Assert.Equal(-1, line.AttackTarget);
        }
        Assert.True(MathF.Abs(line.Offset) > 1f);

        // Sin CRASH, o girada sin trompo, a una más rápida ni la mira
        if (speed > 61f)
        {
            line = NewLine(dodge: false);
            line.Update(Ship(0, 0f, 60f, false), ahead, Dt, straight);
            Assert.Equal(-1, line.Blocker);
        }

        // Detrás de él: no defiende
        line = NewLine();
        for (int i = 0; i < 30; i++)
            line.Update(Ship(0, 0f, 60f, false), new[] { Ship(1, -15f, 70f, true) }, Dt, straight);
        Assert.Equal(LineState.Clear, line.State);
        Assert.Equal(float.PositiveInfinity, line.BehindGap);
    }

    // Empieza un trompo a la que estaba atacando: deja el ataque
    [Fact]
    public void It_stops_attacking_a_ship_that_starts_to_spin()
    {
        PilotData pilot = Circuit.Value.Cache.Get(VectorShip.Definition);
        ShipVisualProfile v = VectorShip.Definition.Visual;
        TrafficShip Ship(int id, float at, float lateral, float s, bool spinning = false) => new(id, at, lateral, s,
            v.CollisionHalfWidth, v.CollisionFront, v.CollisionBack, false, Stray: spinning, Spinning: spinning);
        var line = new ClearLine(pilot.Line, pilot.Table, Circuit.Value.Context.LapLength, Circuit.Value.Context.BarrierOffset, 40f)
        {
            Duel = new DuelTraits(1f, 0f, 0.5f)
        };
        float lane = pilot.Line.LateralAt(200f);
        // En la recta, a la distancia de la frenada en que sale del rebufo
        for (int i = 0; i < 30 && line.AttackTarget < 0; i++)
            line.Update(Ship(0, 200f, lane, 61f), new[] { Ship(1, 215f, lane, 60f) }, Dt, new TrackAhead(true, true, i < 5 ? 400f : 200f, 1, 0));
        Assert.Equal(1, line.AttackTarget);
        line.Update(Ship(0, 200f, lane, 61f), new[] { Ship(1, 215f, lane, 60f, true) }, Dt, new TrackAhead(true, true, 200f, 1, 0));
        Assert.Equal(-1, line.AttackTarget);
        Assert.False(line.IsAttacking || line.LateBraking);
    }

    // La que esquivaba deja el trompo y sigue más rápida que él: la suelta, vuelve a la trazada y sin tope
    [Fact]
    public void It_goes_back_to_normal_when_the_spin_it_dodged_ends()
    {
        PilotData pilot = Circuit.Value.Cache.Get(VectorShip.Definition);
        ShipVisualProfile v = VectorShip.Definition.Visual;
        TrafficShip Ship(int id, float at, float s, bool spinning = false) => new(id, at, pilot.Line.LateralAt(at), s,
            v.CollisionHalfWidth, v.CollisionFront, v.CollisionBack, false, Stray: spinning, Spinning: spinning);
        var line = new ClearLine(pilot.Line, pilot.Table, Circuit.Value.Context.LapLength, Circuit.Value.Context.BarrierOffset, 40f)
        {
            Duel = new DuelTraits(1f, 1f, 0.5f)
        };
        var straight = new TrackAhead(true, true, 400f, 1, 0);
        line.Update(Ship(0, 200f, 60f), Array.Empty<TrafficShip>(), Dt, straight);
        for (int i = 0; i < 40; i++)
            line.Update(Ship(0, 200f, 60f), new[] { Ship(1, 240f, 75f, true) }, Dt, straight);
        Assert.True(line.State is LineState.PassLeft or LineState.PassRight);

        for (int i = 0; i < 180; i++)
            line.Update(Ship(0, 200f, 60f), new[] { Ship(1, 240f, 75f) }, Dt, straight);
        Assert.Equal(-1, line.Blocker);
        Assert.Equal(LineState.Clear, line.State);
        Assert.False(line.GoingAround || line.IsAttacking || line.LateBraking);
        Assert.Equal(float.PositiveInfinity, line.SpeedCap);
    }

    private static void Step(RivalCar car)
    {
        car.Move(true);
        car.AfterContacts(false);
    }

    private static Vector2 Tangent(in FramePoint f) => Vector2.Normalize(new Vector2(f.PlanTangent.X, f.PlanTangent.Z));
    private static Vector2 Right(in FramePoint f) => Vector2.Normalize(new Vector2(f.PlanRight.X, f.PlanRight.Z));
}
