using System;
using System.Collections.Generic;
using System.Linq;
using Vectory.Ship;
using Vectory.Test.AudioTests;
using Xunit;
using Xunit.Abstractions;

namespace Vectory.Test.ShipTests;

// Movimiento de la nave parada (spec docs/naves-7-idle.md, 4 y 9, pruebas 1–4, 6 y 7)
public class IdleMotionTests
{
    private const float Dt60 = 1f / 60f;
    private const float Dt144 = 1f / 144f;
    private const float RadToDeg = 180f / MathF.PI;

    private readonly ITestOutputHelper _output;

    public IdleMotionTests(ITestOutputHelper output) => _output = output;

    // La nave nueva es la ficha sin tocar
    internal static IdleProfile Profile(string ship) => ship switch
    {
        "vector" => VectorShip.Definition.Visual.Idle,
        "blade" => BladeShip.Definition.Visual.Idle,
        "hammer" => HammerShip.Definition.Visual.Idle,
        _ => new IdleProfile()
    };

    internal static IdleMotion Motion(string ship, int number = 0) =>
        new(Profile(ship), number, new Random(IdleMotion.SeedFor(number)));

    private static void Run(IdleMotion motion, float seconds, float dt, Action<int>? each = null, float kmh = 0f, int damage = 0)
    {
        int frames = (int)MathF.Round(seconds / dt);
        for (int i = 0; i < frames; i++)
        {
            motion.Update(kmh, damage, IdleSettings.Default, dt);
            each?.Invoke(i);
        }
    }

    private static bool IsFinite(in IdlePose p) => float.IsFinite(p.Rise) && float.IsFinite(p.Lateral) && float.IsFinite(p.Roll)
        && float.IsFinite(p.Pitch) && float.IsFinite(p.Yaw);

    // ---------------------------------------------------------------
    // Cuánto idle hay
    // ---------------------------------------------------------------

    [Theory]
    [InlineData(40f, 140f)]
    [InlineData(20f, 110f)]
    public void Fade_IsFullAtTheStart_AndZeroAtTheEnd(float start, float end)
    {
        Assert.Equal(1f, IdleFade.Target(0f, start, end));
        Assert.Equal(1f, IdleFade.Target(start, start, end));
        Assert.Equal(0.5f, IdleFade.Target((start + end) * 0.5f, start, end), 4);
        Assert.Equal(0f, IdleFade.Target(end, start, end));
        Assert.Equal(0f, IdleFade.Target(700f, start, end));
    }

    [Fact]
    public void DefaultSettings_AreTheSpecSpeeds()
    {
        IdleSettings s = IdleSettings.Default;
        Assert.Equal((40f, 140f, 20f, 110f, 1f), (s.FadeStart, s.FadeEnd, s.FxFadeStart, s.FxFadeEnd, s.Amount));
    }

    [Fact]
    public void Fade_FollowsTheSpeedUp_AndComesBackSlowly()
    {
        var fade = new IdleFade();
        for (float kmh = 0f; kmh <= 150f; kmh += 2f)
        {
            fade.Update(kmh, 40f, 140f, Dt60);
            Assert.Equal(IdleFade.Target(kmh, 40f, 140f), fade.Value);
        }
        Assert.Equal(0f, fade.Value);
        for (int i = 0; i < 35; i++)
            fade.Update(0f, 40f, 140f, 0.01f);
        Assert.Equal(1f - MathF.Exp(-1f), fade.Value, 3);
    }

    // ---------------------------------------------------------------
    // Cada nave
    // ---------------------------------------------------------------

    [Theory]
    [InlineData("vector", -0.08f, 0.08f, 2f)]
    [InlineData("blade", -0.05f, 0.05f, 2.5f)]
    [InlineData("hammer", -0.10f, 0.06f, 2f)]
    [InlineData("new", -0.08f, 0.08f, 2f)]
    public void InAMinute_EveryShipStaysInsideItsMargins(string ship, float low, float high, float degrees)
    {
        float min = 0f, max = 0f, lateral = 0f, angle = 0f;
        for (int number = 0; number < 8; number++)
        {
            IdleMotion motion = Motion(ship, number);
            Run(motion, 60f, Dt60, _ =>
            {
                IdlePose p = motion.Pose;
                min = MathF.Min(min, p.Rise);
                max = MathF.Max(max, p.Rise);
                lateral = MathF.Max(lateral, MathF.Abs(p.Lateral));
                angle = MathF.Max(angle, RadToDeg * MathF.Max(MathF.Abs(p.Roll), MathF.Max(MathF.Abs(p.Pitch), MathF.Abs(p.Yaw))));
            });
        }
        _output.WriteLine($"{ship}: rise {min * 100f:0.0} to {max * 100f:0.0} cm, lateral {lateral * 100f:0.0} cm, angle {angle:0.00} deg");
        Assert.InRange(min, low, 0f);
        Assert.InRange(max, 0.005f, high);
        Assert.InRange(angle, 0.1f, degrees);
    }

    [Theory]
    [InlineData(Dt60)]
    [InlineData(Dt144)]
    public void Blade_CorrectsEvery17To36Seconds_TowardsWhereItWasGoing(float dt)
    {
        for (int number = 0; number < 8; number++)
        {
            IdleMotion motion = Motion("blade", number);
            var times = new List<float>();
            var sides = new HashSet<int>();
            float before = 0f;
            Run(motion, 120f, dt, i =>
            {
                if (motion.Correction != 0)
                {
                    times.Add(i * dt);
                    sides.Add(motion.Correction);
                    // La primera puede llegar aún fundiéndose con la nave quieta
                    if (times.Count > 1)
                        Assert.Equal(motion.Correction, MathF.Sign(before));
                }
                before = motion.Pose.Lateral;
            });
            Assert.All(times.Zip(times.Skip(1), (a, b) => b - a), gap =>
                Assert.InRange(gap, IdleMotion.CorrectionMinTime - 1.5f * dt, IdleMotion.CorrectionMaxTime + 1.5f * dt));
            Assert.InRange(times.Count, 33, 71);
            Assert.Equal(2, sides.Count);
        }
    }

    [Theory]
    [InlineData(Dt60)]
    [InlineData(Dt144)]
    public void Hammer_IsLiftedEvery33Seconds_At62PercentOfTheCycle(float dt)
    {
        for (int number = 0; number < 8; number++)
        {
            IdleMotion motion = Motion("hammer", number);
            var times = new List<float>();
            Run(motion, 60f, dt, i =>
            {
                if (motion.Lift)
                    times.Add((i + 1) * dt);
            });
            Assert.InRange(times.Count, 18, 19);
            Assert.All(times, t =>
            {
                double u = t / IdleMotion.SinkPeriod + IdleMotion.PhaseOf(number);
                Assert.InRange(u - Math.Floor(u), 0.62 - 0.001, 0.62 + 1.5 * dt / IdleMotion.SinkPeriod);
            });
        }
    }

    [Theory]
    [InlineData("vector")]
    [InlineData("hammer")]
    [InlineData("new")]
    public void OnlyShipsWithCorrections_Correct(string ship)
    {
        IdleMotion motion = Motion(ship);
        Run(motion, 30f, Dt60, _ => Assert.Equal(0, motion.Correction));
    }

    // En la parrilla no hay dos a la vez
    [Fact]
    public void TheGrid_HasNoTwoShipsInPhase()
    {
        double[] phases = Enumerable.Range(0, 8).Select(IdleMotion.PhaseOf).OrderBy(p => p).ToArray();
        for (int i = 0; i < phases.Length; i++)
        {
            double next = i + 1 < phases.Length ? phases[i + 1] : phases[0] + 1.0;
            Assert.True(next - phases[i] > 0.05);
        }
    }

    // ---------------------------------------------------------------
    // Reglas comunes
    // ---------------------------------------------------------------

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    [InlineData("new")]
    public void SameSeed_SameMotion(string ship)
    {
        IdleMotion a = Motion(ship, 3);
        IdleMotion b = Motion(ship, 3);
        IdleMotion other = Motion(ship, 4);
        bool differs = false;
        for (int i = 0; i < 1800; i++)
        {
            a.Update(0f, 3, IdleSettings.Default, Dt60);
            b.Update(0f, 3, IdleSettings.Default, Dt60);
            other.Update(0f, 3, IdleSettings.Default, Dt60);
            Assert.Equal(a.Pose, b.Pose);
            differs |= MathF.Abs(a.Pose.Rise - other.Pose.Rise) > 0.005f;
        }
        Assert.True(differs);
    }

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void WithZeroDelta_NothingChanges(string ship)
    {
        IdleMotion paused = Motion(ship, 2);
        IdleMotion straight = Motion(ship, 2);
        for (int i = 0; i < 600; i++)
        {
            paused.Update(0f, 2, IdleSettings.Default, Dt60);
            straight.Update(0f, 2, IdleSettings.Default, Dt60);
            IdlePose before = paused.Pose;
            paused.Update(0f, 2, IdleSettings.Default, 0f);
            Assert.Equal(before, paused.Pose);
            Assert.Equal(straight.Pose, paused.Pose);
        }
    }

    // La pose es la de hoy: ni un bit se suma
    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    [InlineData("new")]
    public void WithAmountZero_ThePoseIsZero(string ship)
    {
        IdleSettings off = IdleSettings.Default;
        off.Amount = 0f;
        IdleMotion motion = Motion(ship, 5);
        for (int i = 0; i < 1200; i++)
        {
            if (i == 600)
                motion.Reset();
            motion.Update(0f, i / 300, off, Dt60);
            Assert.Equal(default, motion.Pose);
        }
        // En vivo: al volver a 1, se mueve
        motion.Update(0f, 0, IdleSettings.Default, Dt60);
        Assert.NotEqual(default, motion.Pose);
    }

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void AtSpeed_ThePoseIsZero(string ship)
    {
        IdleMotion motion = Motion(ship);
        Run(motion, 4f, Dt60);
        for (int kmh = 0; kmh <= 140; kmh++)
            motion.Update(kmh, 0, IdleSettings.Default, Dt60);
        Assert.Equal(default, motion.Pose);
        Run(motion, 5f, Dt60, _ => Assert.Equal(default, motion.Pose), 300f, 3);
    }

    // Lo que cambia de un frame a otro es proporcional a lo que dura: sin saltos, tampoco al recolocar, al cambiar de nave, al
    // subir el daño ni en la salida lanzada
    [Theory]
    [InlineData("vector", Dt60)]
    [InlineData("vector", Dt144)]
    [InlineData("blade", Dt60)]
    [InlineData("blade", Dt144)]
    [InlineData("hammer", Dt60)]
    [InlineData("hammer", Dt144)]
    [InlineData("new", Dt60)]
    [InlineData("new", Dt144)]
    public void ThereAreNoJumps(string ship, float dt)
    {
        const float MaxSpeed = 2.4f;         // m/s, con el tirón del nivel 3 (1,35 m/s) encima
        const float MaxDegreesPerSecond = 45f;
        float speed = 0f, turn = 0f;
        for (int number = 0; number < 4; number++)
        {
            IdleMotion motion = Motion(ship, number);
            int frames = (int)(60f / dt);
            IdlePose last = motion.Pose;
            for (int i = 0; i < frames; i++)
            {
                float t = i * dt;
                float kmh = 0f;
                if (i == frames / 6)
                    motion.Reset();
                if (i == frames / 5)
                    motion.SetProfile(Profile(ship == "blade" ? "hammer" : "blade"));
                if (i == frames / 4)
                    motion.SetProfile(Profile(ship));
                if (i == frames / 3)
                    motion.CarryOver();
                if (i >= frames / 3 && i < frames / 2)
                    kmh = 400f;
                motion.Update(kmh, Math.Min(3, (int)(t / 15f)), IdleSettings.Default, dt);
                IdlePose step = motion.Pose + last * -1f;
                last = motion.Pose;
                Assert.True(IsFinite(last));
                speed = MathF.Max(speed, MathF.Max(MathF.Abs(step.Rise), MathF.Abs(step.Lateral)) / dt);
                turn = MathF.Max(turn, RadToDeg * MathF.Max(MathF.Abs(step.Roll), MathF.Max(MathF.Abs(step.Pitch), MathF.Abs(step.Yaw))) / dt);
            }
        }
        _output.WriteLine($"{ship} at {1f / dt:0} Hz: {speed:0.00} m/s, {turn:0.0} deg/s");
        Assert.InRange(speed, 0f, MaxSpeed);
        Assert.InRange(turn, 0f, MaxDegreesPerSecond);
    }

    [Fact]
    public void Reset_KeepsThePose_UntilTheNextFrame()
    {
        IdleMotion motion = Motion("vector", 1);
        Run(motion, 5.3f, Dt60);
        IdlePose before = motion.Pose;
        motion.Reset();
        Assert.Equal(before, motion.Pose);
    }

    // ThereAreNoJumps admite varios cm por frame: aquí, justo el frame en que se recoloca (quieta) o sale lanzada (400 km/h)
    [Theory]
    [InlineData("vector", 0f)]
    [InlineData("vector", 400f)]
    [InlineData("blade", 0f)]
    [InlineData("blade", 400f)]
    [InlineData("hammer", 0f)]
    [InlineData("hammer", 400f)]
    public void ResetAndFlyingStart_HardlyMoveTheShipOnTheirFirstFrame(string ship, float kmh)
    {
        float shown = 0f;
        for (int k = 1; k <= 20; k++)
        {
            IdleMotion motion = Motion(ship, k % 8);
            Run(motion, 1.3f * k, Dt60);
            IdlePose before = motion.Pose;
            if (kmh > 0f)
                motion.CarryOver();
            else
                motion.Reset();
            motion.Update(kmh, 0, IdleSettings.Default, Dt60);
            IdlePose step = motion.Pose + before * -1f;
            shown = MathF.Max(shown, MathF.Max(MathF.Abs(before.Rise), MathF.Abs(before.Lateral)));
            Assert.InRange(MathF.Abs(step.Rise), 0f, 0.012f);
            Assert.InRange(MathF.Abs(step.Lateral), 0f, 0.012f);
            Assert.InRange(RadToDeg * MathF.Max(MathF.Abs(step.Roll), MathF.Max(MathF.Abs(step.Pitch), MathF.Abs(step.Yaw))), 0f, 0.6f);
        }
        // Había movimiento que perder
        Assert.True(shown > 0.03f, shown.ToString());
    }

    [Theory]
    [InlineData(1e-6f)]
    [InlineData(0.2f)]
    [InlineData(5f)]
    [InlineData(float.NaN)]
    public void OddFrames_StayFinite(float dt)
    {
        foreach (string ship in new[] { "vector", "blade", "hammer", "new" })
        {
            IdleMotion motion = Motion(ship);
            for (int i = 0; i < 500; i++)
            {
                motion.Update(i % 300, 3, IdleSettings.Default, dt);
                Assert.True(IsFinite(motion.Pose));
                Assert.InRange(motion.Pose.Rise, -0.6f, 0.4f);
            }
        }
    }

    // ---------------------------------------------------------------
    // Daño
    // ---------------------------------------------------------------

    [Theory]
    [InlineData(0, 0f, 0f)]
    [InlineData(1, 0f, 0f)]
    [InlineData(2, 2.6f, 5f)]
    [InlineData(3, 0.9f, 2.3f)]
    public void Drops_ComeOnlyWithLevels2And3(int level, float min, float max)
    {
        foreach (string ship in new[] { "vector", "blade", "hammer" })
        {
            IdleMotion motion = Motion(ship, 6);
            var times = new List<float>();
            Run(motion, 120f, Dt60, i =>
            {
                if (motion.Drop)
                    times.Add(i * Dt60);
            }, 0f, level);
            Assert.Equal(level >= 2, times.Count > 0);
            Assert.All(times.Zip(times.Skip(1), (a, b) => b - a), gap => Assert.InRange(gap, min - 1.5f * Dt60, max + 1.5f * Dt60));
        }
    }

    // La escora media es la de su nivel, hacia el lado de la boca que falla (el izquierdo, abajo)
    [Theory]
    [InlineData(1, 0.5f)]
    [InlineData(2, 2.4f)]
    [InlineData(3, 4.6f)]
    public void Damage_LeansTheShipToTheLeft(int level, float degrees)
    {
        IdleMotion motion = Motion("vector");
        Run(motion, 5f, Dt60, null, 0f, level);
        double sum = 0.0;
        int count = 0;
        Run(motion, 120f, Dt60, _ => { sum += motion.Pose.Roll * RadToDeg; count++; }, 0f, level);
        Assert.InRange(sum / count, degrees - 0.15, degrees + 0.15);
    }

    // ---------------------------------------------------------------
    // Ficha
    // ---------------------------------------------------------------

    [Fact]
    public void Profiles_AreTheSpecTable()
    {
        IdleProfile v = Profile("vector"), b = Profile("blade"), h = Profile("hammer");
        Assert.Equal((false, false, 7f, VaporStyle.Puffs, 1f, 98f), (v.Corrections, v.SinkCycle, v.LoadGain, v.VaporStyle, v.VaporSize, v.HumHz));
        Assert.Equal((true, false, 14f, VaporStyle.Correction, 0.75f, 147f), (b.Corrections, b.SinkCycle, b.LoadGain, b.VaporStyle, b.VaporSize, b.HumHz));
        Assert.Equal((false, true, 5f, VaporStyle.Lift, 1.55f, 55f), (h.Corrections, h.SinkCycle, h.LoadGain, h.VaporStyle, h.VaporSize, h.HumHz));
        Assert.Equal(("#36A4FF", "#D9F4FF"), Hex(v));
        Assert.Equal(("#7DFFB0", "#EFFFF4"), Hex(b));
        Assert.Equal(("#FF7A1E", "#FFE6B8"), Hex(h));
    }

    private static (string, string) Hex(IdleProfile p) => (Hex(p.Flame!.Value.Out), Hex(p.Flame!.Value.Core));

    private static string Hex(System.Numerics.Vector3 c) =>
        $"#{(int)MathF.Round(c.X * 255f):X2}{(int)MathF.Round(c.Y * 255f):X2}{(int)MathF.Round(c.Z * 255f):X2}";

    [Fact]
    public void ANewShip_HasVectorsSwayAt60Percent_AndTheColoursOfItsNozzles()
    {
        IdleProfile p = Profile("new");
        Assert.Equal((false, false, 8f, VaporStyle.Puffs, 1f, 98f), (p.Corrections, p.SinkCycle, p.LoadGain, p.VaporStyle, p.VaporSize, p.HumHz));
        IdleWave[] vector = Profile("vector").Sway.Roll;
        for (int i = 0; i < vector.Length; i++)
            Assert.Equal(vector[i] with { Amplitude = vector[i].Amplitude * 0.6f }, p.Sway.Roll[i]);
        Assert.Equal(new IdleFlameColors(ThrusterColors.Industrial.Out, ThrusterColors.Industrial.Core), p.FlameWith(ThrusterColors.Industrial));
        Assert.Equal(p, IdleProfile.Default with { Sway = p.Sway });
    }

    // ---------------------------------------------------------------
    // Cuándo se escribe el casco de un rival
    // ---------------------------------------------------------------

    private static readonly IdlePose SomePose = new(0.03f, -0.01f, 0.02f, -0.01f, 0.005f);

    [Theory]
    [InlineData(0f)]
    [InlineData(10f)]
    [InlineData(500f)]
    public void EqualPoses_AreNotAVisibleChange(float distance)
    {
        Assert.False(IdlePose.IsVisibleChange(default, default, distance));
        Assert.False(IdlePose.IsVisibleChange(SomePose, SomePose, distance));
    }

    // Aunque sea un resto que de lejos no se ve: la nave quieta tiene que quedar quieta de verdad
    [Theory]
    [InlineData(0f)]
    [InlineData(10f)]
    [InlineData(5000f)]
    public void GoingBackToStill_IsAlwaysAVisibleChange(float distance)
    {
        Assert.True(IdlePose.IsVisibleChange(SomePose, default, distance));
        Assert.True(IdlePose.IsVisibleChange(new IdlePose(1e-5f, 0f, 0f, 0f, 0f), default, distance));
    }

    // Cada eje por separado: 1 cm (o 0,003 rad, 1 cm en las puntas) se ve a 10 m y no a 100 m
    [Theory]
    [InlineData(0.01f, 0f, 0f, 0f, 0f)]
    [InlineData(0f, -0.01f, 0f, 0f, 0f)]
    [InlineData(0f, 0f, 0.003f, 0f, 0f)]
    [InlineData(0f, 0f, 0f, -0.003f, 0f)]
    [InlineData(0f, 0f, 0f, 0f, 0.003f)]
    public void TheFartherTheShip_TheBiggerTheChangeHasToBe(float rise, float lateral, float roll, float pitch, float yaw)
    {
        IdlePose to = SomePose + new IdlePose(rise, lateral, roll, pitch, yaw);
        Assert.True(IdlePose.IsVisibleChange(SomePose, to, 10f));
        Assert.False(IdlePose.IsVisibleChange(SomePose, to, 100f));
    }

    // Como lo usa RivalShip: se compara con lo último escrito, no con el frame anterior, así que lo pequeño se acumula
    [Fact]
    public void SmallStepsAddUp_UntilTheHullIsWritten()
    {
        const float Distance = 50f;   // umbral: 2 cm
        const float Step = 0.003f;
        IdlePose shown = SomePose, pose = SomePose;
        int writes = 0;
        for (int i = 0; i < 70; i++)
        {
            IdlePose last = pose;
            pose += new IdlePose(Step, 0f, 0f, 0f, 0f);
            Assert.False(IdlePose.IsVisibleChange(last, pose, Distance));
            if (IdlePose.IsVisibleChange(shown, pose, Distance))
            {
                shown = pose;
                writes++;
            }
            Assert.InRange(pose.Rise - shown.Rise, 0f, 0.02f + 1e-4f);
        }
        Assert.InRange(writes, 9, 11);
    }

    [Fact]
    public void Updating_DoesNotAllocate()
    {
        IdleMotion[] motions = { Motion("vector", 0), Motion("blade", 1), Motion("hammer", 2), Motion("new", 3) };
        LiftState[] lifts = motions.Select((_, i) => LiftStateTests.Lift(i % 3 == 0 ? "vector" : i % 3 == 1 ? "blade" : "hammer")).ToArray();
        int frame = 0;
        void Step()
        {
            frame++;
            for (int i = 0; i < motions.Length; i++)
            {
                if (frame % 500 == 0)
                {
                    motions[i].Reset();
                    lifts[i].Reset();
                }
                float kmh = frame % 900 > 800 ? 200f : 0f;
                motions[i].Update(kmh, 3, IdleSettings.Default, Dt60);
                lifts[i].Update(motions[i], kmh, 3, IdleSettings.Default, Dt60);
            }
        }
        JitWarmup.Run(Step);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++)
            Step();
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
