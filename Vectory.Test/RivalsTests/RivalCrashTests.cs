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

    private static void Step(RivalCar car)
    {
        car.Move(true);
        car.AfterContacts(false);
    }

    private static Vector2 Tangent(in FramePoint f) => Vector2.Normalize(new Vector2(f.PlanTangent.X, f.PlanTangent.Z));
    private static Vector2 Right(in FramePoint f) => Vector2.Normalize(new Vector2(f.PlanRight.X, f.PlanRight.Z));
}
