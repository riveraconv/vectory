using System;
using System.Linq;
using Vectory.Test.AudioTests;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Thrusters de sustentación (spec docs/naves-7-idle.md, 5.1–5.3 y 9, pruebas 1 y 8): potencia, largo, luz, apagado en el
// aire y los rivales con luz
public class LiftFlameTests
{
    private const float Dt = 1f / 60f;
    private const float TrackY = -2f;

    private static LiftState Mouths(int count) => new(Enumerable.Range(0, count).Select(i => new HullManifestLift
    {
        Name = $"Lift_{i}",
        Position = new[] { i % 2 == 0 ? -0.8f : 0.8f, -0.3f, i - 3f },
        R = 0.1f,
        SlotRadius = 0.124f
    }).ToList(), new Random(1));

    private static void Step(IdleMotion motion, LiftState lift, float kmh = 0f, bool airborne = false, int damage = 0)
    {
        motion.Update(kmh, damage, IdleSettings.Default, Dt);
        lift.Update(motion, kmh, damage, IdleSettings.Default, Dt, airborne);
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(20f, 1f)]
    [InlineData(65f, 0.5f)]
    [InlineData(110f, 0f)]
    [InlineData(300f, 0f)]
    public void Fx_FadesWithTheSpeed(float kmh, float fx)
    {
        LiftState lift = Mouths(4);
        Step(IdleMotionTests.Motion("vector"), lift, kmh);
        Assert.Equal(fx, lift.Fx, 4);
        Assert.Equal(fx > 0f, lift.TotalPower > 0f);
    }

    [Fact]
    public void Power_FollowsTheSpec()
    {
        Assert.Equal(0.725f, LiftFlame.Power(1f, 1f, 0.5f, false), 4);
        Assert.Equal(1.275f, LiftFlame.Power(1f, 1f, 0.5f, true), 4);
        Assert.Equal(0.6375f, LiftFlame.Power(0.5f, 1f, 0.5f, true), 4);
        Assert.Equal(0.058f, LiftFlame.Power(1f, LiftState.FailedOutput, 0.5f, false), 4);
        Assert.Equal(0f, LiftFlame.Power(0f, 1f, 1.25f, true));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    public void TheFlame_NeverPassesItsLimits(int count)
    {
        foreach (string ship in new[] { "vector", "blade", "hammer", "new" })
        {
            IdleMotion motion = IdleMotionTests.Motion(ship);
            LiftState lift = Mouths(count);
            for (int frame = 0; frame < 3600; frame++)
            {
                Step(motion, lift, damage: 3);
                float total = 0f;
                for (int i = 0; i < lift.Count; i++)
                {
                    LiftNozzle n = lift[i];
                    float room = n.Position.Y + n.Height - TrackY;
                    float length = LiftFlame.Length(n.Power, room, frame * Dt, i);
                    Assert.InRange(length, 0f, MathF.Min(1.6f, room - 0.15f) / 2f + 1e-4f);
                    total += n.Power;
                }
                Assert.Equal(total, lift.TotalPower, 4);
            }
        }
    }

    [Fact]
    public void Length_GrowsWithThePower_AndFlickers8Percent()
    {
        float min = float.MaxValue, max = 0f;
        for (int i = 0; i < 2000; i++)
        {
            float length = LiftFlame.Length(0.5f, 5f, i * 0.001f, 0);
            min = MathF.Min(min, length);
            max = MathF.Max(max, length);
        }
        Assert.Equal(0.4875f * 0.92f, min, 2);
        Assert.Equal(0.4875f * 1.08f, max, 2);
        Assert.True(LiftFlame.Length(0.7f, 5f, 0f, 0) > LiftFlame.Length(0.4f, 5f, 0f, 0));
        // pegada a la pista, nada
        Assert.Equal(0f, LiftFlame.Length(1f, 0.1f, 0f, 0));
    }

    [Fact]
    public void InTheAir_TheyGoOut_AndComeBackSmoothly()
    {
        IdleMotion motion = IdleMotionTests.Motion("blade");
        LiftState lift = Mouths(4);
        Step(motion, lift);
        Assert.Equal(1f, lift.Fx);
        for (int i = 0; i < 6; i++)
            Step(motion, lift, airborne: true);
        Assert.Equal(MathF.Exp(-1f), lift.Fx, 2);
        for (int i = 0; i < 60; i++)
            Step(motion, lift, airborne: true);
        Assert.Equal(0f, lift.Fx);
        Assert.Equal(0f, lift.TotalPower);

        float before = 0f;
        for (int i = 0; i < 180; i++)
        {
            Step(motion, lift);
            Assert.InRange(lift.Fx - before, 0f, 0.06f);
            before = lift.Fx;
        }
        Assert.Equal(1f, lift.Fx);
    }

    [Fact]
    public void WithNoTime_NothingChanges()
    {
        IdleMotion motion = IdleMotionTests.Motion("vector");
        LiftState lift = Mouths(4);
        for (int i = 0; i < 50; i++)
            Step(motion, lift);
        float total = lift.TotalPower;
        lift.Update(motion, 300f, 3, IdleSettings.Default, 0f, true);
        Assert.Equal(total, lift.TotalPower);
    }

    [Fact]
    public void Light_IsWeakerByDay_AndFadesInAndOut()
    {
        Assert.Equal(0f, LiftFlame.LightEnergy(0f, true));
        Assert.Equal(0.45f, LiftFlame.LightEnergy(3f, false) / LiftFlame.LightEnergy(3f, true), 4);

        float weight = 0f;
        for (int i = 0; i < 60; i++)
        {
            float next = LiftFlame.FadeNear(weight, true, Dt);
            Assert.InRange(next - weight, 0f, 0.05f);
            weight = next;
        }
        Assert.Equal(1f, weight);
        for (int i = 0; i < 60; i++)
            weight = LiftFlame.FadeNear(weight, false, Dt);
        Assert.Equal(0f, weight);
    }

    [Fact]
    public void OnlyTheThreeNearest_AreChosen()
    {
        var nearest = new NearestShips(7);
        nearest.Update(new[] { 50f, 10f, 40f, 20f, 60f, 30f, 70f });
        Assert.Equal(new[] { 1, 3, 5 }, Enumerable.Range(0, 7).Where(i => nearest[i]));

        // Uno apenas más cerca no le quita el sitio; con más margen, sí
        nearest.Update(new[] { 50f, 10f, 28f, 20f, 60f, 30f, 70f });
        Assert.False(nearest[2]);
        nearest.Update(new[] { 50f, 10f, 26f, 20f, 60f, 30f, 70f });
        Assert.Equal(new[] { 1, 2, 3 }, Enumerable.Range(0, 7).Where(i => nearest[i]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void WithFewRivals_AllAreChosen(int count)
    {
        var nearest = new NearestShips(count);
        nearest.Update(Enumerable.Range(0, count).Select(i => 10f * i).ToArray());
        Assert.All(Enumerable.Range(0, count), i => Assert.True(nearest[i]));
    }

    [Fact]
    public void Nearest_DoesNotAllocate()
    {
        var nearest = new NearestShips(7);
        var distances = new float[7];
        int frame = 0;
        void Update()
        {
            frame++;
            for (int i = 0; i < distances.Length; i++)
                distances[i] = 30f + 20f * MathF.Sin(frame * 0.05f + i);
            nearest.Update(distances);
        }
        JitWarmup.Run(Update);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++)
            Update();
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
