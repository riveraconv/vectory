using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;
using Crash = Vectory.Test.ShipTests.DestroyedBodyTests.Crash;

namespace Vectory.Test.ShipTests;

// La cámara de la nave destruida (spec docs/naves-13-destruccion.md, 6), con caídas de verdad
public class DestroyedCameraTests
{
    private const float Dt = 1f / 60f;
    private const float Distance = 10.16f, BaseFov = 75f;
    private static float Barrier => BarrierGeometry.Offset(40f, 0f);

    // Media sección del túnel: del suelo al techo (tunnel_wipeout, profileRightHalf)
    private static readonly Vector2[] Section = { new(22f, 0f), new(22f, 4.5f), new(18.5f, 12.5f), new(8f, 14.8f), new(0f, 14.8f) };

    private static float TunnelHalfWidth(float height)
    {
        for (int i = 1; i < Section.Length; i++)
            if (height <= Section[i].Y)
                return Section[i - 1].X + (Section[i].X - Section[i - 1].X) * (height - Section[i - 1].Y) / (Section[i].Y - Section[i - 1].Y);
        return 0f;
    }

    private static DestroyedCameraInput Input(DestroyedBody body, TrackFrame frame, bool notice)
    {
        SurfacePoint under = frame.SurfaceUnder(body.Position.X, body.Position.Z, body.Position.Y);
        return new DestroyedCameraInput
        {
            Target = body.Position,
            Velocity = body.Velocity,
            Track = under.Frame,
            Lateral = body.Ground.Lateral,
            BarrierOffset = Barrier,
            Stopped = body.Stopped,
            Notice = notice,
            Distance = Distance,
            BaseFov = BaseFov
        };
    }

    public static IEnumerable<object[]> Falls =>
        from crash in Enum.GetValues<Crash>()
        from place in DestroyedBodyTests.Places
        from side in new[] { 1f, -1f }
        select new object[] { crash, place.Name, side };

    // Nunca atraviesa la barrera, la pista ni el túnel, no se mete en la chatarra y no da saltos; ni 40 s después de pararse
    [Theory]
    [MemberData(nameof(Falls))]
    public void It_never_goes_through_anything(Crash crash, string place, float side)
    {
        (TrackFrame frame, float distance) = DestroyedBodyTests.Place(place);
        string[] ships = ShipDefinitions.All.Select(d => d.Id).ToArray();
        foreach (string ship in ships)
        {
            DestroyedBody body = DestroyedBodyTests.Falling(ship, crash, frame, distance, side);
            var crashCamera = new CrashCamera();
            var camera = new DestroyedCamera();
            DestroyedCameraInput input = Input(body, frame, false);
            // Detrás de la nave, como la de persecución, ya dentro de la pista
            FramePoint f = input.Track;
            Vector3 nose = Vector3.Normalize(f.Tangent + f.Right * (side * 0.1f));
            Vector3 start = body.Position - nose * 10f + f.Normal * 1.8f;
            camera.Start(input, start, body.Position + nose * 10f, f.Normal, 90f, nose);
            Assert.Equal(start, camera.Position);
            crashCamera.HoldLimits(false);

            Vector3 last = start;
            Vector3 lastTarget = body.Position;
            float speed = 0f;
            for (int i = 0; i < 60 * 50 && body.StoppedTime < 40f; i++)
            {
                body.Step(Dt);
                input = Input(body, frame, body.StoppedTime > 1.2f);
                camera.Update(input, Dt);
                crashCamera.Update(new CrashCameraInput { Kick = body.TakeKick(), Velocity = new Vector2(body.Velocity.X, body.Velocity.Z) }, Dt);
                Vector3 at = camera.Position + crashCamera.Limit(frame, Barrier, camera.Position, Dt);

                SurfacePoint under = frame.Closest(at);
                string what = $"{ship} {i * Dt:0.00} s: lateral {under.Lateral:0.0}, height {under.Height:0.00}, "
                    + $"{Vector3.Distance(at, body.Position):0.0} m from the ship ({body.Ground.Lateral:0.0}), stopped {body.StoppedTime:0.0}";
                Assert.True(MathF.Abs(under.Lateral) < Barrier - 0.8f && under.Height > 0.35f, what);
                Assert.True(MathF.Abs(under.Lateral) < TunnelHalfWidth(under.Height) - 0.5f, what);
                Assert.True(Vector3.Distance(at, body.Position) > 4.2f, what);
                // Respecto a la chatarra, sin tirones
                Vector3 step = at - last - (body.Position - lastTarget);
                Assert.True(step.Length() < 1.2f, $"{what}, jump {step.Length():0.00}");
                speed = MathF.Max(speed, step.Length());
                (last, lastTarget) = (at, body.Position);
                Assert.InRange(camera.Fov, 62.9f, 90f);
            }
            Assert.Equal(BaseFov - 12f, camera.Fov, 0.1f);
            Assert.Equal(0.27f, camera.Dip, 0.001f);
        }
    }

    // Por el lado de la pista, a tres cuartos y más cerca, con el muro detrás
    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void It_looks_from_the_track_side(float side)
    {
        (TrackFrame frame, float distance) = DestroyedBodyTests.Place("circuit_01 straight");
        DestroyedBody body = DestroyedBodyTests.Falling("ship_01", Crash.Front, frame, distance, side);
        var camera = new DestroyedCamera();
        DestroyedCameraInput input = Input(body, frame, false);
        FramePoint f = input.Track;
        camera.Start(input, body.Position - f.Tangent * 10f, body.Position + f.Tangent * 10f, f.Normal, 75f, f.Tangent);
        input.Velocity = Vector3.Zero;
        input.Stopped = true;
        for (int i = 0; i < 180; i++)
            camera.Update(input, Dt);
        Vector3 from = camera.Position - body.Position;
        Assert.True(Vector3.Dot(from, f.Right) * side < -4f);
        Assert.True(Vector3.Dot(from, f.Tangent) < -1f);
        Assert.InRange(from.Length(), 6.5f, 8f);
        // Gira despacio: 0,10 rad/s
        Vector3 before = camera.Position - body.Position;
        for (int i = 0; i < 60; i++)
            camera.Update(input, Dt);
        Vector3 after = camera.Position - body.Position;
        float turned = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(before), Vector3.Normalize(after)), -1f, 1f));
        Assert.InRange(turned, 0.08f, 0.105f);
    }

    [Fact]
    public void Time_zero_changes_nothing()
    {
        (TrackFrame frame, float distance) = DestroyedBodyTests.Place("crest");
        DestroyedBody body = DestroyedBodyTests.Falling("ship_02", Crash.Wall, frame, distance);
        var camera = new DestroyedCamera();
        DestroyedCameraInput input = Input(body, frame, false);
        camera.Start(input, body.Position + new Vector3(0f, 3f, 9f), body.Position, Vector3.UnitY, 80f, Vector3.UnitZ);
        camera.Update(input, Dt);
        (Vector3 position, Vector3 look, float fov) = (camera.Position, camera.Look, camera.Fov);
        camera.Update(input, 0f);
        Assert.Equal((position, look, fov), (camera.Position, camera.Look, camera.Fov));
    }
}
