using System.Numerics;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Menu;
using Vectory.Rivals;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Cuándo se destruye la nave y qué pasa después (spec docs/naves-13-destruccion.md, 2 y 8; pruebas 1 a 5 y 11 a 13 de 12)
public class DestructionRuleTests
{
    private const float Dt = 1f / 60f;

    private static DestructionRule RuleAfter(float seconds, int level = 3, bool racing = true)
    {
        var rule = new DestructionRule(DestructionSettings.Default);
        for (int i = 0; i < (int)System.MathF.Round(seconds / Dt); i++)
            rule.Step(level, racing, Dt);
        return rule;
    }

    // 1. Fuerte: sí, de lado, de frente, contra otra nave o siniestro (todos son un fuerte que cuenta). Lo demás, no
    [Fact]
    public void Only_a_strong_hit_that_counts_destroys_the_ship()
    {
        Assert.False(RuleAfter(5f).Hit(ImpactLevel.Graze, true, true));
        Assert.False(RuleAfter(5f).Hit(ImpactLevel.Medium, true, true));
        Assert.False(RuleAfter(5f).Hit(ImpactLevel.Strong, false, true));
        DestructionRule rule = RuleAfter(5f);
        Assert.True(rule.Hit(ImpactLevel.Strong, true, true));
        Assert.True(rule.Destroyed);
        // Una vez por carrera
        rule.Step(3, true, Dt);
        Assert.False(rule.Hit(ImpactLevel.Strong, true, true));
        Assert.False(rule.Force(true));
    }

    // 2. El golpe que sube a 3 no destruye; a los 0,9 s tampoco, y a 1 s o más, sí
    [Fact]
    public void It_needs_one_second_at_level_three()
    {
        var damage = new DamageModel(DamageSettings.Default);
        damage.AddPoints(7);
        var rule = new DestructionRule(DestructionSettings.Default);
        rule.Step(damage.Level, true, Dt);
        Assert.False(rule.Hit(ImpactLevel.Strong, true, true));
        damage.AddImpact(ImpactLevel.Strong);
        Assert.Equal(3, damage.Level);
        Assert.False(rule.Hit(ImpactLevel.Strong, true, true));   // otro en el mismo paso

        Assert.False(RuleAfter(5f, level: 2).Hit(ImpactLevel.Strong, true, true));
        Assert.False(RuleAfter(0.9f).Hit(ImpactLevel.Strong, true, true));
        Assert.True(RuleAfter(1f).Hit(ImpactLevel.Strong, true, true));
        Assert.True(RuleAfter(1.1f).Hit(ImpactLevel.Strong, true, true));
    }

    // Con el margen a 0, también hace falta haber llegado al golpe en nivel 3
    [Fact]
    public void Without_margin_the_hit_that_reaches_level_three_still_does_not_destroy()
    {
        DestructionSettings settings = DestructionSettings.Default;
        settings.Margin = 0f;
        var rule = new DestructionRule(settings);
        rule.Step(2, true, Dt);
        Assert.False(rule.Hit(ImpactLevel.Strong, true, true));
        rule.Step(3, true, Dt);
        Assert.True(rule.Hit(ImpactLevel.Strong, true, true));
    }

    // 5. Ni en la previa ni con la carrera terminada, y el tiempo de fuera de la carrera no cuenta
    [Fact]
    public void Only_while_racing()
    {
        Assert.False(RuleAfter(5f).Hit(ImpactLevel.Strong, true, false));
        Assert.False(RuleAfter(5f).Force(false));
        Assert.False(RuleAfter(5f, racing: false).Hit(ImpactLevel.Strong, true, true));
        Assert.True(RuleAfter(0f).Force(true));   // depuración: sin nivel 3
    }

    // La física guarda el golpe fuerte de este paso, y destruirla corta todo lo que la nave hacía
    [Fact]
    public void Destroying_the_ship_leaves_nothing_of_what_it_was_doing()
    {
        var physics = new ShipPhysics();
        ShipTuning tuning = ShipDefinitions.Find("ship_01").Technical;
        ShipPhysicsSettings settings = ShipPhysicsSettings.Default;
        physics.Dynamics.Reset(0.3f, 70f);
        var hit = new CrashImpulse(new Vector2(2f, 2f), new Vector2(-20f, -4f), 50f, ImpactLevel.Strong, 0.1f);
        physics.Hit(hit);
        Assert.Equal(hit, physics.LastStrongHit);
        physics.Destroy();
        Assert.Null(physics.LastStrongHit);
        Assert.Equal(70f, physics.Dynamics.RealSpeed, 0.01f);
        Assert.Equal(default, physics.TakeCameraKick());
        physics.TakeHits();
        Assert.False(physics.Spin.Spinning || physics.Spin.Loose || physics.Spin.Wreck.Active);

        physics.FollowDestroyed(new Vector3(1f, 2f, 3f), new Vector3(10f, 5f, 0f));
        Assert.Equal(new Vector2(10f, 0f), physics.Dynamics.Velocity);
        Assert.Equal(0.3f, physics.Dynamics.Yaw);

        // El de un paso no pasa al siguiente
        physics.Hit(hit);
        physics.BeginStep(default, false, true, tuning, settings, Dt);
        Assert.Null(physics.LastStrongHit);
    }

    // 11. Sin puesto ni resultado, con el cronómetro y las vueltas parados
    [Fact]
    public void A_destroyed_race_has_no_result()
    {
        var tracker = new RaceTracker(1, totalLaps: 1);
        Assert.False(tracker.Destroy());
        Assert.Equal(RaceState.PreStart, tracker.State);
        bool finished = false;
        tracker.RaceFinished += _ => finished = true;
        tracker.Start();
        tracker.Tick(10);
        tracker.CheckpointCrossed(0);
        Assert.True(tracker.Destroy());
        Assert.False(tracker.Destroy());
        tracker.Tick(5);
        tracker.FinishLineCrossed();
        Assert.Equal(RaceState.Destroyed, tracker.State);
        Assert.Equal(10, tracker.TotalTime);
        Assert.False(finished);
        Assert.Null(tracker.Result);
        Assert.Null(tracker.FinalPosition);
        Assert.Null(tracker.BestLapTime);

        tracker.Start();   // 13: otra vez como nueva
        Assert.Equal(RaceState.Running, tracker.State);

        tracker.Tick(1);
        tracker.CheckpointCrossed(0);
        tracker.FinishLineCrossed();
        Assert.Equal(RaceState.Finished, tracker.State);
        Assert.False(tracker.Destroy());
        Assert.Equal(RaceState.Finished, tracker.State);
    }

    // 11. En el informe, la última y sin número
    [Fact]
    public void The_report_gives_no_position_to_a_destroyed_ship()
    {
        string[] lines = RaceReport.Text(new[]
        {
            new RaceReportRow(null, "PLAYER", "—", "VECTOR", 0, 0, null, null, null, 9, 3, null, null, null, null),
            new RaceReportRow(1, "RAZOR", "SPRINTER", "BLADE", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)
        }).Split('\n');
        Assert.Contains("1 RAZOR", lines[1]);
        Assert.Contains("— PLAYER", lines[2]);
    }

    // 12. A los 1,2 s de pararse, con su fundido; una tecla que ya estaba pulsada no elige hasta soltarla
    [Fact]
    public void The_notice_waits_and_ignores_a_held_key()
    {
        var notice = new DestroyedNotice(DestructionSettings.DefaultNoticeDelay);
        Assert.False(notice.Update(0f, 10f));
        Assert.False(notice.Update(1.1f, Dt));
        Assert.False(notice.Accept(true));
        Assert.True(notice.Update(1.2f, Dt));
        Assert.Equal(0f, notice.Opacity);
        for (int i = 0; i < 60; i++)
        {
            Assert.False(notice.Update(1.3f, Dt));
            Assert.False(notice.Accept(true));   // mantenida desde antes
        }
        Assert.Equal(1f, notice.Opacity);
        Assert.False(notice.Accept(false));
        Assert.True(notice.Accept(true));
        Assert.False(notice.Accept(true));       // una vez por pulsación
    }

    // Con el golpe que destruye, los contactos del paso dejan de ser un siniestro en esa nave, y solo en esa
    [Fact]
    public void The_contact_that_destroys_the_ship_is_not_a_wreck()
    {
        var e = new ShipContactEvent(0, 1, ImpactLevel.Strong, true, ContactRole.Rammer, ContactRole.Receiver, 70f, WreckA: true, WreckB: true);
        Assert.False(e.Without(0).WreckA);
        Assert.True(e.Without(0).WreckB);
        Assert.Equal(e, e.Without(2));
    }
}
