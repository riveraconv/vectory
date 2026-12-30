using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Vectory.Autopilot;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Rivals;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.RivalsTests;

// Sin recolocación, una nave parada en la pista no puede dejar a los rivales esperando detrás para siempre
// (spec docs/naves-9-colision.md, 9, y prueba a mano 10): la rodean despacio (ClearLine.Around)
public class RivalAroundTests
{
    private const float Dt = 1f / 60f;
    private const float At = 200f;

    private static readonly Lazy<(TrackFrame Frame, float Barrier, PilotData Pilot)> Oval = new(() =>
    {
        TrackFile file = TrackFile.Load("test_oval");
        TrackFrame frame = file.Frame();
        var cache = new PilotCache(frame, file.TrackWidth, ShipPhysicsSettings.Default, AutopilotSettings.Default);
        return (frame, BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap), cache.Get(VectorShip.Definition));
    });

    private static ClearLine NewLine() => new(Oval.Value.Pilot.Line, Oval.Value.Pilot.Table, Oval.Value.Frame.LapLength,
        Oval.Value.Barrier, VectorShip.Definition.Technical.BrakeDeceleration * 0.9f);

    private static TrafficShip Ship(int id, float distance, float lateral, float speed)
    {
        ShipVisualProfile v = VectorShip.Definition.Visual;
        return new TrafficShip(id, distance, Oval.Value.Pilot.Line.LateralAt(distance) + lateral, speed,
            v.CollisionHalfWidth, v.CollisionFront, v.CollisionBack, false);
    }

    private static void Run(ClearLine line, TrafficShip self, TrafficShip[] others, float seconds)
    {
        for (int i = 0; i < (int)MathF.Round(seconds / Dt); i++)
            line.Update(self, others, Dt);
    }

    [Fact]
    public void Stopped_behind_a_stopped_ship_it_goes_around_after_a_second()
    {
        ClearLine line = NewLine();
        // La parada delante y otra a cada lado: la de la izquierda no le deja salir por ahí
        TrafficShip[] others = { Ship(1, At + 12f, 0f, 0f), Ship(2, At, -6f, 0f), Ship(3, At + 14f, -7f, 0f) };
        TrafficShip self = Ship(0, At, 0f, 0f);
        Run(line, self, others, 0.8f);
        Assert.False(line.GoingAround);
        Run(line, self, others, 0.4f);
        Assert.True(line.GoingAround);
        Assert.Equal(LineState.PassRight, line.State);
        Assert.True(line.Offset > 0f);
        Assert.InRange(line.SpeedCap, 4f, 10f);
    }

    [Fact]
    public void With_every_lane_taken_it_still_moves()
    {
        ClearLine line = NewLine();
        var others = new List<TrafficShip>();
        for (int i = 0; i < 9; i++)
            others.Add(Ship(i + 1, At + 10f, -20f + i * 5f, 0f));
        Run(line, Ship(0, At, 0f, 0f), others.ToArray(), 1.5f);
        Assert.True(line.GoingAround);
        Assert.True(line.SpeedCap >= 4f);
    }

    [Fact]
    public void It_ends_when_the_way_is_clear_and_never_starts_in_the_race()
    {
        ClearLine line = NewLine();
        TrafficShip[] others = { Ship(1, At + 12f, 0f, 0f) };
        Run(line, Ship(0, At, 0f, 0f), others, 1.5f);
        Assert.True(line.GoingAround);
        Run(line, Ship(0, At + 40f, 0f, 8f), others, Dt);
        Assert.False(line.GoingAround);

        // Las dos despacio, pero en marcha
        line = NewLine();
        Run(line, Ship(0, At, 0f, 20f), new[] { Ship(1, At + 15f, 0f, 18f) }, 5f);
        Assert.False(line.GoingAround);
    }

    // Una nave parada en mitad de la pista: sin rodearla, en las dos primeras no acababan todos los rivales
    [Theory]
    [InlineData(1000, 300f)]
    [InlineData(1002, 700f)]
    [InlineData(1006, 50f)]
    public void With_a_ship_stopped_on_the_track_every_rival_finishes(int seed, float distance)
    {
        TrackFile file = TrackFile.Load("circuit_01");
        TrackFrame frame = file.Frame();
        float barrier = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap);
        var context = new RivalRaceContext
        {
            Frame = frame,
            TrackWidth = file.TrackWidth,
            BarrierOffset = barrier,
            LapLength = frame.LapLength,
            CheckpointIndices = CenterlineBuilder.CheckpointIndices(frame.Plan, file.CheckpointCount),
        };
        var cache = new PilotCache(frame, file.TrackWidth, context.Physics, AutopilotSettings.Default);
        var random = new Random(seed);
        int[] order = Enumerable.Range(1, 8).OrderBy(_ => random.Next()).ToArray();
        List<RivalCar> cars = RivalLineup.Build(order, random)
            .Select(e => new RivalCar(e, ShipDefinitions.Find(e.ShipDesignId), cache, context)).ToList();
        var parked = new ParkedShip(frame, barrier, distance);
        List<IContactShip> ships = cars.Cast<IContactShip>().Append(parked).ToList();
        var solver = new ShipContactSolver();

        for (int step = 0; step < 60 * 170 && cars.Any(c => c.Tracker.State != RaceState.Finished); step++)
        {
            List<TrafficShip> traffic = ships.Select(RivalCar.TrafficOf).ToList();
            foreach (RivalCar car in cars)
                car.Move(true, traffic);
            parked.Hold();
            solver.Solve(ships, Dt);
            foreach (RivalCar car in cars)
                car.AfterContacts(solver.Touched(car.Id));
        }

        Assert.All(cars, c => Assert.Equal(RaceState.Finished, c.Tracker.State));
    }

    // Una VECTOR parada, sin tocar nada: las demás pueden empujarla
    private sealed class ParkedShip : IContactShip
    {
        private Vector3 _position;

        public ParkedShip(TrackFrame frame, float barrier, float distance)
        {
            Physics.SetTrack(frame, barrier);
            FramePoint point = frame.At(distance);
            _position = point.PointAt(0f, 0f) + Vector3.UnitY * 2f;
            Physics.Place(_position, MathF.Atan2(-point.PlanTangent.X, -point.PlanTangent.Z), 0f, ShipPhysicsSettings.Default.Boost);
        }

        public int Id => 0;
        public ShipPhysics Physics { get; } = new();
        public ShipShape Shape => ShipShape.From(VectorShip.Definition.Visual);
        public HullShape ContactHull => VectorShip.Definition.Visual.CollisionShape;
        public Vector3 Position => _position;
        public Vector3 PreviousPosition { get; private set; }
        public PassableState Passable { get; } = new();
        public bool CanCollide => true;
        public Slipstream Slipstream { get; } = new();

        public void Hold()
        {
            PreviousPosition = _position;
            Physics.Move(ref _position, default, false, true, VectorShip.Definition.Technical,
                VectorShip.Definition.Visual.CollisionHalfWidth, ShipPhysicsSettings.Default, Dt, VectorShip.Definition.Visual.CollisionShape);
        }

        public void MoveBy(Vector2 delta)
        {
            _position += new Vector3(delta.X, 0f, delta.Y);
            Physics.AfterContactMove(ref _position);
        }
    }
}
