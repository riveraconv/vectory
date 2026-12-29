using System;
using System.Collections.Generic;
using System.Linq;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Carga y soplos de las bocas de sustentación (spec docs/naves-7-idle.md, 4.2–4.6 y 9, pruebas 3–7 y 10), con las bocas de
// los manifiestos reales
public class LiftStateTests
{
    private const float Dt = 1f / 60f;

    private static HullManifest Manifest(string ship) => ship switch
    {
        "vector" => Hull3DTests.Manifest,
        "blade" => Hull3DBladeTests.Manifest,
        _ => Hull3DHammerTests.Manifest
    };

    internal static LiftState Lift(string ship, int number = 0) =>
        new(Manifest(ship).Lift, new Random(IdleMotion.SeedFor(number, 1)));

    private static void Run(IdleMotion motion, LiftState lift, float seconds, Action each, int damage = 0, float kmh = 0f)
    {
        for (int i = 0; i < (int)(seconds / Dt); i++)
        {
            motion.Update(kmh, damage, IdleSettings.Default, Dt);
            lift.Update(motion, kmh, damage, IdleSettings.Default, Dt);
            each();
        }
    }

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void TheMouthThatGoesDown_PushesHarder(string ship)
    {
        IdleMotion motion = IdleMotionTests.Motion(ship);
        LiftState lift = Lift(ship);
        float gain = motion.Profile.LoadGain;
        int compared = 0;
        // Historia de la altura: la carga va suavizada (18/s), así que se compara donde la diferencia dura
        float steady = 0f;
        Run(motion, lift, 60f, () =>
        {
            IdlePose p = motion.Pose;
            LiftNozzle a = lift[0], b = lift[3];
            float difference = Height(a, p) - Height(b, p);
            steady = MathF.Sign(difference) == MathF.Sign(steady) && MathF.Abs(difference) * gain > 0.03f ? steady + MathF.Sign(difference) * Dt : MathF.Sign(difference) * Dt;
            if (MathF.Abs(steady) < 0.25f || a.Load >= LiftState.MaxLoad || b.Load >= LiftState.MaxLoad
                || a.Load <= LiftState.MinLoad || b.Load <= LiftState.MinLoad)
                return;
            compared++;
            Assert.True(difference > 0f ? a.Load < b.Load : a.Load > b.Load);
        });
        Assert.True(compared > 100, compared.ToString());
    }

    private static float Height(LiftNozzle n, in IdlePose p) => p.Rise + n.Position.X * p.Roll - n.Position.Z * p.Pitch;

    [Fact]
    public void Load_IsHalfAtRest_AndStaysInItsLimits()
    {
        IdleSettings off = IdleSettings.Default;
        off.Amount = 0f;
        IdleMotion still = IdleMotionTests.Motion("vector");
        LiftState rest = Lift("vector");
        for (int i = 0; i < 300; i++)
        {
            still.Update(0f, 0, off, Dt);
            rest.Update(still, 0f, 0, off, Dt);
        }
        for (int i = 0; i < rest.Count; i++)
            Assert.Equal(0.5f, rest[i].Load);

        foreach (string ship in new[] { "vector", "blade", "hammer" })
        {
            LiftState lift = Lift(ship);
            Run(IdleMotionTests.Motion(ship), lift, 60f, () =>
            {
                for (int i = 0; i < lift.Count; i++)
                    Assert.InRange(lift[i].Load, 0.12f, 1.25f);
            }, 3);
        }
    }

    // Vector: cada boca a lo suyo, cada 0,55–1,30 s ÷ (0,6 + L), de 0,13–0,22 s
    [Fact]
    public void Vector_EveryMouthPuffsOnItsOwn()
    {
        LiftState lift = Lift("vector");
        var times = Enumerable.Range(0, lift.Count).Select(_ => new List<float>()).ToArray();
        float t = 0f;
        Run(IdleMotionTests.Motion("vector"), lift, 60f, () =>
        {
            t += Dt;
            for (int i = 0; i < lift.Count; i++)
            {
                if (!lift[i].PuffStarted)
                    continue;
                times[i].Add(t);
                Assert.InRange(lift[i].PuffLeft, 0.13f, 0.22f);
            }
        });
        Assert.All(times, mouth =>
        {
            Assert.InRange(mouth.Count, 45, 110);
            Assert.All(mouth.Zip(mouth.Skip(1), (a, b) => b - a), gap => Assert.InRange(gap, 0.55f / 1.85f - 2f * Dt, 1.30f / 0.72f + 2f * Dt));
        });
        Assert.NotEqual(times[0], times[1]);
    }

    [Fact]
    public void Blade_PuffsOnlyOnTheSideItWasGoing()
    {
        IdleMotion motion = IdleMotionTests.Motion("blade");
        LiftState lift = Lift("blade");
        int left = 0, right = 0;
        Run(motion, lift, 120f, () =>
        {
            for (int i = 0; i < lift.Count; i++)
            {
                bool expected = motion.Correction != 0 && MathF.Sign(lift[i].Position.X) == motion.Correction;
                Assert.Equal(expected, lift[i].PuffStarted);
                if (!expected)
                    continue;
                Assert.Equal(0.17f, lift[i].PuffLeft);
                if (motion.Correction > 0) right++; else left++;
            }
        });
        Assert.True(left > 0 && right > 0);
    }

    [Fact]
    public void Hammer_PuffsWithAllItsMouths_WhenItIsLifted()
    {
        IdleMotion motion = IdleMotionTests.Motion("hammer");
        LiftState lift = Lift("hammer");
        Run(motion, lift, 30f, () =>
        {
            for (int i = 0; i < lift.Count; i++)
            {
                Assert.Equal(motion.Lift, lift[i].PuffStarted);
                if (motion.Lift)
                    Assert.Equal(0.95f, lift[i].PuffLeft);
            }
        });
    }

    [Fact]
    public void ADrop_MakesEveryMouthPuff()
    {
        IdleMotion motion = IdleMotionTests.Motion("blade");
        LiftState lift = Lift("blade");
        int drops = 0;
        Run(motion, lift, 30f, () =>
        {
            if (!motion.Drop)
                return;
            drops++;
            for (int i = 0; i < lift.Count; i++)
                Assert.True(lift[i].PuffStarted && lift[i].PuffLeft >= 0.3f);
        }, 3);
        Assert.True(drops > 10);
    }

    // Solo la trasera izquierda, y al 8 %
    [Theory]
    [InlineData(0, 0f, 0f)]
    [InlineData(1, 0f, 0f)]
    [InlineData(2, 0.2f, 0.36f)]
    [InlineData(3, 0.4f, 0.5f)]
    public void OnlyTheRearLeftMouth_FailsWithDamage(int level, float min, float max)
    {
        foreach (string ship in new[] { "vector", "blade", "hammer" })
        {
            LiftState lift = Lift(ship);
            int failed = 0, frames = 0;
            Run(IdleMotionTests.Motion(ship), lift, 120f, () =>
            {
                frames++;
                for (int i = 0; i < lift.Count; i++)
                {
                    if (lift[i].Output == 1f)
                        continue;
                    Assert.Equal("Lift_RL", lift[i].Name);
                    Assert.Equal(0.08f, lift[i].Output);
                    failed++;
                }
            }, level);
            Assert.InRange((float)failed / frames, min, max);
        }
    }

    [Fact]
    public void AtSpeed_NoPuffStarts_AndFxIsZero()
    {
        LiftState lift = Lift("vector");
        Run(IdleMotionTests.Motion("vector"), lift, 20f, () =>
        {
            Assert.Equal(0f, lift.Fx);
            for (int i = 0; i < lift.Count; i++)
                Assert.False(lift[i].Puffing);
        }, 3, 110f);
    }

    [Fact]
    public void Reset_CutsThePuffs_AndKeepsTheLoad()
    {
        IdleMotion motion = IdleMotionTests.Motion("hammer");
        LiftState lift = Lift("hammer");
        for (int i = 0; i < 600 && !lift[0].Puffing; i++)
            Run(motion, lift, 1.5f * Dt, () => { });
        Assert.True(lift[0].Puffing);
        float load = lift[0].Load;
        lift.Reset();
        Assert.False(lift[0].Puffing);
        Assert.Equal(load, lift[0].Load);
    }

    // Una nave futura, con la ficha por defecto: flota con 0, 2 y 8 bocas
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(8)]
    public void ANewShip_FloatsWithTheDefaultProfile_AndAnyMouths(int count)
    {
        var mouths = Enumerable.Range(0, count).Select(i => new HullManifestLift
        {
            Name = $"Lift_{i}",
            Position = new[] { i % 2 == 0 ? -0.8f : 0.8f, -0.1f, i - 3f },
            R = 0.1f,
            SlotRadius = 0.124f
        }).ToList();
        IdleMotion motion = IdleMotionTests.Motion("new");
        var lift = new LiftState(mouths, new Random(1));
        Assert.Equal(count, lift.Count);
        float moved = 0f;
        int puffs = 0;
        Run(motion, lift, 30f, () =>
        {
            moved = MathF.Max(moved, MathF.Abs(motion.Pose.Rise));
            for (int i = 0; i < lift.Count; i++)
            {
                Assert.True(float.IsFinite(lift[i].Load));
                if (lift[i].PuffStarted)
                    puffs++;
            }
        });
        Assert.InRange(moved, 0.02f, 0.05f);
        Assert.Equal(count > 0, puffs > 0);
    }

    [Fact]
    public void AShipWithoutLiftList_HasNoMouths() => Assert.Equal(0, new LiftState(null!, new Random(1)).Count);
}
