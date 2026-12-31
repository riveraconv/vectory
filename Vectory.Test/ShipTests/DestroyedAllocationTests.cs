using System;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Sin basura por paso (spec docs/naves-13-destruccion.md, 11): la caída y su cámara, desde el golpe hasta parada
public class DestroyedAllocationTests
{
    private const float Dt = 1f / 60f;

    private static long Fall(DestroyedBody body, DestroyedCamera camera, CrashCamera crash, TrackFrame frame)
    {
        FramePoint track = frame.At(body.Ground.Distance);
        var input = new DestroyedCameraInput { Track = track, BarrierOffset = 22f, Distance = 10f, BaseFov = 75f };
        input.Target = body.Position;
        camera.Start(input, body.Position - track.Tangent * 10f, body.Position, track.Normal, 90f, track.Tangent);
        crash.HoldLimits(false);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 720; i++)
        {
            body.Step(Dt);
            input.Target = body.Position;
            input.Velocity = body.Velocity;
            input.Track = frame.At(body.Ground.Distance);
            input.Lateral = body.Ground.Lateral;
            input.Stopped = body.Stopped;
            camera.Update(input, Dt);
            crash.Update(new CrashCameraInput { Kick = body.TakeKick() }, Dt);
            crash.Limit(frame, 22f, camera.Position, Dt);
        }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void The_fall_and_its_camera_do_not_allocate()
    {
        (TrackFrame frame, float distance) = DestroyedBodyTests.Place("crest");
        string ship = ShipDefinitions.All.First().Id;
        Fall(DestroyedBodyTests.Falling(ship, DestroyedBodyTests.Crash.Wreck, frame, distance), new DestroyedCamera(), new CrashCamera(), frame);
        Assert.Equal(0, Fall(DestroyedBodyTests.Falling(ship, DestroyedBodyTests.Crash.Wreck, frame, distance), new DestroyedCamera(),
            new CrashCamera(), frame));
    }
}
