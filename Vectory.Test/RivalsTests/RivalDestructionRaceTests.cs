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
using Xunit.Abstractions;

namespace Vectory.Test.RivalsTests;

// Carreras simuladas enteras con rivales que se pueden destruir (spec docs/naves-13-destruccion.md, 17.9, 4 y 5): los mismos
// pasos que RivalField.StepPhysics, sin nodos. Con VECTORY_RACES se corren más (la spec pide 64)
public class RivalDestructionRaceTests
{
    private const float Dt = 1f / 60f;
    private const int Ships = 8;
    private readonly ITestOutputHelper _output;

    public RivalDestructionRaceTests(ITestOutputHelper output) => _output = output;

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

    private sealed class Race
    {
        public readonly List<RivalCar> Cars = new();
        public readonly List<string> Fallen = new();
        private readonly List<IContactShip> _contact = new();
        private readonly List<TrafficShip> _traffic = new();
        private readonly List<bool> _air = new();
        private readonly List<int> _fallenNow = new();
        private readonly ShipContactSolver _solver = new();

        public Race(int seed, bool destructible)
        {
            RivalRaceContext context = Circuit.Value.Context;
            var rng = new Random(seed);
            int[] grid = GridLayout.RandomOrder(Ships, rng);
            var lineup = RivalLineup.Build(grid, rng, Ships - 1).ToList();
            lineup.Add(lineup[0] with { Id = "extra", Number = Ships, GridPosition = grid[0], Seed = rng.Next() });
            var track = new DestroyedTrack(context.Frame, context.BarrierOffset);
            foreach (RivalEntry entry in lineup)
            {
                var car = new RivalCar(entry, ShipDefinitions.Find(entry.ShipDesignId), Circuit.Value.Cache, context);
                if (destructible)
                {
                    car.PrepareDestruction(track, DestroyedBodyTests.PointsOf(entry.ShipDesignId));
                    car.HasBeenDestroyed += c => { _fallenNow.Add(c.Id); Fallen.Add(c.Ship.Id); };
                }
                Cars.Add(car);
                _contact.Add(car);
            }
            SlipstreamSettings slipstream = SlipstreamSettings.Default;
            foreach (RivalCar car in Cars)
                car.Slipstream.Settings = slipstream;
        }

        public void Step()
        {
            _traffic.Clear();
            _air.Clear();
            foreach (IContactShip ship in _contact)
            {
                _traffic.Add(RivalCar.TrafficOf(ship));
                _air.Add(ship.Physics.Vertical.Airborne);
            }
            float lap = Circuit.Value.Context.LapLength;
            for (int i = 0; i < Cars.Count; i++)
            {
                float target = Slipstream.Target(_traffic[i], _air[i], _traffic, _air, Cars[i].Slipstream.Settings, lap, out int source);
                Cars[i].Slipstream.Update(target, source, Cars[i].Physics.Boost.IsImpulseActive, Dt);
            }
            foreach (RivalCar car in Cars)
                car.Move(true, _traffic);
            _solver.Solve(_contact, Dt);
            foreach (ShipContactEvent e in _solver.Events)
            {
                if (e.Graze == GrazeKind.Side)
                {
                    int a = Cars.FindIndex(c => c.Id == e.A), b = Cars.FindIndex(c => c.Id == e.B);
                    int away = Math.Sign(_traffic[a].Lateral - _traffic[b].Lateral);
                    Cars[a].Driver.OnSideGraze(away);
                    Cars[b].Driver.OnSideGraze(-away);
                }
            }
            foreach (ShipContactEvent e in _solver.Events)
            {
                if (!e.IsNewImpact)
                    continue;
                Cars.Find(c => c.Id == e.A)!.OnShipImpact(e.RoleA, e.Level, ContactDamage.Points(e.Level, e.RoleA, ContactDamageSettings.Default, e.WreckA));
                Cars.Find(c => c.Id == e.B)!.OnShipImpact(e.RoleB, e.Level, ContactDamage.Points(e.Level, e.RoleB, ContactDamageSettings.Default, e.WreckB));
            }
            foreach (RivalCar car in Cars)
                car.AfterContacts(_solver.Touched(car.Id));
            foreach (int id in _fallenNow)
                _solver.ClearWreck(id);
            _fallenNow.Clear();
        }

        public bool Over => Cars.All(c => c.Phase is RivalPhase.Finished or RivalPhase.Destroyed)
            && Cars.All(c => !c.Destroyed || c.Wreckage.Stopped);
    }

    [Fact]
    public void Every_ship_finishes_or_is_destroyed_and_until_then_the_race_is_the_same()
    {
        int races = int.TryParse(Environment.GetEnvironmentVariable("VECTORY_RACES"), out int n) ? n : 4;
        var fallen = new List<string>();
        int withFallen = 0;
        for (int seed = 0; seed < races; seed++)
        {
            Race race = new(seed, true), plain = new(seed, false);
            int step = 0;
            for (; step < 60 * 60 * 8 && !race.Over; step++)
            {
                race.Step();
                if (race.Fallen.Count > 0)
                    continue;
                plain.Step();
                for (int i = 0; i < Ships; i++)
                {
                    RivalCar a = race.Cars[i], b = plain.Cars[i];
                    Assert.True(a.Position == b.Position && a.Damage.Points == b.Damage.Points && a.Dynamics.Velocity == b.Dynamics.Velocity,
                        $"seed {seed}, step {step}, ship {i}: it differs with nobody destroyed");
                }
            }
            Assert.True(race.Over, $"seed {seed}: " + string.Join(", ", race.Cars.Select(c => $"{c.Ship.Id} {c.Phase} lap {c.Tracker.CurrentLap}")));
            foreach (RivalCar car in race.Cars.Where(c => c.Destroyed))
                Assert.InRange(MathF.Abs(car.Physics.Surface.Lateral), 0f, Circuit.Value.Context.BarrierOffset);
            fallen.AddRange(race.Fallen);
            if (race.Fallen.Count > 0)
                withFallen++;
        }
        _output.WriteLine($"{races} races: {fallen.Count} destroyed in {withFallen} races; "
            + string.Join(", ", fallen.GroupBy(s => s).Select(g => $"{g.Key} {g.Count()}")));
    }
}
