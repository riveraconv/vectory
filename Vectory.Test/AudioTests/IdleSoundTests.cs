using System;
using Vectory.Audio;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.AudioTests;

// Sonido del idle (spec docs/naves-7-idle.md, 6 y 9.12): zumbido, thrusters y vapor, el motor parado y los rivales
public class IdleSoundTests
{
    private const double Sr = 48000;
    private const int Block = 256;
    private static readonly IdleSoundSettings S = new();
    private static readonly IdleSoundFrame Parked = new(1f, 1f, 0.5f, 0f);

    public static TheoryData<string> Ships => new() { "ship_01", "ship_02", "ship_03" };

    private static IdleProfile Profile(string ship) => ShipDefinitions.Find(ship).Visual.Idle;

    private static double Rms(float[] x, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++)
            sum += x[i] * (double)x[i];
        return Math.Sqrt(sum / Math.Max(1, to - from));
    }

    private static float[] Run(IdleVoices voices, IdleSoundFrame frame, double seconds, IdleSoundSettings settings = null!, double fac = 1)
    {
        int n = (int)(Sr * seconds) / Block * Block;
        var output = new float[n];
        for (int k = 0; k < n; k += Block)
        {
            voices.Set(frame);
            voices.Mix(output, k, Block, settings ?? S, fac);
            frame = frame with { Puff = 0f };
        }
        return output;
    }

    private static float[] RunEngine(EngineSynth synth, double seconds)
    {
        var output = new float[(int)(Sr * seconds)];
        synth.Mix(output, output.Length);
        return output;
    }

    // ---- Las tres voces ----

    [Theory]
    [MemberData(nameof(Ships))]
    public void Parked_it_sounds_finite_and_bounded(string ship)
    {
        foreach (float load in new[] { 0.12f, 0.5f, 1.25f })
        {
            var voices = new IdleVoices(Sr, 7, Profile(ship));
            float[] x = Run(voices, new IdleSoundFrame(1f, 1f, load, 1f), 3);
            foreach (float v in x)
                Assert.True(float.IsFinite(v) && Math.Abs(v) < 1.5f, $"{ship}, load {load}: {v}");
            Assert.True(Rms(x, x.Length / 2, x.Length) > 0.005);
        }
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void At_speed_it_fades_out_and_computes_nothing(string ship)
    {
        var voices = new IdleVoices(Sr, 7, Profile(ship));
        Run(voices, Parked with { Puff = 1f }, 0.5);
        Assert.True(voices.Active);
        Run(voices, default, 4);
        Assert.False(voices.Active);
        var output = new float[Block];
        Array.Fill(output, 1f);
        Assert.False(voices.Mix(output, 0, Block, S));
        Assert.All(output, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void The_hum_follows_the_load()
    {
        var hum = new HoverHum(Sr, 98, IdleSound.Default);
        var x = new float[128];
        for (int i = 0; i < 1000; i++)
            hum.Add(x, 0, 128, 1, 1, 1, 1);
        Assert.Equal(98 * 1.07, hum.Hz, 2);
        Assert.Equal(880, hum.Cutoff, 1);
        Assert.Equal(0.095, hum.Gain, 4);
        for (int i = 0; i < 1000; i++)
            hum.Add(x, 0, 128, 0.5, 0, 1, 1);
        Assert.Equal(98 * 0.93, hum.Hz, 2);
        Assert.Equal(0.0125, hum.Gain, 4);
    }

    // El tono que sale es el suyo, con el Doppler
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.2)]
    public void The_hum_plays_its_note(double fac)
    {
        var hum = new HoverHum(Sr, 98, IdleSound.Default with { HumHarmonics = new[] { 1f } });
        var x = new float[(int)Sr];
        for (int k = 0; k + 128 <= x.Length; k += 128)
            hum.Add(x, k, 128, 1, 0.5, fac, 1);
        int crossings = 0;
        for (int i = x.Length / 2 + 1; i < x.Length; i++)
            crossings += x[i - 1] < 0 && x[i] >= 0 ? 1 : 0;
        Assert.InRange(crossings, 49 * fac - 2, 49 * fac + 2);
    }

    [Fact]
    public void The_jet_follows_the_load_and_the_weight()
    {
        Assert.Equal(0.15, LiftJet.TargetGain(1, 0.5, 1), 6);
        Assert.Equal(430, LiftJet.TargetHz(0.5, 1), 6);
        Assert.True(LiftJet.TargetHz(0.5, 1.25) < 430 && LiftJet.TargetHz(0.5, 0.85) > 430);
        var weak = new IdleVoices(Sr, 7, Profile("ship_01"));
        var strong = new IdleVoices(Sr, 7, Profile("ship_01"));
        var onlyJet = new IdleSoundSettings { Hum = 0f, Vapor = 0f };
        float[] a = Run(weak, Parked with { Load = 0.12f }, 2, onlyJet), b = Run(strong, Parked with { Load = 1.2f }, 2, onlyJet);
        Assert.True(Rms(b, b.Length / 2, b.Length) > 2 * Rms(a, a.Length / 2, a.Length));
    }

    // Con 0,25 s de separación como mucho en VECTOR, para que no parezca una metralleta
    [Fact]
    public void The_puffs_of_vector_are_spaced_and_the_heavy_ones_last_longer()
    {
        var vector = new VaporPuff(Sr, 3, Profile("ship_01").Sound);
        var x = new float[128];
        int blocks = (int)(Sr * 5 / 128);
        for (int i = 0; i < blocks; i++)
        {
            vector.Puff(0.45);
            vector.Add(x, 0, 128, 1, 1, 1);
        }
        Assert.InRange(vector.Puffs, 18, 20);

        Assert.InRange(Length("ship_01"), 0.25, 0.9);
        Assert.InRange(Length("ship_02"), 0.25, 0.9);
        Assert.InRange(Length("ship_03"), 1.2, 3.2);

        static double Length(string ship)
        {
            var voice = new VaporPuff(Sr, 3, Profile(ship).Sound);
            voice.Puff(1);
            var y = new float[128];
            int n = 0;
            while (voice.ActivePuffs > 0 && n < 5000)
            {
                voice.Add(y, 0, 128, 0, 1, 1);
                n++;
            }
            return n * 128 / Sr;
        }
    }

    [Fact]
    public void Each_volume_mutes_only_its_voice()
    {
        var none = new IdleSoundSettings { Hum = 0f, Jet = 0f, Vapor = 0f };
        Assert.Equal(0, Rms(Run(new IdleVoices(Sr, 7, Profile("ship_01")), Parked, 1, none), 0, (int)Sr / Block * Block));

        var voices = new IdleVoices(Sr, 7, Profile("ship_01"));
        Run(voices, Parked, 0.5, new IdleSoundSettings { Jet = 0f, Vapor = 0f });
        Assert.True(voices.Hum.Active);
        Assert.False(voices.Jet.Active || voices.Vapor.Active);
    }

    [Fact]
    public void Same_seed_same_sound_and_reset_silences()
    {
        var first = new IdleVoices(Sr, 7, Profile("ship_03"));
        var frame = Parked with { Puff = 1f };
        Assert.Equal(Run(first, frame, 0.5), Run(new IdleVoices(Sr, 7, Profile("ship_03")), frame, 0.5));
        first.Reset();
        Assert.False(first.Active);
    }

    [Fact]
    public void A_new_ship_without_its_own_sound_also_hovers()
    {
        float[] x = Run(new IdleVoices(Sr, 7, new IdleProfile()), Parked with { Puff = 0.45f }, 1);
        Assert.True(Rms(x, x.Length / 2, x.Length) > 0.005);
    }

    [Fact]
    public void Mixing_does_not_allocate()
    {
        var voices = new IdleVoices(Sr, 7, Profile("ship_01"));
        var output = new float[Block];
        int step = 0;
        void Step()
        {
            voices.Set(new IdleSoundFrame(1f, 1f, 0.5f, step++ % 40 == 0 ? 1f : 0f));
            voices.Mix(output, 0, Block, S);
        }
        JitWarmup.Run(Step);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
            Step();
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    // ---- Lo que llega del idle ----

    [Theory]
    [InlineData("ship_01", IdleSoundFrame.LoosePuff)]
    [InlineData("ship_02", IdleSoundFrame.CorrectionPuff)]
    [InlineData("ship_03", IdleSoundFrame.LiftPuff)]
    public void Each_ship_puffs_with_its_own_strength(string ship, float strength)
    {
        IdleProfile profile = Profile(ship);
        var motion = new IdleMotion(profile, 1, new Random(1));
        var lift = new LiftState(Mouths(), new Random(2));
        int puffs = 0;
        for (int i = 0; i < 60 * 20; i++)
        {
            motion.Update(0f, 0, IdleSettings.Default, 1f / 60f);
            lift.Update(motion, 0f, 0, IdleSettings.Default, 1f / 60f);
            IdleSoundFrame frame = IdleSoundFrame.From(motion, lift);
            Assert.InRange(frame.Load, LiftState.MinLoad, LiftState.MaxLoad);
            if (frame.Puff <= 0f)
                continue;
            Assert.Equal(strength, frame.Puff);
            puffs++;
        }
        Assert.InRange(puffs, 4, 120);

        // En marcha, nada
        for (int i = 0; i < 60; i++)
        {
            motion.Update(200f, 0, IdleSettings.Default, 1f / 60f);
            lift.Update(motion, 200f, 0, IdleSettings.Default, 1f / 60f);
        }
        IdleSoundFrame fast = IdleSoundFrame.From(motion, lift);
        Assert.Equal((0f, 0f, 0f), (fast.K, fast.Fx, fast.Puff));
    }

    // Una nave sin bocas flota, y se oye flotar, pero sin thrusters ni vapor
    [Fact]
    public void Without_mouths_only_the_hum_sounds()
    {
        var motion = new IdleMotion(new IdleProfile(), 1, new Random(1));
        var lift = new LiftState(Array.Empty<HullManifestLift>(), new Random(2));
        motion.Update(0f, 0, IdleSettings.Default, 1f / 60f);
        lift.Update(motion, 0f, 0, IdleSettings.Default, 1f / 60f);
        Assert.Equal(new IdleSoundFrame(1f, 0f, LiftNozzle.RestLoad, 0f), IdleSoundFrame.From(motion, lift));
    }

    private static HullManifestLift[] Mouths() => new[]
    {
        new HullManifestLift { Name = "FL", Position = new[] { -1f, 0f, -1f }, R = 0.2f },
        new HullManifestLift { Name = "FR", Position = new[] { 1f, 0f, -1f }, R = 0.2f },
        new HullManifestLift { Name = "RL", Position = new[] { -1f, 0f, 1f }, R = 0.2f },
        new HullManifestLift { Name = "RR", Position = new[] { 1f, 0f, 1f }, R = 0.2f }
    };

    // ---- El motor parado (6.2) ----

    [Theory]
    [MemberData(nameof(Ships))]
    public void Parked_the_core_rises_and_the_rumble_goes(string ship)
    {
        var synth = new EngineSynth(Sr, 5, CoreCatalog.For(ship)) { IdleAmount = 1f };
        RunEngine(synth, 1);
        Assert.Equal(0.75 * 0.5, synth.CoreGain, 3);
        Assert.Equal(0, synth.Layers.RumbleGain, 6);

        // Al acelerar vuelve a ser el de siempre, aunque aún haya idle
        synth.Accelerate = true;
        RunEngine(synth, 3);
        Assert.Equal(synth.Recipe.Volumes[EngineLayer.Core], synth.CoreGain, 3);
        Assert.Equal(0.7 * 0.9, synth.Layers.RumbleGain, 3);
    }

    [Fact]
    public void Without_idle_the_engine_is_the_same_sample_by_sample()
    {
        var a = new EngineSynth(Sr, 5);
        var b = new EngineSynth(Sr, 5);
        b.Recipe.IdleCore = 0f;
        foreach (EngineSynth s in new[] { a, b })
        {
            s.SpeedRatio = 0.6f;
            s.Accelerate = true;
        }
        Assert.Equal(RunEngine(a, 1), RunEngine(b, 1));
        a.Accelerate = b.Accelerate = false;
        Assert.Equal(RunEngine(a, 1), RunEngine(b, 1));
    }

    [Fact]
    public void A_core_layer_off_stays_off_when_parked()
    {
        var synth = new EngineSynth(Sr, 5) { IdleAmount = 1f };
        synth.Recipe.Layers[EngineLayer.Core] = false;
        RunEngine(synth, 0.5);
        Assert.Equal(0, synth.CoreGain);
    }

    // ---- Rivales (6.3) ----

    private static RivalEngineSynth Rival(float distance, bool hover = true)
    {
        var rival = new RivalEngineSynth(Sr, 9, 1.0) { Distance = distance };
        if (hover)
            rival.SetIdleProfile(Profile("ship_01"), 9);
        return rival;
    }

    private static float[] RunRival(RivalEngineSynth rival, IdleSoundFrame frame, double seconds, bool vapor = true)
    {
        int n = (int)(Sr * seconds) / Block * Block;
        var output = new float[n];
        var tmp = new float[Block];
        for (int k = 0; k < n; k += Block)
        {
            rival.SetIdle(frame, vapor);
            rival.Mix(tmp, Block);
            Array.Copy(tmp, 0, output, k, Block);
            frame = frame with { Puff = 0f };
        }
        return output;
    }

    [Fact]
    public void A_moving_rival_is_the_same_sample_by_sample()
    {
        RivalEngineSynth a = Rival(20f), b = Rival(20f, false);
        a.SpeedRatio = b.SpeedRatio = 0.7f;
        a.Accelerate = b.Accelerate = true;
        Assert.Equal(RunRival(b, default, 1), RunRival(a, default, 1));
    }

    [Fact]
    public void A_parked_rival_hovers_and_far_away_it_is_silent()
    {
        RivalEngineSynth near = Rival(10f);
        Assert.NotEqual(RunRival(Rival(10f, false), Parked, 0.5), RunRival(near, Parked, 0.5));
        Assert.True(near.Hover.Active);

        near.Distance = 500f;
        Assert.All(RunRival(near, Parked, 0.2), v => Assert.Equal(0f, v));
        Assert.False(near.Hover.Active);
    }

    // Recolocación: lo del idle calla ya; con la capa a 0 no se calcula
    [Fact]
    public void A_relocated_rival_is_silenced_and_with_the_layer_off_it_does_not_hover()
    {
        RivalEngineSynth rival = Rival(10f);
        RunRival(rival, Parked with { Puff = 1f }, 0.5);
        Assert.True(rival.Hover.Active);
        rival.ResetDrive();
        Assert.False(rival.Hover.Active);

        RivalEngineSynth off = Rival(10f);
        off.HoverLayer = 0f;
        Assert.Equal(RunRival(Rival(10f, false), Parked with { Puff = 1f }, 0.5), RunRival(off, Parked with { Puff = 1f }, 0.5));
        Assert.False(off.Hover.Hum.Active);   // no se ha calculado
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void Muted_puffs_are_silent_and_a_flood_of_them_stays_bounded(string ship)
    {
        var muted = new IdleVoices(Sr, 7, Profile(ship));
        var flood = new IdleVoices(Sr, 7, Profile(ship));
        var none = new IdleSoundSettings { Hum = 0f, Jet = 0f, Vapor = 0f };
        var x = new float[Block];
        for (int k = 0; k < 400; k++)
        {
            muted.Set(Parked with { Puff = 1f });
            muted.Mix(x, 0, Block, none);
            Assert.All(x, v => Assert.Equal(0f, v));

            flood.Set(Parked with { Puff = 1f });
            flood.Mix(x, 0, Block, S, 1.6);
            foreach (float v in x)
                Assert.True(float.IsFinite(v) && Math.Abs(v) < 1.5f, $"{ship}: {v}");
        }
        Assert.InRange(flood.Jet.ActiveTugs, 1, 5);
        Assert.InRange(flood.Vapor.ActivePuffs, 1, 4);
    }

    // Un tirón por daño suena con su fuerza, en cualquier nave
    [Theory]
    [MemberData(nameof(Ships))]
    public void A_damage_drop_puffs_with_the_drop_strength(string ship)
    {
        var motion = new IdleMotion(Profile(ship), 1, new Random(1));
        var lift = new LiftState(Mouths(), new Random(2));
        int drops = 0;
        for (int i = 0; i < 60 * 20; i++)
        {
            motion.Update(0f, 3, IdleSettings.Default, 1f / 60f);
            lift.Update(motion, 0f, 3, IdleSettings.Default, 1f / 60f);
            if (!motion.Drop || motion.Lift || motion.Correction != 0)
                continue;
            Assert.Equal(IdleSoundFrame.DropPuff, IdleSoundFrame.From(motion, lift).Puff);
            drops++;
        }
        Assert.True(drops > 3);
    }

    [Fact]
    public void Only_the_near_rivals_sound_their_vapor_puffs()
    {
        RivalEngineSynth near = Rival(10f), other = Rival(10f);
        RunRival(near, Parked with { Puff = 0.45f }, 0.01);
        RunRival(other, Parked with { Puff = 0.45f }, 0.01, vapor: false);
        Assert.Equal((1L, 0L), (near.Hover.Vapor.Puffs, other.Hover.Vapor.Puffs));
    }
}
