using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Autopilot;
using Vectory.Circuit;
using Vectory.Game;
using Vectory.Rivals;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.RivalsTests;

// Sin recolocación, el piloto de un rival tiene que salir solo del muro (spec docs/naves-9-colision.md, 9: ningún rival
// más de 3 s atascado)
public class RivalWallExitTests
{
    private const float Deg = MathF.PI / 180f;

    [Theory]
    [InlineData(ShipCatalog.Ship01)]
    [InlineData(ShipCatalog.Ship02)]
    [InlineData(ShipCatalog.Ship03)]
    public void A_rival_left_nose_first_against_the_wall_drives_out(string shipId)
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
        var entry = new RivalEntry("r", 1, 1, shipId, 0, HullPaints.ChoiceAt(HullStyle.Racing, 0), PilotCatalog.All[0]);
        var failures = new List<string>();

        for (float at = 100f; at < frame.LapLength; at += frame.LapLength / 9f)
            foreach (float side in new[] { 1f, -1f })
                for (int angle = 45; angle <= 165; angle += 15)
                {
                    var car = new RivalCar(entry, ShipDefinitions.Find(shipId), cache, context);
                    FramePoint f = frame.At(at);
                    Vector3 wanted = f.PointAt(side * (barrier - 6f), 0f);
                    var from = new Vector2(car.Position.X, car.Position.Z);
                    car.MoveBy(new Vector2(wanted.X, wanted.Z) - from);
                    var tangent = Vector2.Normalize(new Vector2(f.PlanTangent.X, f.PlanTangent.Z));
                    var right = Vector2.Normalize(new Vector2(f.PlanRight.X, f.PlanRight.Z));
                    Vector2 forward = tangent * MathF.Cos(angle * Deg) + right * (side * MathF.Sin(angle * Deg));
                    car.Physics.Dynamics.Reset(MathF.Atan2(-forward.X, -forward.Y), 40f);

                    // Vuelve a ir hacia delante, medio segundo seguido y sin trompo, antes de 8 s (naves-12, 12); después puede llevarse otro golpe
                    bool forwardAgain = false;
                    int good = 0;
                    for (int i = 0; i < 60 * 8; i++)
                    {
                        car.Move(true);
                        car.AfterContacts(false);
                        Vector3 t = car.Physics.Surface.Frame.PlanTangent;
                        var along = new Vector2(t.X, t.Z);
                        good = !car.Physics.Spin.Spinning && Vector2.Dot(car.Dynamics.Velocity, along) > 15f
                            && Vector2.Dot(car.Dynamics.Forward, along) > 0.8f ? good + 1 : 0;
                        forwardAgain |= good >= 30;
                    }
                    if (car.Stuck.Longest > StuckDetector.Limit || !forwardAgain)
                        failures.Add($"{at:0} m, side {side}, {angle} deg: stuck {car.Stuck.Longest:0.0} s, {car.Dynamics.RealSpeed * 3.6f:0} km/h");
                }

        Assert.True(failures.Count == 0, $"{failures.Count}: " + string.Join(" | ", failures.GetRange(0, Math.Min(8, failures.Count))));
    }
}
