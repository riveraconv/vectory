using Vectory.Audio;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.AudioTests;

// Golpes sin metralleta (spec docs/sonido-8-choques.md, 5; pruebas 12–15, 17 y 18)
public class CollisionSoundGateTests
{
    private const HitSoundLevel M = HitSoundLevel.Medium, S = HitSoundLevel.Strong;

    // Prueba 12
    [Fact]
    public void Ten_medium_barrier_hits_in_1_s_sound_twice()
    {
        var gate = new CollisionSoundGate();
        int sounds = 0;
        double first = -1, second = -1;
        for (int i = 0; i < 10; i++)
        {
            double t = i * 0.1;
            if (gate.Barrier(1, M, t, 10).Play)
            {
                sounds++;
                if (first < 0) first = t; else second = t;
            }
        }
        Assert.Equal(2, sounds);
        Assert.Equal(0, first);
        Assert.True(second >= 0.6 - 1e-9);
    }

    // Prueba 13
    [Fact]
    public void A_strong_after_a_medium_sounds_but_not_a_medium_after_a_strong()
    {
        var gate = new CollisionSoundGate();
        Assert.True(gate.Barrier(0, M, 0, 0).Play);
        HitSoundDecision strong = gate.Barrier(0, S, 0.2, 0);
        Assert.True(strong.Play);
        Assert.Equal(S, strong.Level);
        Assert.False(gate.Barrier(0, S, 0.3, 0).Play);   // la ventana empezó de nuevo con el fuerte
        Assert.Equal(1, gate.Sounding(0.3));              // el fuerte, en la misma voz que el medio

        var other = new CollisionSoundGate();
        Assert.True(other.Barrier(0, S, 0, 0).Play);
        Assert.False(other.Barrier(0, M, 0.2, 0).Play);
        Assert.False(other.Barrier(0, S, 0.4, 0).Play);
    }

    [Fact]
    public void A_strong_after_a_medium_between_ships_cuts_the_medium_that_sounded_in_another_ship()
    {
        var gate = new CollisionSoundGate();
        HitSoundDecision medium = gate.Ships(2, 3, 2, M, 0, 10, 12);
        Assert.Equal(2, medium.Ship);
        HitSoundDecision strong = gate.Ships(2, 3, 3, S, 0.1, 10, 12);
        Assert.True(strong.Play);
        Assert.Equal(3, strong.Ship);
        Assert.True(strong.CutShip == 2 || strong.CutShip2 == 2);
        Assert.Equal(1, gate.Sounding(0.1));
    }

    // Prueba 14
    [Fact]
    public void A_barrier_hit_and_a_ship_hit_at_once_both_sound()
    {
        var gate = new CollisionSoundGate();
        Assert.True(gate.Barrier(0, M, 0, 0).Play);
        Assert.True(gate.Ships(0, 4, 4, M, 0, 0, 5).Play);
        Assert.Equal(2, gate.Sounding(0));
    }

    // Prueba 15 (spec 1.1: con tu nave en la pareja, suena en la tuya aunque te embistan)
    [Fact]
    public void A_ship_hit_sounds_once_in_the_rammer_and_the_window_counts_for_both()
    {
        var gate = new CollisionSoundGate();
        HitSoundDecision d = gate.Ships(2, 5, 5, M, 0, 30, 40);
        Assert.True(d.Play);
        Assert.Equal(5, d.Ship);
        Assert.Equal(1, gate.Sounding(0));
        Assert.False(gate.Ships(2, 6, 6, M, 0.3, 30, 50).Play);   // la ventana de la 2
        Assert.False(gate.Ships(5, 7, 7, M, 0.3, 40, 50).Play);   // la de la 5
        Assert.True(gate.Ships(6, 7, 7, M, 0.3, 50, 50).Play);    // otra pareja

        var mutual = new CollisionSoundGate();
        Assert.Equal(3, mutual.Ships(3, 6, -1, S, 0, 10, 10).Ship);

        var yours = new CollisionSoundGate();
        HitSoundDecision rammed = yours.Ships(0, 4, 4, S, 0, 0, 3);
        Assert.True(rammed.Play);
        Assert.Equal(0, rammed.Ship);
    }

    // Prueba 17
    [Fact]
    public void Six_hits_at_once_sound_four_and_yours_is_among_them()
    {
        var gate = new CollisionSoundGate();
        int sounds = 0;
        for (int ship = 1; ship <= 6; ship++)
            if (gate.Barrier(ship, M, 0, ship * 10).Play)
                sounds++;
        Assert.Equal(4, sounds);
        Assert.Equal(4, gate.Sounding(0));

        HitSoundDecision yours = gate.Barrier(0, M, 0, 0);
        Assert.True(yours.Play);
        Assert.Equal(4, yours.CutShip);   // el rival más lejano de los que suenan (1–4)
        Assert.Equal(4, gate.Sounding(0));

        // Un rival más cerca que el más lejano que suena lo sustituye; uno más lejos no suena
        HitSoundDecision near = gate.Barrier(7, M, 0, 5);
        Assert.True(near.Play);
        Assert.Equal(3, near.CutShip);
        Assert.False(gate.Barrier(8, M, 0, 100).Play);
    }

    [Fact]
    public void A_voice_stops_counting_when_its_buffer_ends()
    {
        var gate = new CollisionSoundGate();
        for (int ship = 1; ship <= 4; ship++)
            gate.Barrier(ship, M, 0, 10);
        Assert.False(gate.Barrier(5, M, 1, 50).Play);
        Assert.True(gate.Barrier(5, M, CollisionGenerator.Seconds(HitSoundKind.Barrier, M) + 0.01, 50).Play);
    }

    // Prueba 18
    [Fact]
    public void A_hit_that_does_not_count_by_the_0_3_s_wait_does_not_sound()
    {
        Assert.False(CollisionSoundGate.TryLevel(false, ImpactLevel.Medium, out _));
        Assert.False(CollisionSoundGate.TryLevel(true, ImpactLevel.Graze, out _));
        Assert.True(CollisionSoundGate.TryLevel(true, ImpactLevel.Medium, out HitSoundLevel m));
        Assert.Equal(M, m);
        Assert.True(CollisionSoundGate.TryLevel(true, ImpactLevel.Strong, out HitSoundLevel s));
        Assert.Equal(S, s);
    }

    [Fact]
    public void A_respawn_resets_the_window_and_frees_the_voices()
    {
        var gate = new CollisionSoundGate();
        gate.Barrier(0, M, 0, 0);
        gate.Ships(0, 2, 2, M, 0, 0, 5);
        gate.ResetShip(0);
        Assert.Equal(0, gate.Sounding(0.1));
        Assert.True(gate.Barrier(0, M, 0.1, 0).Play);
    }
}
