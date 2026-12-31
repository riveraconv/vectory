using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Vectory.Autopilot;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Game;
using Vectory.Rivals;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Vectory.Test.ShipTests;
using Xunit;

namespace Vectory.Test.RivalsTests;

// Los rivales también se destruyen (spec docs/naves-13-destruccion.md, 17)
public class RivalDestructionTests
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

    private static RivalCar Car(string ship = ShipCatalog.Ship01, int number = 1, bool prepared = true)
    {
        RivalRaceContext context = Circuit.Value.Context;
        var car = new RivalCar(new RivalEntry($"r{number}", number, number, ship, 0, HullPaints.ChoiceAt(HullStyle.Racing, 0), PilotCatalog.All[0]),
            ShipDefinitions.Find(ship), Circuit.Value.Cache, context);
        if (prepared)
            car.PrepareDestruction(new DestroyedTrack(context.Frame, context.BarrierOffset), DestroyedBodyTests.PointsOf(ship));
        return car;
    }

    private static void Run(RivalCar car, float seconds)
    {
        for (int i = 0; i < (int)MathF.Round(seconds / Dt); i++)
            car.Step(true);
    }

    private static RivalCar Severe(float seconds, string ship = ShipCatalog.Ship01, int number = 1, bool prepared = true)
    {
        RivalCar car = Car(ship, number, prepared);
        Run(car, 1f);
        car.Damage.AddPoints(DamageSettings.Default.Level3Points);
        Run(car, seconds);
        Assert.Equal(3, car.Damage.Level);
        return car;
    }

    // Contra el muro de la derecha, a 45 grados
    private static void Crash(RivalCar car)
    {
        RivalRaceContext context = Circuit.Value.Context;
        FramePoint f = context.Frame.At(200f);
        Vector3 to = f.PointAt(context.BarrierOffset - 5f, 0f);
        car.MoveBy(new Vector2(to.X - car.Position.X, to.Z - car.Position.Z));
        Vector2 forward = Vector2.Normalize(new Vector2(f.PlanTangent.X + f.PlanRight.X, f.PlanTangent.Z + f.PlanRight.Z));
        car.Dynamics.Reset(MathF.Atan2(-forward.X, -forward.Y), 60f);
        for (int i = 0; i < 30 && !car.LastTouch.IsNewImpact && !car.Destroyed; i++)
            car.Step(true);
    }

    [Theory]
    [InlineData(ShipCatalog.Ship01)]
    [InlineData(ShipCatalog.Ship02)]
    [InlineData(ShipCatalog.Ship03)]
    public void A_strong_wall_hit_after_one_second_at_level_three_destroys_a_rival(string ship)
    {
        RivalCar car = Severe(1.1f, ship);
        int points = car.Damage.Points, times = 0;
        car.HasBeenDestroyed += _ => times++;
        Crash(car);
        Assert.True(car.Destroyed);
        Assert.Equal(1, times);
        Assert.Equal(points, car.Damage.Points);
        Assert.Equal(RivalPhase.Destroyed, car.Phase);
        Assert.False(car.Physics.Spin.Spinning || car.Physics.Spin.Wreck.Active);

        // La caída: acaba parada, dentro de la pista, sin pilotar, sin atascarse y sin vueltas
        double time = car.Tracker.TotalTime;
        Run(car, 10f);
        Assert.True(car.Wreckage.Stopped);
        Assert.InRange(MathF.Abs(car.Physics.Surface.Lateral), 0f, Circuit.Value.Context.BarrierOffset);
        Assert.Equal(default, car.LastInput);
        Assert.Equal(0f, car.Stuck.Current);
        Assert.Equal(time, car.Tracker.TotalTime);
        Assert.Equal(1, times);
        Vector3 at = car.Position;
        Run(car, 5f);
        Assert.Equal(at, car.Position);
    }

    [Fact]
    public void Less_time_a_lower_level_or_no_preparation_do_not_destroy_it()
    {
        RivalCar early = Severe(0.3f);
        Crash(early);
        Assert.True(early.LastTouch.IsNewImpact);
        Assert.False(early.Destroyed);

        RivalCar healthy = Car();
        Run(healthy, 2f);
        Crash(healthy);
        Assert.False(healthy.Destroyed);
        Assert.True(healthy.Damage.Points > 0);

        RivalCar plain = Severe(2f, prepared: false);
        Crash(plain);
        Assert.False(plain.Destroyed);
        Assert.False(plain.ForceDestruction());
    }

    [Fact]
    public void Never_on_the_grid_or_after_the_finish()
    {
        RivalCar waiting = Car();
        waiting.Damage.AddPoints(20);
        for (int i = 0; i < 120; i++)
            waiting.Step(false);
        waiting.OnShipImpact(ContactRole.Mutual, ImpactLevel.Strong, 2);
        Assert.False(waiting.Destroyed || waiting.ForceDestruction());

        RivalCar done = Severe(2f);
        while (done.Tracker.State == RaceState.Running)
        {
            for (int i = 0; i < Circuit.Value.Context.CheckpointIndices.Count; i++)
                done.Tracker.CheckpointCrossed(i);
            done.Tracker.FinishLineCrossed();
        }
        done.OnShipImpact(ContactRole.Mutual, ImpactLevel.Strong, 2);
        Assert.False(done.Destroyed || done.ForceDestruction());
        Assert.Equal(RivalPhase.Finished, done.Phase);
    }

    [Fact]
    public void Two_ships_at_level_three_fall_together_and_only_the_severe_one_if_not()
    {
        foreach (ContactRole role in Enum.GetValues<ContactRole>())
        {
            RivalCar a = Severe(1.5f), b = Severe(1.5f, ShipCatalog.Ship03, 2), healthy = Car(ShipCatalog.Ship02, 3);
            Run(healthy, 2f);
            a.OnShipImpact(role, ImpactLevel.Medium, 1);
            Assert.False(a.Destroyed);
            foreach (RivalCar car in new[] { a, b, healthy })
                car.OnShipImpact(role, ImpactLevel.Strong, 2);
            Assert.True(a.Destroyed && b.Destroyed);
            Assert.False(healthy.Destroyed);
        }
    }

    [Fact]
    public void The_remains_do_not_collide_or_give_slipstream_or_block_anyone()
    {
        RivalCar wreck = Severe(1.5f), other = Car(ShipCatalog.Ship02, 2);
        Run(other, 3f);
        Assert.True(wreck.ForceDestruction());
        Assert.False(wreck.ForceDestruction());
        Assert.False(wreck.CanCollide);
        TrafficShip seen = RivalCar.TrafficOf(wreck);
        Assert.True(seen.Passable);

        // Encima de ella, y con ella justo delante y rápida
        other.MoveBy(new Vector2(wreck.Position.X - other.Position.X, wreck.Position.Z - other.Position.Z));
        var solver = new ShipContactSolver();
        solver.Solve(new IContactShip[] { wreck, other }, Dt);
        Assert.Empty(solver.Events);
        TrafficShip self = RivalCar.TrafficOf(other) with { Speed = 80f };
        TrafficShip ahead = seen with { Distance = self.Distance + 15f, Lateral = self.Lateral, Speed = 80f };
        var air = new[] { false, false };
        Assert.Equal(0f, Slipstream.Target(self, false, new[] { self, ahead }, air, SlipstreamSettings.Default, Circuit.Value.Context.LapLength, out _));
        Assert.True(Slipstream.Target(self, false, new[] { self, ahead with { Passable = false } }, air, SlipstreamSettings.Default,
            Circuit.Value.Context.LapLength, out _) > 0f);
    }

    [Fact]
    public void The_fall_starts_where_the_ship_is_drawn()
    {
        RivalCar car = Severe(1.5f);
        var drawn = new DrawnPose(car.Position + new Vector3(0f, 0.3f, 0f), Quaternion.CreateFromYawPitchRoll(car.Dynamics.Yaw, 0.05f, 0.2f));
        car.Drawn = () => drawn;
        car.ForceDestruction();
        Assert.Equal(drawn.Position, car.Wreckage.Position);
        Assert.True(MathF.Abs(Quaternion.Dot(drawn.Rotation, car.Wreckage.Rotation)) > 0.9999f);
    }

    [Fact]
    public void A_step_does_not_allocate()
    {
        long Fall()
        {
            RivalCar car = Severe(1.5f);
            car.ForceDestruction();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Run(car, 10f);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Fall();
        Assert.Equal(0, Fall());
    }

    // ---------------------------------------------------------------
    // Clasificación (17.4)
    // ---------------------------------------------------------------

    private static readonly float[] Checkpoints = { 250f, 500f, 750f };

    private static StandingsShip At(int id, float s, double time, bool destroyed = false, bool finished = false) =>
        new(id, id + 1, finished ? 3 : 2, 2, s, !destroyed && !finished, finished, time, 40, 40, $"R{id}", "VECTOR", destroyed);

    private static RaceStandings Standings() => new(Checkpoints, 1000f, 0, TimeMarks.DefaultStep, 3);

    [Fact]
    public void The_destroyed_go_behind_everyone_the_last_to_fall_first()
    {
        RaceStandings standings = Standings();
        standings.Update(new[] { At(0, 510f, 60), At(1, 740f, 60), At(2, 700f, 60), At(3, 505f, 60) });
        Assert.Equal(new[] { 1, 2, 0, 3 }, standings.Order);
        standings.Update(new[] { At(0, 520f, 61), At(1, 742f, 61, true), At(2, 710f, 61), At(3, 515f, 61) });
        Assert.Equal(new[] { 2, 0, 3, 1 }, standings.Order);
        Assert.Equal(StandingsFormat.OutText, StandingsFormat.Interval(standings.IntervalOf(1)));
        // Cae otro, por detrás en la pista pero más tarde; el primero ya no se mueve aunque ruede
        standings.Update(new[] { At(0, 530f, 62), At(1, 749f, 61, true), At(2, 720f, 62), At(3, 516f, 62, true) });
        Assert.Equal(new[] { 2, 0, 3, 1 }, standings.Order);
        Assert.Equal("OUT", StandingsFormat.Interval(standings.IntervalOf(3)));
        Assert.NotEqual("OUT", StandingsFormat.Interval(standings.IntervalOf(2)));
    }

    [Fact]
    public void The_final_table_has_them_out_and_your_position_never_changes()
    {
        RaceStandings standings = Standings();
        standings.Update(new[] { At(0, 740f, 100), At(1, 700f, 100), At(2, 600f, 100), At(3, 550f, 100), At(4, 745f, 100) });
        standings.Update(new[] { At(0, 740f, 101), At(1, 710f, 101), At(2, 610f, 101), At(3, 560f, 101), At(4, 745f, 101, true) });
        standings.Update(new[] { At(0, 2f, 120, finished: true), At(1, 720f, 120), At(2, 620f, 120), At(3, 570f, 120), At(4, 745f, 101, true) });
        RaceClassification final = standings.Final;
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, final.Rows.Select(r => r.Id));
        Assert.True(final.Rows[4].IsOut);
        Assert.False(final.Rows[4].IsEstimated);
        Assert.Equal(3, final.EstimatedCount);

        // Cae después de tu llegada: OUT, al final, delante del que cayó antes
        int changes = 0;
        standings.FinalChanged += (_, _) => changes++;
        var after = new[] { At(0, 2f, 120, finished: true), At(1, 725f, 121, true), At(2, 630f, 121), At(3, 580f, 121), At(4, 745f, 101, true) };
        standings.Update(after);
        standings.Update(after);
        Assert.Equal(1, changes);
        Assert.Equal(new[] { 0, 2, 3, 1, 4 }, final.Rows.Select(r => r.Id));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, final.Rows.Select(r => r.Position));
        Assert.Equal(new[] { 0, 2, 3, 1, 4 }, standings.Order);
        Assert.Equal(1, final.PositionOf(0));
        Assert.Equal(2, final.EstimatedCount);

        // Y llega otro: delante de los que siguen, que siguen delante de los destruidos
        standings.Update(new[] { At(0, 2f, 120, finished: true), At(1, 725f, 121, true), At(2, 640f, 130), At(3, 2f, 130, finished: true), At(4, 745f, 101, true) });
        Assert.Equal(new[] { 0, 3, 2, 1, 4 }, final.Rows.Select(r => r.Id));
        Assert.Equal(1, final.EstimatedCount);
    }
}
