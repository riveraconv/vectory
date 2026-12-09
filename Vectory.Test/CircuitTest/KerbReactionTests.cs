using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Effects;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Reacciones de la etapa 4 de circuito-suelo-pianos-barrera: perfil visual de los pianos (8.4), contacto y vibración
// (8.3), destello de la barrera del kit (8.1) y chispas (8.2). Pruebas 3 y 11–15 de la spec.
public class KerbReactionTests
{
    private const float Lap = 2000f;
    private const float Half = 20f;

    private static TrackVisualSurface RightKerb(float start = 300f, float end = 400f) =>
        new(new[] { new KerbSpan(start, end, KitSide.Right) }, Half, Lap);

    // ---- 3. Perfil del piano ----

    [Fact]
    public void Profile_follows_the_kerb_ramp_inside_the_span_and_is_zero_elsewhere()
    {
        TrackVisualSurface kerbs = RightKerb();

        Assert.Equal(0f, kerbs.Extra(350f, 17.2f), 4);
        Assert.Equal(0.13f, kerbs.Extra(350f, 19.62f), 4);
        Assert.Equal(0f, kerbs.Extra(350f, 19.9f), 4);
        Assert.Equal(0.07f, kerbs.Extra(350f, 17.32f), 4);
        Assert.Equal(0f, kerbs.Extra(350f, 10f), 4);
        // Fuera del tramo, en el otro lado y fuera de la pista
        Assert.Equal(0f, kerbs.Extra(500f, 19.62f), 4);
        Assert.Equal(0f, kerbs.Extra(350f, -19.62f), 4);
        Assert.Equal(0f, kerbs.Extra(350f, 20.5f), 4);
    }

    [Fact]
    public void Profile_is_half_way_up_in_the_middle_of_each_cap()
    {
        TrackVisualSurface kerbs = RightKerb();

        Assert.Equal(0.065f, kerbs.Extra(299.75f, 19.62f), 4);
        Assert.Equal(0.065f, kerbs.Extra(400.25f, 19.62f), 4);
        Assert.Equal(0f, kerbs.Extra(299.4f, 19.62f), 4);
        Assert.Equal(0f, kerbs.Extra(400.6f, 19.62f), 4);
    }

    [Fact]
    public void Profile_wraps_across_the_finish_and_both_sides_count_for_Both()
    {
        var kerbs = new TrackVisualSurface(new[] { new KerbSpan(0f, 50f, KitSide.Both) }, Half, Lap);

        Assert.Equal(0.065f, kerbs.Extra(Lap - 0.25f, 19.62f), 4);
        Assert.Equal(0.13f, kerbs.Extra(25f, -19.62f), 4);
        Assert.Equal(0.13f, kerbs.Extra(25f, 19.62f), 4);
        Assert.Equal(0f, TrackVisualSurface.Empty.Extra(25f, 19.62f));
    }

    // ---- 13. KerbContact ----

    [Fact]
    public void Contact_rises_on_the_kerb_and_falls_after_leaving_it()
    {
        TrackVisualSurface kerbs = RightKerb();
        var contact = new KerbContact();
        const float dt = 1f / 60f;

        for (int i = 0; i < 6; i++)
            contact.Update(kerbs, 350f, 16.7f, false, dt);
        Assert.True(contact.Hit > 0.9f, $"hit {contact.Hit}");
        Assert.Equal(KitSide.Right, contact.Side);

        for (int i = 0; i < 60; i++)
            contact.Update(kerbs, 350f, 16.7f, false, dt);
        for (int i = 0; i < 14; i++)
            contact.Update(kerbs, 350f, 10f, false, dt);
        Assert.True(contact.Hit < 0.25f, $"hit {contact.Hit}");
    }

    [Fact]
    public void No_contact_on_the_other_side_outside_the_span_or_in_the_air()
    {
        TrackVisualSurface kerbs = RightKerb();
        const float dt = 1f / 60f;

        var other = new KerbContact();
        var outside = new KerbContact();
        var air = new KerbContact();
        var inner = new KerbContact();
        for (int i = 0; i < 30; i++)
        {
            other.Update(kerbs, 350f, -16.7f, false, dt);
            outside.Update(kerbs, 450f, 16.7f, false, dt);
            air.Update(kerbs, 350f, 16.7f, true, dt);
            inner.Update(kerbs, 350f, 16.5f, false, dt);
        }
        Assert.Equal(0f, other.Hit);
        Assert.Equal(0f, outside.Hit);
        Assert.Equal(0f, air.Hit);
        Assert.Equal(0f, inner.Hit);
    }

    // ---- 14. Vibración ----

    [Fact]
    public void Shake_is_zero_without_contact_and_half_in_the_cockpit()
    {
        Assert.Equal(Vector2.Zero, KerbShake.Camera(0f, 0.3f, KerbShake.DefaultAmplitude));
        Assert.Equal(0f, KerbShake.Hull(0f, 0.3f, KerbShake.DefaultAmplitude));

        const float t = 0.017f;
        Vector2 chase = KerbShake.Camera(1f, t, KerbShake.DefaultAmplitude);
        Vector2 cockpit = KerbShake.Camera(1f, t, KerbShake.DefaultAmplitude, 0.5f);
        Assert.Equal(0.045f * MathF.Sin(83f * t), chase.Y, 5);
        Assert.Equal(0.6f * 0.045f * MathF.Sin(61f * t), chase.X, 5);
        Assert.Equal(chase.X * 0.5f, cockpit.X, 5);
        Assert.Equal(chase.Y * 0.5f, cockpit.Y, 5);
        Assert.Equal(0.6f * 0.045f * MathF.Sin(90f * t), KerbShake.Hull(1f, t, KerbShake.DefaultAmplitude), 5);
        // Con COCKPIT SHAKE a 0, nada
        Assert.Equal(Vector2.Zero, KerbShake.Camera(1f, t, KerbShake.DefaultAmplitude, 0f));
    }

    // ---- 11. Destello: el más fuerte de cada lado ----

    [Fact]
    public void Kit_flash_takes_the_strongest_of_each_side()
    {
        var a = new BarrierFlash(Lap, BarrierFlashSettings.Default);
        var b = new BarrierFlash(Lap, BarrierFlashSettings.Default);
        a.Graze(BarrierSide.Left, 100f);
        b.Impact(BarrierSide.Left, 300f, ImpactLevel.Strong);
        b.Impact(BarrierSide.Right, 500f, ImpactLevel.Medium);
        var all = new[] { a, b };

        Assert.True(BarrierFlash.Strongest(all, 2, BarrierSide.Left, out float c, out float r, out float peak));
        Assert.Equal(300f, c, 3);
        Assert.Equal(10f, r, 3);
        Assert.Equal(1f, peak, 3);
        Assert.True(BarrierFlash.Strongest(all, 2, BarrierSide.Right, out c, out _, out peak));
        Assert.Equal(500f, c, 3);
        // Solo cuenta lo que dice count
        Assert.True(BarrierFlash.Strongest(all, 1, BarrierSide.Left, out c, out _, out peak));
        Assert.Equal(100f, c, 3);
        Assert.Equal(0.4f, peak, 3);
        Assert.False(BarrierFlash.Strongest(all, 1, BarrierSide.Right, out _, out _, out _));
    }

    // ---- 12. Chispas: rebotan por debajo del labio, pasan por encima ----

    [Fact]
    public void Sparks_bounce_below_the_barrier_top_and_fly_over_it()
    {
        var s = CollisionFxSettings.Default;
        s.AirDamping = 0f;
        s.Gravity = 0f;
        const float barrier = 20.5f;
        var ground = new FlatCrashGround(barrier, 2.96f);

        var low = new SparkField(s);
        low.Add(new Spark { Position = new Vector3(barrier - 0.05f, 1f, 0f), Velocity = new Vector3(10f, 0f, 0f), Life = 1f });
        low.Update(0.01f, ground);
        Assert.Equal(barrier, low[0].Position.X, 4);
        Assert.True(low[0].Velocity.X < 0f);

        var high = new SparkField(s);
        high.Add(new Spark { Position = new Vector3(barrier - 0.05f, 3.1f, 0f), Velocity = new Vector3(10f, 0f, 0f), Life = 1f });
        high.Update(0.01f, ground);
        Assert.True(high[0].Position.X > barrier);
        Assert.Equal(10f, high[0].Velocity.X, 4);

        // Ya por detrás de la barrera y cayendo: no vuelve dentro
        var behind = new SparkField(s);
        behind.Add(new Spark { Position = new Vector3(barrier + 1f, 1f, 0f), Velocity = new Vector3(0f, -1f, 0f), Life = 1f });
        behind.Update(0.01f, ground);
        Assert.Equal(barrier + 1f, behind[0].Position.X, 4);
    }

    // ---- 15. Superficie visual: lo pegado al suelo va encima del piano ----

    [Fact]
    public void A_drift_mark_on_the_kerb_sits_three_centimetres_above_its_profile()
    {
        TrackFrame frame = Circle(400f);
        var kerbs = new TrackVisualSurface(new[] { new KerbSpan(300f, 400f, KitSide.Right) }, Half, frame.LapLength);
        FramePoint f = frame.At(350f);
        Vector3 position = frame.PointAt(350f, 19.62f, 0f);
        var forward = Vector2.Normalize(new Vector2(f.PlanTangent.X, f.PlanTangent.Z));

        Vector3 mark = DriftContact.OnSurface(frame, position, forward, 0f, 0f, 0.03f, kerbs);
        Vector3 plain = DriftContact.OnSurface(frame, position, forward, 0f, 0f, 0.03f);

        Assert.Equal(0.13f + 0.03f, mark.Y, 3);
        Assert.Equal(0.03f, plain.Y, 3);
    }

    [Fact]
    public void Sparks_on_the_kerb_bounce_on_its_surface()
    {
        TrackFrame frame = Circle(400f);
        var kerbs = new TrackVisualSurface(new[] { new KerbSpan(300f, 400f, KitSide.Right) }, Half, frame.LapLength);
        var ground = new TrackCrashGround(frame, 20.5f, 2.96f, kerbs);
        Vector3 p = frame.PointAt(350f, 19.62f, 0.1f);

        GroundPoint g = ground.Locate(p, 350f);

        Assert.Equal(0.1f - 0.13f, g.Height, 3);
        Assert.Equal(2.96f, ground.BarrierTop);
    }

    // Circunferencia plana de radio r, recorrida en un sentido
    private static TrackFrame Circle(float radius)
    {
        var points = new List<Vector3>();
        const int n = 720;
        for (int i = 0; i < n; i++)
        {
            float a = MathF.Tau * i / n;
            points.Add(new Vector3(radius * MathF.Sin(a), 0f, -radius * MathF.Cos(a)));
        }
        return new TrackFrame(points);
    }
}
