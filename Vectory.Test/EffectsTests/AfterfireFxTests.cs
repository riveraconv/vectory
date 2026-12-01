using System;
using Vectory.Audio;
using Vectory.Effects;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Bola de fuego del petardeo (spec docs/sonido-2b-petardeo-bola-fuego.md, 7: pruebas 1–7)
public class AfterfireFxTests
{
    private const float Dt = 1f / 60f;
    private static readonly GasBrakeSettings Sound = new();

    private static GasBrakeInput Input(bool gas) => new() { Gas = gas, SpeedRatio = 1f, Nozzles = 2 };

    // Eventos que sueltan el gas y dan un golpe en el primer frame posible
    private sealed class Driver
    {
        public readonly GasBrakeEvents Events = new();
        private readonly SynthRandom _rng = new(5);

        // Avanza un frame soltando el gas tras pisarlo; devuelve si hubo golpe
        public bool Step(AfterfireFx fx, bool low = false)
        {
            Events.Update(Dt, Input(false), Sound, _rng);
            fx.Update(Dt, Events, low);
            return Events.HasPop;
        }

        public void Press()
        {
            Events.Update(Dt, Input(true), Sound, _rng);
        }

        // Hasta el siguiente golpe (y el pedal se vuelve a pisar y soltar si hace falta)
        public void NextPop(AfterfireFx fx, bool low = false)
        {
            for (int tries = 0; tries < 50; tries++)
            {
                Press();
                for (int i = 0; i < 60; i++)
                    if (Step(fx, low))
                        return;
            }
            throw new Xunit.Sdk.XunitException("sin golpe");
        }
    }

    private static int Newest(AfterfireFx fx)
    {
        for (int i = 0; i < AfterfireFx.Max; i++)
            if (fx.Burst(i).Alive && fx.Burst(i).Age == 0f)
                return i;
        return -1;
    }

    // 1
    [Fact]
    public void A_pop_makes_a_ball_a_flash_and_a_reflection_at_its_nozzle_with_its_strength()
    {
        var fx = new AfterfireFx(1);
        var d = new Driver();
        d.NextPop(fx);
        AfterfireBurst b = fx.Burst(Newest(fx));
        AfterfireSettings s = fx.Settings;
        Assert.Equal(d.Events.Pop.Nozzle, b.Nozzle);
        Assert.Equal(d.Events.Pop.Strength, b.Strength);
        Assert.InRange(b.Seed, 0f, 50f);
        Assert.True(AfterfireFx.BallStrength(b, s) > 0f);
        Assert.True(AfterfireFx.FlashIntensity(b, s) > 0f);
        Assert.True(AfterfireFx.ReflectionIntensity(b, s) > 0f);
    }

    private static AfterfireBurst At(float age, float a = 1f) =>
        new() { Alive = true, Age = age, Strength = a, Reflection = true };

    // 2
    [Theory]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void The_ball_opens_from_03_to_115_and_goes_at_02_s(float a)
    {
        var s = new AfterfireSettings();
        Assert.Equal(0.3f * (0.7f + 0.3f * a), AfterfireFx.BallRadius(At(0f, a), s), 4);
        Assert.Equal(1.15f * (0.7f + 0.3f * a), AfterfireFx.BallRadius(At(0.2f, a), s), 4);
        Assert.True(AfterfireFx.BallAlive(At(0.19f), s));
        Assert.False(AfterfireFx.BallAlive(At(0.2f), s));
        Assert.Equal(0f, AfterfireFx.BallStrength(At(0.2f), s));
    }

    // 3
    [Fact]
    public void The_flash_starts_at_096_m_ends_at_e_minus_4_and_goes_at_012_s()
    {
        var s = new AfterfireSettings();
        Assert.Equal(0.96f, AfterfireFx.FlashSide(At(0f), s), 4);
        Assert.Equal(MathF.Exp(-4f), AfterfireFx.FlashFade(At(0.12f), s), 5);
        Assert.True(AfterfireFx.FlashIntensity(At(0.11f), s) > 0f);
        Assert.Equal(0f, AfterfireFx.FlashIntensity(At(0.12f), s));
    }

    // 4
    [Fact]
    public void The_reflection_goes_at_025_s_and_is_not_born_on_low_or_switched_off()
    {
        var s = new AfterfireSettings();
        Assert.True(AfterfireFx.ReflectionIntensity(At(0.24f), s) > 0f);
        Assert.Equal(0f, AfterfireFx.ReflectionIntensity(At(0.25f), s));

        var low = new AfterfireFx(1);
        new Driver().NextPop(low, low: true);
        AfterfireBurst b = low.Burst(Newest(low));
        Assert.False(b.Reflection);
        Assert.Equal(0f, AfterfireFx.ReflectionIntensity(b, low.Settings));
        Assert.True(AfterfireFx.BallStrength(b, low.Settings) > 0f);

        var off = new AfterfireFx(1);
        off.Settings.Reflection = false;
        new Driver().NextPop(off);
        Assert.False(off.Burst(Newest(off)).Reflection);
    }

    // 5
    [Fact]
    public void With_eight_pops_in_a_row_there_are_never_more_than_six_balls()
    {
        var fx = new AfterfireFx(1);
        var events = new GasBrakeEvents();
        var rng = new SynthRandom(3);
        // Ritmo al máximo: un golpe en cada frame
        var settings = new GasBrakeSettings { PopRate = 1000f };
        events.Update(Dt, Input(true), settings, rng);
        int pops = 0;
        while (pops < 8)
        {
            events.Update(Dt, Input(false), settings, rng);
            fx.Update(Dt, events, false);
            if (events.HasPop)
                pops++;
            Assert.True(fx.AliveBalls() <= 6);
        }
        Assert.Equal(6, fx.AliveBalls());
        // La más vieja se recicló: ninguna pasa de 6 frames
        for (int i = 0; i < AfterfireFx.Max; i++)
            Assert.True(fx.Burst(i).Age < 6 * Dt);
    }

    // 6
    [Fact]
    public void Respawning_leaves_nothing()
    {
        var fx = new AfterfireFx(1);
        new Driver().NextPop(fx);
        fx.Reset();
        for (int i = 0; i < AfterfireFx.Max; i++)
            Assert.False(fx.Burst(i).Alive);
    }

    // 7
    [Fact]
    public void Paused_nothing_moves()
    {
        var fx = new AfterfireFx(1);
        new Driver().NextPop(fx);
        int i = Newest(fx);
        fx.Update(0f, new GasBrakeEvents(), false);
        Assert.Equal(0f, fx.Burst(i).Age);
        Assert.True(fx.Burst(i).Alive);
    }

    // Se van del todo cuando se apaga lo último (el reflejo)
    [Fact]
    public void A_burst_dies_after_its_last_part()
    {
        var fx = new AfterfireFx(1);
        new Driver().NextPop(fx);
        int i = Newest(fx);
        var none = new GasBrakeEvents();
        for (int k = 0; k < 14; k++)
            fx.Update(Dt, none, false);
        Assert.True(fx.Burst(i).Alive);   // 0,233 s: el reflejo sigue
        for (int k = 0; k < 2; k++)
            fx.Update(Dt, none, false);
        Assert.False(fx.Burst(i).Alive);
    }
}
