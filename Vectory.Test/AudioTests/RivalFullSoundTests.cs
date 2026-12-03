using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Rivales con sonido completo (spec docs/sonido-5-rivales-completos.md, 12): núcleo 2, gas y freno retenidos, bajón al
// soltar, capas y Doppler
public class RivalFullSoundTests
{
    private const double Sr = 44100;
    private const int N = EngineSynth.BlockSize;

    public static TheoryData<string> Ships => new() { "ship_01", "ship_02", "ship_03" };

    private static RivalEngineSynth NewRival(string ship = "ship_01", float s = 0.6f, bool gas = true, float distance = 10f,
        int seed = 9) =>
        new(Sr, seed, 1.0, CoreCatalog.For(ship)) { SpeedRatio = s, Accelerate = gas, Distance = distance };

    private static float[] Run(RivalEngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

    // 1
    [Fact]
    public void Each_rival_has_the_core_2_voice_of_its_ship()
    {
        Assert.Equal(AntiGravVoice.Kick, NewRival("ship_01").AntiGrav.Core.AntiGrav);
        Assert.Equal(AntiGravVoice.KickDouble, NewRival("ship_02").AntiGrav.Core.AntiGrav);
        Assert.Equal(AntiGravVoice.KickBody, NewRival("ship_03").AntiGrav.Core.AntiGrav);
    }

    // 2
    [Fact]
    public void The_doppler_raises_the_core_2_pitch_by_the_same_factor()
    {
        RivalEngineSynth still = NewRival(), closing = NewRival();
        closing.DopplerTarget = 1.2f;
        Run(still, 2);
        Run(closing, 2);
        Assert.Equal(1.2, closing.AntiGrav.PitchRate / still.AntiGrav.PitchRate, 3);
    }

    [Fact]
    public void The_detune_also_moves_the_core_2()
    {
        var a = new RivalEngineSynth(Sr, 9, 1.0) { SpeedRatio = 0.6f, Accelerate = true, Distance = 10f };
        var b = new RivalEngineSynth(Sr, 9, 1.05) { SpeedRatio = 0.6f, Accelerate = true, Distance = 10f };
        Run(a, 2);
        Run(b, 2);
        Assert.Equal(1.05, b.AntiGrav.PitchRate / a.AntiGrav.PitchRate, 3);
    }

    [Theory]
    [InlineData(1f, 1.3, 1.3)]
    [InlineData(0f, 1.3, 1)]
    [InlineData(0.5f, 1.3, 1.15)]
    [InlineData(2f, 1.4, 1.6)]
    [InlineData(2f, 0.7, 0.6)]
    public void The_doppler_amount_scales_the_real_doppler(float amount, double real, double expected)
    {
        Assert.Equal(expected, RivalEngineSynth.ScaledDoppler(real, amount), 6);
    }

    // 3: con las mismas entradas, bajada, frenada, parada y ciclos como en tu nave, escalados con la punta del rival
    [Theory]
    [InlineData("ship_01", 396f)]
    [InlineData("ship_02", 411.8f)]
    [InlineData("ship_03", 372.2f)]
    public void The_rival_core_2_moves_like_the_one_of_your_ship(string ship, float top)
    {
        RivalEngineSynth rival = NewRival(ship, 0f, false);
        rival.TopKmh = top;
        rival.GasHold = 0f;
        rival.BrakeHold = 0f;
        var own = new EngineSynth(Sr, 9, CoreCatalog.For(ship)) { TopKmh = top };
        var a = new float[N];
        var b = new float[N];
        for (int i = 0; i < (int)(12 * Sr / N); i++)
        {
            double t = i * N / Sr;
            float s = (float)Math.Min(1, t / 5);
            bool gas = t < 6 || t > 9;
            bool brake = t > 7 && t < 8;
            rival.SpeedRatio = own.SpeedRatio = t < 10 ? s : 0f;
            rival.Accelerate = own.Accelerate = gas;
            rival.Brake = own.Brake = brake;
            rival.Mix(a, N);
            own.Mix(b, N);
            Assert.Equal(own.AntiGrav.Drop, rival.AntiGrav.Drop, 9);
            Assert.Equal(own.AntiGrav.Braking, rival.AntiGrav.Braking, 9);
            Assert.Equal(own.AntiGrav.In, rival.AntiGrav.In, 9);
            Assert.Equal(own.AntiGrav.CycleRate, rival.AntiGrav.CycleRate, 9);
        }
    }

    [Fact]
    public void The_rival_core_2_fades_out_when_stopped_and_near_the_top()
    {
        RivalEngineSynth rival = NewRival(s: 0f);
        Run(rival, 2);
        Assert.True(rival.AntiGrav.Gain < 1e-4);
        rival.SpeedRatio = 0.5f;
        Run(rival, 2);
        Assert.True(rival.AntiGrav.Gain > 0.5);
        rival.SpeedRatio = 1f;
        Run(rival, 2);
        Assert.True(rival.AntiGrav.Gain < 1e-3);
    }

    [Fact]
    public void The_rival_core_2_volume_is_087_of_your_ship_without_cockpit()
    {
        var r = new EngineRecipe();
        RivalEngineSynth rival = NewRival(s: 0.5f);
        Run(rival, 3);
        double expected = 0.87 * AntiGravMath.Gain(1, 0.5 * 396, 396, 1, 1, rival.AntiGrav.In, false, r);
        Assert.Equal(expected, rival.AntiGrav.Gain, 3);
        Assert.Equal(AntiGravMath.Cutoff(1, 0.5, false, r), rival.AntiGrav.Cutoff, 0);
    }

    // Gas y freno retenidos (decisión del usuario en la etapa 0)
    [Fact]
    public void Gas_pulses_shorter_than_the_hold_count_as_gas()
    {
        RivalEngineSynth rival = NewRival(s: 0.7f);
        var block = new float[N];
        // Pulsos como los de la IA: 4 pasos de física con gas y 1 sin él
        for (int i = 0; i < (int)(3 * Sr / N); i++)
        {
            rival.Accelerate = (int)(i * N / Sr * 60) % 5 != 4;
            rival.Mix(block, N);
            Assert.True(rival.HeldGas);
        }
        Assert.True(rival.AntiGrav.Drop < 1e-3);
        Assert.True(rival.Unload < 1e-3);
        Assert.Equal(1, rival.PitchDip, 6);

        rival.Accelerate = false;
        Run(rival, 0.2);
        Assert.True(rival.HeldGas);
        Run(rival, 0.1);
        Assert.False(rival.HeldGas);
    }

    [Fact]
    public void Brake_pulses_keep_braking_until_the_hold_runs_out()
    {
        RivalEngineSynth rival = NewRival(s: 0.7f, gas: false);
        var block = new float[N];
        // Un pulso de 3 pasos de física cada 0,25 s
        for (int i = 0; i < (int)(2 * Sr / N); i++)
        {
            rival.Brake = (i * N / Sr) % 0.25 < 0.05;
            rival.Mix(block, N);
            if (i * N / Sr > 0.05)
                Assert.True(rival.HeldBrake);
        }
        Assert.True(rival.AntiGrav.Braking > 0.9);
        rival.Brake = false;
        Run(rival, 0.4);
        Assert.False(rival.HeldBrake);
    }

    [Fact]
    public void With_no_hold_the_inputs_go_straight_through()
    {
        var hold = new RivalDriveHold();
        hold.Update(0.003, true, true, 0, 0);
        Assert.True(hold.Gas && hold.Brake);
        hold.Update(0.003, false, false, 0, 0);
        Assert.False(hold.Gas || hold.Brake);
    }

    // 2.4: el bajón de vueltas al soltar, el de tu nave
    [Fact]
    public void The_rival_pitch_dips_when_it_lifts()
    {
        RivalEngineSynth rival = NewRival(s: 0.8f);
        Run(rival, 2);
        double withGas = rival.Rate;
        rival.Accelerate = false;
        Run(rival, 2);
        var gb = new GasBrakeSettings();
        Assert.Equal(CoreMath.RevDip(1, 0.8 * 396, 396, gb.RevDipAmount), rival.PitchDip, 2);
        Assert.Equal(CoreMath.PitchRate(0.8 * 396, 396, rival.Gas, 0, rival.Recipe) * rival.PitchDip, rival.Rate, 3);
        Assert.True(rival.Rate < withGas);

        rival.GasBrake = new GasBrakeSettings { RevDip = false };
        Run(rival, 1);
        Assert.Equal(1, rival.PitchDip);
    }

    // 8: lejos, silencio, pero la conducción sigue avanzando
    [Fact]
    public void A_far_rival_keeps_its_drive_moving_without_sound()
    {
        RivalEngineSynth rival = NewRival(s: 0.6f, distance: 401f);
        foreach (float v in Run(rival, 1))
            Assert.Equal(0f, v);
        Assert.True(rival.Gas > 0.99);
        Assert.True(rival.AntiGrav.In > 0.99);
        Assert.Equal(0, rival.AntiGrav.Gain);
        rival.Accelerate = false;
        Run(rival, 3);
        Assert.True(rival.Gas < 0.01);
        Assert.True(rival.AntiGrav.Drop > 0.99);
    }

    // 9
    [Fact]
    public void A_respawn_drops_the_rival_drive_and_its_core_2_drop()
    {
        RivalEngineSynth rival = NewRival(s: 0.6f, gas: false);
        rival.Brake = true;
        Run(rival, 2);
        rival.ResetDrive();
        Assert.Equal((0.0, 0.0, 0.0), (rival.Gas, rival.Boost, rival.Unload));
        Assert.False(rival.HeldGas || rival.HeldBrake);
        Assert.Equal((0.0, 0.0), (rival.AntiGrav.Drop, rival.AntiGrav.Braking));
    }

    // 11
    [Theory]
    [MemberData(nameof(Ships))]
    public void A_rival_with_everything_on_does_not_allocate(string ship)
    {
        RivalEngineSynth rival = NewRival(ship, 0.5f);
        rival.RelativeSpeed = 40f;
        rival.DopplerTarget = 1.2f;
        var output = new float[512];
        int w = 0;
        JitWarmup.Run(() => { w++; rival.Accelerate = w % 50 < 25; rival.Brake = w % 70 > 60; rival.Mix(output, output.Length); });
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            rival.Accelerate = i % 50 < 25;
            rival.Brake = i % 70 > 60;
            rival.BoostActive = i % 90 > 80;
            rival.Distance = i % 100 < 95 ? 10f : 500f;
            rival.Mix(output, output.Length);
        }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // 12: una capa a 0 no se calcula
    [Fact]
    public void Layers_at_zero_are_not_computed()
    {
        RivalEngineSynth rival = NewRival(s: 0.5f);
        rival.AntiGravLayer = 0f;
        Run(rival, 2);
        Assert.Equal(0, rival.AntiGrav.Gain);

        RivalEngineSynth mute = NewRival(s: 0.5f);
        mute.CoreLayer = mute.ThrustLayer = mute.AntiGravLayer = mute.PassLayer = mute.KickLayer = 0f;
        mute.SignatureLayer = mute.EventsLayer = 0f;
        mute.RelativeSpeed = 60f;
        mute.Distance = 3f;
        foreach (float v in Run(mute, 1))
            Assert.Equal(0f, v);
    }

    // 13
    [Theory]
    [MemberData(nameof(Ships))]
    public void A_rival_from_0_to_496_kmh_is_finite_and_bounded(string ship)
    {
        foreach (bool gas in new[] { false, true })
        {
            foreach (bool brake in new[] { false, true })
            {
                for (double kmh = 0; kmh <= 496; kmh += 62)
                {
                    RivalEngineSynth rival = NewRival(ship, (float)(kmh / 396), gas, 2f, 13);
                    rival.Brake = brake;
                    rival.BoostActive = gas && kmh > 300;
                    rival.DopplerTarget = 1.6f;
                    rival.RelativeSpeed = 80f;
                    foreach (float v in Run(rival, 0.4))
                    {
                        Assert.False(float.IsNaN(v));
                        Assert.InRange(v, -1f, 1f);
                    }
                }
            }
        }
    }

    // ---- Etapa 2: golpe al retomar el gas ----

    // Avanza bloque a bloque y cuenta los golpes que empiezan
    private static int Starts(RivalEngineSynth rival, double seconds)
    {
        var block = new float[N];
        int starts = 0;
        for (int i = 0; i < (int)Math.Round(seconds * Sr / N); i++)
        {
            rival.Mix(block, N);
            if (rival.GasKick.HasStart)
                starts++;
        }
        return starts;
    }

    // 4
    [Fact]
    public void A_rival_kicks_once_when_it_presses_from_standstill()
    {
        RivalEngineSynth rival = NewRival(s: 0f, gas: false);
        Assert.Equal(0, Starts(rival, 0.5));
        rival.Accelerate = true;
        Assert.Equal(1, Starts(rival, 0.05));
        Assert.True(rival.Kick.Active);
        Assert.False(rival.GasKick.StartIsBoost);
        Assert.Equal(0, Starts(rival, 3));
    }

    [Fact]
    public void A_rival_kicks_after_a_full_lift_but_not_after_a_short_one()
    {
        RivalEngineSynth rival = NewRival(s: 0.6f);
        Assert.Equal(1, Starts(rival, 2));   // nace pisando con g = 0: golpe
        // Suelta 0,5 s: retenido 0,25 s, g no baja del 5 %
        rival.Accelerate = false;
        Starts(rival, 0.5);
        Assert.True(rival.Gas >= 0.05);
        rival.Accelerate = true;
        Assert.Equal(0, Starts(rival, 1));
        // Suelta del todo
        rival.Accelerate = false;
        Starts(rival, 4);
        Assert.True(rival.Gas < 0.05);
        rival.Accelerate = true;
        Assert.Equal(1, Starts(rival, 0.05));
    }

    [Fact]
    public void A_rival_gives_a_long_kick_when_it_boosts_above_60_kmh()
    {
        RivalEngineSynth rival = NewRival(s: 0.5f);
        Starts(rival, 2);
        rival.BoostActive = true;
        Assert.Equal(1, Starts(rival, 0.05));
        Assert.True(rival.GasKick.StartIsBoost);
        var gb = new GasBrakeSettings();
        Assert.Equal(gb.KickDuration * gb.KickBoostDuration, rival.Kick.Duration, 6);

        RivalEngineSynth slow = NewRival(s: 50f / 396);
        Starts(slow, 2);
        slow.BoostActive = true;
        Assert.Equal(0, Starts(slow, 0.5));
    }

    [Fact]
    public void Releasing_before_the_peak_cuts_the_rival_kick_without_pop()
    {
        RivalEngineSynth rival = NewRival(s: 0f, gas: false);
        Starts(rival, 0.2);
        rival.Accelerate = true;
        Starts(rival, 0.3);
        rival.Accelerate = false;
        Starts(rival, 0.35);   // el retenido suelta a los 0,25 s
        Assert.True(rival.Kick.Cutting || !rival.Kick.Active);
        Starts(rival, 1.5);
        Assert.False(rival.Kick.Active);
        Assert.Equal(0, rival.Pops.Active);
    }

    [Fact]
    public void A_rival_kick_pops_at_its_peak()
    {
        RivalEngineSynth rival = NewRival(s: 0f, gas: false);
        Starts(rival, 0.2);
        rival.Accelerate = true;
        Starts(rival, 1.0);
        Assert.Equal(0, rival.Pops.Active);
        Starts(rival, 0.2);
        Assert.Equal(1, rival.Pops.Active);
    }

    // 5
    [Fact]
    public void The_rival_kick_peaks_at_087_of_your_ship_kick()
    {
        RivalEngineSynth rival = NewRival(s: 0f, gas: false);
        rival.GasBrake = new GasBrakeSettings { KickVolume = 1.7f };
        Starts(rival, 0.2);
        rival.Accelerate = true;
        Starts(rival, 0.05);
        var own = new EngineSynth(Sr, 9) { GasBrake = new GasBrakeSettings { KickVolume = 1.7f } };
        own.StartKick(false);
        Assert.Equal(own.Kick.Amplitude, rival.Kick.Amplitude, 9);
        Assert.Equal(0.87, rival.KickGain, 9);
        rival.KickLayer = 0.5f;
        Assert.Equal(0.435, rival.KickGain, 9);
    }

    // 2: el golpe también sube con el Doppler (y el desafinado), en cada bloque
    [Fact]
    public void The_doppler_raises_the_rival_kick_pitch()
    {
        RivalEngineSynth still = NewRival(s: 0f, gas: false), closing = NewRival(s: 0f, gas: false);
        closing.DopplerTarget = 1.2f;
        Starts(still, 1);
        Starts(closing, 1);
        still.Accelerate = closing.Accelerate = true;
        Starts(still, 0.5);
        Starts(closing, 0.5);
        Assert.Equal(1.2, closing.Kick.Rate * closing.Kick.Pitch / (still.Kick.Rate * still.Kick.Pitch), 3);
    }

    // 6
    [Fact]
    public void Only_the_kicking_rival_moves_its_core_2_aside()
    {
        RivalEngineSynth rival = NewRival(s: 0.5f, gas: false), other = NewRival(s: 0.5f, gas: false, seed: 4);
        Starts(rival, 5);
        Starts(other, 5);
        rival.Accelerate = true;
        Starts(rival, 0.4);
        Starts(other, 0.4);
        Assert.True(rival.Kick.Active);
        Assert.True(rival.AntiGrav.Duck < 0.05);
        Assert.Equal(1, other.AntiGrav.Duck);
        Starts(rival, 3);
        Assert.True(rival.AntiGrav.Duck > 0.95);
    }

    // 9
    [Fact]
    public void A_far_rival_kick_does_not_sound_and_leaves_nothing_behind()
    {
        RivalEngineSynth rival = NewRival(s: 0f, gas: false, distance: 401f);
        Starts(rival, 0.2);
        rival.Accelerate = true;
        Starts(rival, 0.3);
        Assert.True(rival.GasKick.Active);
        Assert.False(rival.Kick.Active);
        rival.Distance = 10f;
        Starts(rival, 2.5);
        Assert.False(rival.Kick.Active || rival.Kick.EchoActive);
        Assert.Equal(0, rival.Pops.Active);
    }

    [Fact]
    public void A_rival_kick_is_cut_silently_when_it_goes_beyond_400_m()
    {
        RivalEngineSynth rival = NewRival(s: 0f, gas: false);
        Starts(rival, 0.2);
        rival.Accelerate = true;
        Starts(rival, 0.5);
        Assert.True(rival.Kick.Active);
        rival.Distance = 401f;
        Starts(rival, 0.05);
        Assert.False(rival.Kick.Active || rival.Kick.EchoActive);
        rival.Distance = 10f;
        Starts(rival, 2);
        Assert.False(rival.Kick.Active || rival.Kick.EchoActive);
        Assert.Equal(0, rival.Pops.Active);
    }

    // 10
    [Fact]
    public void A_respawn_leaves_no_rival_kick_sounding_and_no_new_kick_while_pressing()
    {
        RivalEngineSynth rival = NewRival(s: 0f, gas: false);
        Starts(rival, 0.2);
        rival.Accelerate = true;
        Starts(rival, 1.3);   // pasado el pico: golpe, eco y pop sonando
        Assert.True(rival.Kick.EchoActive);
        rival.ResetDrive();
        Assert.False(rival.Kick.Active || rival.Kick.EchoActive);
        Assert.Equal(0, rival.Pops.Active);
        Assert.Equal(1, rival.AntiGrav.Duck);
        rival.SpeedRatio = 0f;
        Assert.Equal(0, Starts(rival, 1));
    }

    [Fact]
    public void With_the_kick_layer_at_zero_no_rival_kick_sounds()
    {
        RivalEngineSynth rival = NewRival(s: 0f, gas: false);
        rival.KickLayer = 0f;
        Starts(rival, 0.2);
        rival.Accelerate = true;
        Starts(rival, 2);
        Assert.False(rival.Kick.Active || rival.Kick.EchoActive);
        Assert.Equal(0, rival.Pops.Active);
        Assert.Equal(1, rival.AntiGrav.Duck);
    }

    // Etapa 3: firma, tsik y quejido (sonido-5, 5)

    // Rival sin retenidos, para que el tsik salte en el bloque del cambio
    private static RivalEngineSynth NewQuickRival(string ship, float s, bool gas = true)
    {
        RivalEngineSynth rival = NewRival(ship, s, gas);
        rival.GasHold = 0f;
        rival.BrakeHold = 0f;
        return rival;
    }

    // 1
    [Fact]
    public void Each_rival_has_the_signature_of_its_ship()
    {
        Assert.Equal(SignatureVoice.FlowShine, NewRival("ship_01").Signature.Voice);
        Assert.Equal(SignatureVoice.Field, NewRival("ship_02").Signature.Voice);
        Assert.Equal(SignatureVoice.SubBass, NewRival("ship_03").Signature.Voice);
    }

    // 2
    [Theory]
    [MemberData(nameof(Ships))]
    public void The_doppler_raises_the_signature_note(string ship)
    {
        RivalEngineSynth still = NewRival(ship), closing = NewRival(ship);
        closing.DopplerTarget = 1.2f;
        Run(still, 2);
        Run(closing, 2);
        Assert.Equal(1.2, closing.Signature.Note / still.Signature.Note, 3);
    }

    [Fact]
    public void The_detune_also_moves_the_signature_note()
    {
        var a = new RivalEngineSynth(Sr, 9, 1.0, CoreCatalog.For("ship_02")) { SpeedRatio = 0.6f, Accelerate = true, Distance = 10f };
        var b = new RivalEngineSynth(Sr, 9, 1.05, CoreCatalog.For("ship_02")) { SpeedRatio = 0.6f, Accelerate = true, Distance = 10f };
        Run(a, 2);
        Run(b, 2);
        Assert.Equal(1.05, b.Signature.Note / a.Signature.Note, 3);
    }

    // Volumen (5): 0,87 · 0,9 · nivel de la nave, a más de 150 km/h y con el gas a fondo
    [Theory]
    [InlineData("ship_01", 1.12)]
    [InlineData("ship_02", 0.6)]
    [InlineData("ship_03", 0.3)]
    public void The_rival_signature_volume_is_087_with_the_level_of_its_ship(string ship, double level)
    {
        RivalEngineSynth rival = NewRival(ship, 0.6f);
        Run(rival, 3);
        Assert.Equal(0.87 * 0.9 * level, rival.Signature.Gain, 3);

        RivalEngineSynth half = NewRival(ship, 0.6f);
        half.SignatureLayer = 0.5f;
        Run(half, 3);
        Assert.Equal(0.5, half.Signature.Gain / rival.Signature.Gain, 3);
    }

    // 7
    [Fact]
    public void A_blade_rival_tsiks_when_it_lifts_above_02()
    {
        RivalEngineSynth rival = NewQuickRival("ship_02", 0.5f);
        Run(rival, 1);
        Assert.False(rival.Signature.TsikActive);
        rival.Accelerate = false;
        Run(rival, 0.01);
        Assert.True(rival.Signature.TsikActive);
        // a = revt · sigEvt · 0,87 · (0,5 + 0,5·u)
        Assert.Equal(0.87 * (0.5 + 0.5 * 0.5), rival.Signature.TsikAmplitude, 6);
        Run(rival, 0.4);
        Assert.False(rival.Signature.TsikActive);

        RivalEngineSynth slow = NewQuickRival("ship_02", 0.15f);
        Run(slow, 1);
        slow.Accelerate = false;
        Run(slow, 0.01);
        Assert.False(slow.Signature.TsikActive);
    }

    [Fact]
    public void A_blade_rival_tsiks_when_it_starts_braking_above_01()
    {
        RivalEngineSynth rival = NewQuickRival("ship_02", 0.15f, gas: false);
        Run(rival, 1);
        Assert.False(rival.Signature.TsikActive);
        rival.Brake = true;
        Run(rival, 0.01);
        Assert.True(rival.Signature.TsikActive);
        Run(rival, 0.5);
        Assert.False(rival.Signature.TsikActive);   // uno solo por frenada

        RivalEngineSynth slow = NewQuickRival("ship_02", 0.05f, gas: false);
        Run(slow, 1);
        slow.Brake = true;
        Run(slow, 0.01);
        Assert.False(slow.Signature.TsikActive);
    }

    [Theory]
    [InlineData("ship_01")]
    [InlineData("ship_03")]
    public void Only_blade_rivals_tsik(string ship)
    {
        RivalEngineSynth rival = NewQuickRival(ship, 0.5f);
        Run(rival, 1);
        rival.Accelerate = false;
        Run(rival, 0.01);
        rival.Brake = true;
        Run(rival, 0.01);
        Assert.False(rival.Signature.TsikActive);
    }

    [Fact]
    public void A_gas_pulse_shorter_than_the_hold_does_not_tsik()
    {
        RivalEngineSynth rival = NewRival("ship_02", 0.5f);
        Run(rival, 1);
        rival.Accelerate = false;
        Run(rival, 0.15);
        rival.Accelerate = true;
        Run(rival, 0.5);
        Assert.False(rival.Signature.TsikActive);
        rival.Accelerate = false;
        Run(rival, 0.27);   // pasada la retención (0,25 s)
        Assert.True(rival.Signature.TsikActive);
    }

    [Fact]
    public void The_tsik_does_not_follow_the_doppler()
    {
        RivalEngineSynth still = NewQuickRival("ship_02", 0.5f), closing = NewQuickRival("ship_02", 0.5f);
        closing.DopplerTarget = 1.3f;
        foreach (RivalEngineSynth r in new[] { still, closing })
        {
            Run(r, 1);
            r.Accelerate = false;
        }
        Run(still, 0.004);
        Run(closing, 0.004);
        Assert.True(still.Signature.TsikActive && closing.Signature.TsikActive);
        Assert.Equal(still.Signature.TsikAmplitude, closing.Signature.TsikAmplitude);
    }

    [Fact]
    public void A_far_rival_does_not_tsik_and_a_tsik_is_cut_beyond_400_m()
    {
        RivalEngineSynth far = NewQuickRival("ship_02", 0.5f);
        far.Distance = 500f;
        Run(far, 1);
        far.Accelerate = false;
        Run(far, 0.01);
        Assert.False(far.Signature.TsikActive);
        far.Distance = 10f;
        Run(far, 0.01);
        Assert.False(far.Signature.TsikActive);

        RivalEngineSynth rival = NewQuickRival("ship_02", 0.5f);
        Run(rival, 1);
        rival.Accelerate = false;
        Run(rival, 0.01);
        Assert.True(rival.Signature.TsikActive);
        rival.Distance = 500f;
        Run(rival, 0.01);
        Assert.False(rival.Signature.TsikActive);
    }

    // 10
    [Fact]
    public void A_respawn_cuts_the_tsik_and_the_brake_strength()
    {
        RivalEngineSynth rival = NewQuickRival("ship_02", 0.5f);
        Run(rival, 1);
        rival.Accelerate = false;
        rival.Brake = true;
        Run(rival, 0.05);
        Assert.True(rival.Signature.TsikActive);
        Assert.True(rival.BrakeStrength > 0);
        rival.ResetDrive();
        Assert.False(rival.Signature.TsikActive);
        Assert.Equal(0, rival.BrakeStrength);
    }

    // 8
    [Fact]
    public void A_hammer_rival_groans_only_while_braking()
    {
        RivalEngineSynth rival = NewRival("ship_03", 0.5f, gas: false);
        Run(rival, 1);
        Assert.Equal(0, rival.Signature.GroanGain, 6);
        rival.Brake = true;
        Run(rival, 1);
        Assert.Equal(1, rival.BrakeStrength, 3);
        // revt · sigEvt · 0,87 · 0,16 · brS · min(1; 2,5·u)
        Assert.Equal(0.87 * 0.16, rival.Signature.GroanGain, 3);
        rival.Brake = false;
        Run(rival, 3);
        Assert.Equal(0, rival.Signature.GroanGain, 4);
    }

    [Theory]
    [InlineData("ship_01")]
    [InlineData("ship_02")]
    public void Only_hammer_rivals_groan(string ship)
    {
        RivalEngineSynth rival = NewRival(ship, 0.5f, gas: false);
        rival.Brake = true;
        Run(rival, 1);
        Assert.Equal(0, rival.Signature.GroanGain);
    }

    [Fact]
    public void The_doppler_raises_the_groan_frequency()
    {
        RivalEngineSynth still = NewRival("ship_03", 0.5f, gas: false), closing = NewRival("ship_03", 0.5f, gas: false);
        closing.DopplerTarget = 1.2f;
        still.Brake = closing.Brake = true;
        Run(still, 2);
        Run(closing, 2);
        Assert.Equal(1.2, closing.Signature.GroanFrequency / still.Signature.GroanFrequency, 3);
    }

    [Fact]
    public void The_events_layer_drives_tsik_and_groan_apart_from_the_signature()
    {
        RivalEngineSynth hammer = NewRival("ship_03", 0.5f, gas: false);
        hammer.SignatureLayer = 0f;
        hammer.Brake = true;
        Run(hammer, 1);
        Assert.Equal(0, hammer.Signature.Gain);
        Assert.Equal(0.87 * 0.16, hammer.Signature.GroanGain, 3);

        RivalEngineSynth muted = NewRival("ship_03", 0.5f, gas: false);
        muted.EventsLayer = 0f;
        muted.Brake = true;
        Run(muted, 1);
        Assert.Equal(0, muted.Signature.GroanGain);

        RivalEngineSynth blade = NewQuickRival("ship_02", 0.5f);
        blade.EventsLayer = 0f;
        Run(blade, 1);
        blade.Accelerate = false;
        Run(blade, 0.01);
        Assert.False(blade.Signature.TsikActive);
    }
}
