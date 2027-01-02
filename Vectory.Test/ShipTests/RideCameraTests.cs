using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.ShipTests;

// Cámaras del movimiento en marcha (spec docs/naves-8-movimiento.md, 4 y pruebas 12 y 13 de 8)
public class RideCameraTests
{
    private const float Dt = 1f / 60f;
    private const float Deg = MathF.PI / 180f;

    private static ChaseCameraLife Settle(ChaseLifeInput input, ChaseLifeSettings? settings = null)
    {
        var life = new ChaseCameraLife();
        for (int i = 0; i < 300; i++)
            life.Update(input, settings ?? ChaseLifeSettings.Default, Dt);
        return life;
    }

    [Fact]
    public void Chase_FollowsTheTable()
    {
        Assert.Equal(1.5f, Settle(new() { Acceleration = 25f }).Distance, 2);
        Assert.Equal(-1.7f, Settle(new() { Acceleration = -46f }).Distance, 2);

        // Girar a la izquierda (positivo): la cámara se va a la derecha y mira a la izquierda
        ChaseCameraLife left = Settle(new() { Steer = 1f, Speed = 100f });
        Assert.Equal(1.5f, left.Side, 2);
        Assert.Equal(-2.3f, left.Look, 2);
        ChaseCameraLife right = Settle(new() { Steer = -1f, Speed = 100f });
        Assert.Equal(-1.5f, right.Side, 2);
        Assert.Equal(2.3f, right.Look, 2);
        Assert.Equal(0f, Settle(new() { Steer = 1f, Speed = 9f }).Side, 4);

        ChaseCameraLife boost = Settle(new() { BoostAmount = 1f });
        Assert.Equal(1.1f, boost.Push, 3);
        Assert.Equal(3f, boost.Fov, 3);
        Assert.Equal(0.55f * 4f, Settle(new() { FlightHeight = 4f }).FlightDrop, 2);
    }

    // Prueba 12
    [Fact]
    public void Chase_InAFullDrift_OnlyTheJumpRemains()
    {
        ChaseCameraLife life = Settle(new()
            { Acceleration = 25f, Steer = 1f, Speed = 100f, BoostAmount = 1f, FlightHeight = 2f, Drift = 1f });
        Assert.Equal(0f, life.Distance, 4);
        Assert.Equal(0f, life.Side, 4);
        Assert.Equal(0f, life.Look, 4);
        Assert.Equal(0f, life.Push);
        Assert.Equal(0f, life.Fov);
        Assert.Equal(1.1f, life.FlightDrop, 2);
    }

    [Fact]
    public void Chase_LifeZero_IsExactlyTheOldCamera()
    {
        ChaseCameraLife life = Settle(
            new() { Acceleration = 25f, Steer = 1f, Speed = 100f, BoostAmount = 1f, FlightHeight = 2f },
            ChaseLifeSettings.Default with { Life = 0f });
        Assert.Equal(0f, MathF.Abs(life.Distance) + MathF.Abs(life.Side) + MathF.Abs(life.Look) + life.FlightDrop + life.Push + life.Fov);
        Assert.Equal(Vector3.Zero, life.Trim(Circle(), 5f, new Vector3(150f, 0f, 0f), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ));
    }

    [Fact]
    public void ZeroDelta_ChangesNothing_AndResetClears()
    {
        ChaseCameraLife life = Settle(new() { Acceleration = 25f, Steer = 1f, Speed = 100f });
        float side = life.Side, distance = life.Distance;
        life.Update(new() { BoostAmount = 1f }, ChaseLifeSettings.Default, 0f);
        Assert.Equal((side, distance, 0f), (life.Side, life.Distance, life.Push));
        life.Reset();
        Assert.Equal((0f, 0f, 0f), (life.Side, life.Distance, life.Look));
    }

    private const float Radius = 200f;

    private static TrackFrame Circle()
    {
        var points = new List<Vector3>();
        for (int i = 0; i < 400; i++)
        {
            float a = i * MathF.Tau / 400f;
            points.Add(new Vector3(Radius * MathF.Cos(a), 0f, Radius * MathF.Sin(a)));
        }
        return new TrackFrame(points.ToArray());
    }

    // Junto a la barrera se recorta la apertura, y nada más
    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void Trim_KeepsTheOpeningInsideTheBarrier(float steer)
    {
        const float barrier = 14.5f;
        TrackFrame track = Circle();
        ChaseCameraLife life = Settle(new() { Steer = steer, Speed = 100f });
        float limit = barrier - ChaseCameraLife.BarrierMargin;
        foreach (float ship in new[] { 0f, 5f, 12f, 13f, 14f })
        {
            FramePoint frame = track.At(100f);
            Vector3 without = frame.PointAt(MathF.Sign(steer) * ship, 4f);
            Vector3 camera = without + frame.Right * life.Side;
            Vector3 trimmed = camera + life.Trim(track, barrier, camera, frame.Right, Vector3.UnitY, -frame.Tangent);
            float lateral = MathF.Abs(track.SurfaceUnder(trimmed.X, trimmed.Z, trimmed.Y).Lateral);
            Assert.InRange(lateral, 0f, MathF.Max(limit, ship) + 0.02f);
            Assert.True(lateral >= ship - 0.02f);
            if (ship <= 5f)
                Assert.Equal(camera, trimmed);
        }
    }

    // Por el lado de dentro no hay nada que recortar
    [Fact]
    public void Trim_LeavesTheCameraWhenItOpensAwayFromTheBarrier()
    {
        TrackFrame track = Circle();
        ChaseCameraLife life = Settle(new() { Steer = 1f, Speed = 100f });
        FramePoint frame = track.At(100f);
        Assert.Equal(Vector3.Zero, life.Trim(track, 14.5f, frame.PointAt(-14f, 4f), frame.Right, Vector3.UnitY, -frame.Tangent));
    }

    [Fact]
    public void Trim_KeepsTheCameraAboveTheTrack_WithoutRaisingTheOldOne()
    {
        TrackFrame track = Circle();
        FramePoint frame = track.At(100f);
        ChaseCameraLife life = Settle(new() { FlightHeight = 4f });
        Vector3 low = frame.PointAt(0f, 0.1f);
        Assert.Equal(0.35f, life.Trim(track, 14.5f, low, frame.Right, Vector3.UnitY, -frame.Tangent).Y, 2);
        Vector3 under = frame.PointAt(0f, -10f);
        Assert.Equal(life.FlightDrop, life.Trim(track, 14.5f, under, frame.Right, Vector3.UnitY, -frame.Tangent).Y, 3);
        Assert.Equal(Vector3.Zero, life.Trim(track, 14.5f, frame.PointAt(0f, 3f), frame.Right, Vector3.UnitY, -frame.Tangent));
    }

    // Con peralte, el punto en vertical bajo la cámara no es el de su sección. Y al acercarse al muro no da saltos
    [Fact]
    public void Trim_OnABankedTrack_KeepsInside_WithoutJumps()
    {
        const float barrier = 20.5f;
        TrackFile file = TrackFile.Load("test_hills");
        TrackFrame track = file.Frame();
        float distance = 0f, bank = 0f;
        for (float s = 0f; s < track.LapLength; s += 5f)
        {
            float tilt = MathF.Abs(track.At(s).Right.Y);
            if (tilt > bank)
                (bank, distance) = (tilt, s);
        }
        Assert.True(bank > 0.2f);

        FramePoint frame = track.At(distance);
        foreach (float side in new[] { 1f, -1f })
        {
            ChaseCameraLife life = Settle(new() { Steer = side, Speed = 100f, Acceleration = 25f, BoostAmount = 1f });
            // La nave cruzada 20° hacia el muro
            Vector3 back = Vector3.Normalize(-frame.Tangent * MathF.Cos(0.35f) + frame.Right * (side * MathF.Sin(0.35f)));
            Vector3 right = Vector3.Normalize(Vector3.Cross(frame.Normal, back));
            Vector3? last = null;
            for (float ship = 10f; ship < 18f; ship += 0.02f)
            {
                Vector3 without = frame.PointAt(side * ship, 4f);
                Vector3 camera = without + right * life.Side + back * (life.Distance + life.Push);
                Vector3 trimmed = camera + life.Trim(track, barrier, camera, right, frame.Normal, back);
                FramePoint at = track.SurfaceUnder(trimmed.X, trimmed.Z, trimmed.Y).Frame;
                Assert.InRange(MathF.Abs(Vector3.Dot(trimmed - at.Position, at.Right)), 0f, barrier - ChaseCameraLife.BarrierMargin + 0.1f);
                if (last != null)
                    Assert.InRange(Vector3.Distance(trimmed, last.Value), 0f, 0.1f);
                last = trimmed;
            }
        }
    }

    // A los τ segundos ha recorrido el 63 %
    [Fact]
    public void Smoothing_UsesTheTimesOfTheSpec()
    {
        float After(float time, ChaseLifeInput input, Func<ChaseCameraLife, float> read)
        {
            var life = new ChaseCameraLife();
            for (int i = 0; i < 100; i++)
                life.Update(input, ChaseLifeSettings.Default, time / 100f);
            return read(life);
        }

        float part = 1f - MathF.Exp(-1f);
        var turn = new ChaseLifeInput { Steer = 1f, Speed = 100f };
        Assert.Equal(1.5f * part, After(0.28f, new() { Acceleration = 25f }, l => l.Distance), 3);
        Assert.Equal(1.5f * part, After(0.38f, turn, l => l.Side), 3);
        Assert.Equal(-2.3f * part, After(0.30f, turn, l => l.Look), 3);
        Assert.Equal(1.1f * part, After(0.20f, new() { FlightHeight = 2f }, l => l.FlightDrop), 3);

        var cabin = new CockpitRide();
        for (int i = 0; i < 100; i++)
            cabin.Update(new RidePose(0f, 0f, 0f, 0f, 1f, 0f), 1f, 0.07f / 100f);
        Assert.Equal(3f * Deg * part, cabin.Pitch, 4);
        cabin.Reset();
        for (int i = 0; i < 100; i++)
            cabin.Update(new RidePose(0f, 0f, 1f, 0f, 0f, 0f), 1f, 0.05f / 100f);
        Assert.Equal(0.12f * part, cabin.Back, 4);
        float back = cabin.Back;
        cabin.Update(default, 1f, 0f);
        Assert.Equal(back, cabin.Back);
        cabin.Reset();
        Assert.Equal((0f, 0f), (cabin.Pitch, cabin.Back));
    }

    [Fact]
    public void Chase_LifeOverOne_NeverDropsMoreThanTheJump()
    {
        ChaseCameraLife life = Settle(new() { FlightHeight = 3f }, ChaseLifeSettings.Default with { Life = 2f });
        Assert.InRange(life.FlightDrop, 0f, 3f * 0.55f + 0.001f);
    }

    [Fact]
    public void RideMotion_GivesTheCamerasTheAccelerationAndTheDrift()
    {
        var motion = new RideMotion(RideProfile.Default, VectorShip.Definition.Visual.RideExtremes, 0);
        var input = new RideInput { Acceleration = 20f, Speed = 50f, TopSpeed = 110f, WallGap = 1000f, Height = 2f, Drifting = true };
        for (int i = 0; i < 120; i++)
            motion.Update(input, RideSettings.Default, Dt);
        Assert.Equal(20f, motion.Acceleration, 2);
        Assert.InRange(motion.Drift, 0.99f, 1f);
        input.Boosting = true;
        input.Drifting = false;
        for (int i = 0; i < 120; i++)
            motion.Update(input, RideSettings.Default, Dt);
        Assert.Equal(0f, motion.Acceleration, 3);
        Assert.InRange(motion.Drift, 0f, 0.01f);
    }

    private static CockpitRide Cabin(RidePose pose, float amount = 1f)
    {
        var ride = new CockpitRide();
        for (int i = 0; i < 120; i++)
            ride.Update(pose, amount, Dt);
        return ride;
    }

    // Prueba 13
    [Fact]
    public void Cockpit_TakesItsShare_WithinTheLimits()
    {
        CockpitRide small = Cabin(new RidePose(0f, 0f, 0.2f, 0f, -4f * Deg, 0f));
        Assert.Equal(-4f * 0.64f * Deg, small.Pitch, 4);
        Assert.Equal(0.064f, small.Back, 4);
        CockpitRide large = Cabin(new RidePose(1f, 1f, -1.3f, 1f, 12f * Deg, 1f));
        Assert.Equal(3f * Deg, large.Pitch, 4);
        Assert.Equal(-0.12f, large.Back, 4);
    }

    [Fact]
    public void Cockpit_ShakeZero_AddsNothing()
    {
        CockpitRide ride = Cabin(new RidePose(1f, 1f, 1f, 1f, 1f, 1f), 0f);
        Assert.Equal((0f, 0f), (ride.Pitch, ride.Back));
        var pose = new CockpitCameraPose(new Vector3(0.1f, 0.2f, 0.3f), new Vector3(0.4f, 0.5f, 0.6f));
        Assert.Equal(pose, ride.Apply(pose));
    }

    [Fact]
    public void Cockpit3D_MovesInPart()
    {
        CockpitRide ride = Cabin(new RidePose(0f, 0f, -1.3f, 0f, 12f * Deg, 0f));
        CockpitCameraPose pose = ride.Apply(new CockpitCameraPose(Vector3.Zero, Vector3.Zero));
        Assert.Equal(0.45f * 3f * Deg, pose.Rotation.X, 4);
        Assert.Equal(-0.35f * 3f * Deg, pose.Position.Y, 4);
        Assert.Equal(-0.35f * 0.12f, pose.Position.Z, 4);
        Assert.Equal((0f, 0f, 0f), (pose.Rotation.Y, pose.Rotation.Z, pose.Position.X));
    }
}
