using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Firma de cada nave (spec docs/sonido-4-nucleo2-firma.md, 4 y 11)
public class SignatureTests
{
    private const double Sr = 48000;
    private const float Dt = 1f / 60f;

    private static EngineSynth SignatureOnly(ShipCore core)
    {
        var synth = new EngineSynth(Sr, 3, core);
        Array.Fill(synth.Recipe.Layers, false);
        synth.Recipe.Layers[EngineLayer.Signature] = true;
        return synth;
    }

    private static float[] Run(EngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }

    private static double Db(float[] x)
    {
        double s = 0;
        foreach (float v in x)
            s += v * (double)v;
        return 10 * Math.Log10(s / x.Length);
    }

    private static GasBrakeInput Input(bool gas, bool brake, float s) => new() { Gas = gas, Brake = brake, SpeedRatio = s, Nozzles = 2 };

    [Fact]
    public void Each_ship_has_its_chosen_signature_and_the_defaults_are_the_ones_of_the_spec()
    {
        Assert.Equal(SignatureVoice.FlowShine, CoreCatalog.Vector.Signature);
        Assert.Equal(SignatureVoice.Field, CoreCatalog.Blade.Signature);
        Assert.Equal(SignatureVoice.SubBass, CoreCatalog.Hammer.Signature);
        var r = new EngineRecipe();
        Assert.True(r.Layers[EngineLayer.Signature]);
        Assert.Equal(0.75f, r.Volumes[EngineLayer.Signature]);   // 75 % (decisión del usuario)
        Assert.Equal((0.5f, 1f, 1f), (r.SigGas, r.SigMotion, r.SigEvents));
        Assert.Equal(9, EngineLayer.Count);
    }

    // Medido en la maqueta (canal izquierdo, antes del compresor, a 277 km/h): núcleo solo y firma sola, en dB
    [Theory]
    [InlineData("ship_01", true, -23.8)]
    [InlineData("ship_01", false, -29.9)]
    [InlineData("ship_02", true, -28.1)]
    [InlineData("ship_02", false, -34.1)]
    [InlineData("ship_03", true, -23.0)]
    [InlineData("ship_03", false, -29.0)]
    public void The_signature_level_is_the_one_of_the_mockup(string ship, bool gas, double expected)
    {
        EngineSynth synth = SignatureOnly(CoreCatalog.For(ship));
        synth.SpeedRatio = 0.7f;
        synth.Accelerate = gas;
        synth.Recipe.Volumes[EngineLayer.Signature] = 1;   // al 100 %, como la maqueta
        Run(synth, 1);
        Assert.InRange(Db(Run(synth, 10)), expected - 1, expected + 1);
    }

    // Suena en toda la curva, también en punta y con el boost; sube con la velocidad hasta 150 km/h y con el gas
    [Theory]
    [MemberData(nameof(EngineSynthTests.Ships), MemberType = typeof(EngineSynthTests))]
    public void The_signature_sounds_everywhere_and_grows_with_speed_and_gas(string ship)
    {
        EngineSynth synth = SignatureOnly(CoreCatalog.For(ship));
        synth.SpeedRatio = 0f;
        Run(synth, 1);
        double stopped = synth.Signature.Gain;
        Assert.True(stopped > 0);
        synth.SpeedRatio = 0.5f;
        Run(synth, 3);
        double lifted = synth.Signature.Gain;
        synth.Accelerate = true;
        Run(synth, 1);
        double gas = synth.Signature.Gain;
        Assert.InRange(gas / lifted, 1.97, 2.01);   // (1 − 0,5 + 0,5·g): de 0,5 a 1 (g casi en 1 al segundo)
        Assert.Equal(1 / 0.45, lifted / stopped, 1);
        synth.SpeedRatio = 1.25f;
        synth.BoostActive = true;
        float[] top = Run(synth, 2);
        Assert.InRange(synth.Signature.Gain / gas, 0.99, 1.01);   // igual que a 0,5 (ya pasa de 150 km/h): solo g termina de subir
        foreach (float v in top)
        {
            Assert.False(float.IsNaN(v));
            Assert.InRange(v, -1f, 1f);
        }
    }

    [Fact]
    public void With_the_layer_off_the_signature_tsik_and_groan_are_silent()
    {
        EngineSynth synth = SignatureOnly(CoreCatalog.Hammer);
        synth.Recipe.Layers[EngineLayer.Signature] = false;
        synth.SpeedRatio = 0.7f;
        synth.Accelerate = true;
        synth.BrakeStrength = 1;
        synth.TriggerTsik(1);
        Run(synth, 1);
        Assert.False(synth.Signature.TsikActive);
        Assert.Equal((0.0, 0.0), (synth.Signature.Gain, synth.Signature.GroanGain));
    }

    // 4.5: al soltar con s > 0,2 y al empezar a frenar con s > 0,1, una vez por pulsación
    [Fact]
    public void The_tsik_events_come_on_lift_and_on_the_brake_edge_above_their_speed()
    {
        var s = new GasBrakeSettings();
        var rng = new SynthRandom(1);
        var ev = new GasBrakeEvents();
        ev.Update(Dt, Input(true, false, 0.25f), s, rng);
        ev.Update(Dt, Input(false, false, 0.25f), s, rng);
        Assert.True(ev.HasTsikLift);
        Assert.Equal(0.25f, ev.TsikSpeed);
        ev.Update(Dt, Input(false, false, 0.25f), s, rng);
        Assert.False(ev.HasTsikLift);

        ev.Update(Dt, Input(true, false, 0.15f), s, rng);
        ev.Update(Dt, Input(false, false, 0.15f), s, rng);
        Assert.False(ev.HasTsikLift);

        ev.Update(Dt, Input(false, true, 0.15f), s, rng);
        Assert.True(ev.HasTsikBrake);
        ev.Update(Dt, Input(false, true, 0.15f), s, rng);
        Assert.False(ev.HasTsikBrake);
        ev.Update(Dt, Input(false, false, 0.05f), s, rng);
        ev.Update(Dt, Input(false, true, 0.05f), s, rng);
        Assert.False(ev.HasTsikBrake);

        // Pausa: nada
        ev.Update(Dt, Input(true, false, 0.5f), s, rng);
        ev.Update(0f, Input(false, true, 0.5f), s, rng);
        Assert.False(ev.HasTsikLift || ev.HasTsikBrake);
    }

    [Fact]
    public void Only_blade_has_the_tsik_and_it_ends_at_0_3_s()
    {
        foreach (ShipCore core in new[] { CoreCatalog.Vector, CoreCatalog.Hammer })
        {
            EngineSynth other = SignatureOnly(core);
            other.TriggerTsik(1);
            Assert.False(other.Signature.TsikActive, core.Name);
        }

        EngineSynth blade = SignatureOnly(CoreCatalog.Blade), plain = SignatureOnly(CoreCatalog.Blade);
        Run(blade, 0.5);
        Run(plain, 0.5);
        blade.TriggerTsik(1);
        Assert.True(blade.Signature.TsikActive);
        float[] tsik = Run(blade, 0.29), without = Run(plain, 0.29);
        for (int i = 0; i < tsik.Length; i++)
            tsik[i] -= without[i];   // lo que añade el tsik
        Assert.True(blade.Signature.TsikActive);
        Run(blade, 0.02);
        Assert.False(blade.Signature.TsikActive);
        float peak = 0;
        foreach (float v in tsik)
            peak = Math.Max(peak, Math.Abs(v));
        Assert.InRange(peak, 0.02f, 0.4f);

        // Recolocar lo corta
        blade.TriggerTsik(1);
        Run(blade, 0.05);
        blade.ResetDrive();
        Assert.False(blade.Signature.TsikActive);
    }

    // 4.6: el quejido solo en HAMMER y con freno
    [Fact]
    public void Only_hammer_groans_and_only_while_braking()
    {
        EngineSynth hammer = SignatureOnly(CoreCatalog.Hammer);
        hammer.SpeedRatio = 0.5f;
        Run(hammer, 1);
        Assert.True(hammer.Signature.GroanGain < 1e-9);
        hammer.BrakeStrength = 1;
        Run(hammer, 1);
        Assert.Equal(0.75 * 0.16, hammer.Signature.GroanGain, 3);   // volF · 1 · 0,16 · brS · min(1, 2,5·u)
        hammer.BrakeStrength = 0;
        Run(hammer, 1);
        Assert.True(hammer.Signature.GroanGain < 0.001);

        foreach (ShipCore core in new[] { CoreCatalog.Vector, CoreCatalog.Blade })
        {
            EngineSynth other = SignatureOnly(core);
            other.SpeedRatio = 0.5f;
            other.BrakeStrength = 1;
            Run(other, 1);
            Assert.Equal(0, other.Signature.GroanGain);
        }
    }

    [Fact]
    public void Hammer_wanders_slowly_and_the_same_in_both_channels()
    {
        var l = new EngineSynth(Sr, 3, CoreCatalog.Hammer, 0);
        var r = new EngineSynth(Sr, 3, CoreCatalog.Hammer, 1);
        l.SpeedRatio = r.SpeedRatio = 0.5f;
        double min = 1, max = -1;
        for (int k = 0; k < 40; k++)
        {
            Run(l, 0.25);
            Run(r, 0.25);
            Assert.Equal(l.Signature.Wander, r.Signature.Wander);
            min = Math.Min(min, l.Signature.Wander);
            max = Math.Max(max, l.Signature.Wander);
        }
        Assert.True(max - min > 0.3, $"{min} … {max}");
        Assert.InRange(min, -1, 1);
        Assert.InRange(max, -1, 1);
    }

    [Fact]
    public void Changing_ship_changes_the_signature()
    {
        var synth = new EngineSynth(Sr, 3, CoreCatalog.Vector);
        synth.SpeedRatio = 0.5f;
        Run(synth, 0.5);
        synth.SetCore(CoreCatalog.Blade);
        Assert.Equal(SignatureVoice.Field, synth.Signature.Voice);
        Run(synth, 0.5);
        Assert.True(synth.Signature.Gain > 0);
    }

    [Fact]
    public void The_signature_does_not_allocate()
    {
        foreach (ShipCore core in new[] { CoreCatalog.Vector, CoreCatalog.Blade, CoreCatalog.Hammer })
        {
            var synth = new EngineSynth(Sr, 3, core) { SpeedRatio = 0.6f, Accelerate = true, BrakeStrength = 0.7f };
            var buf = new float[512];
            synth.Mix(buf, buf.Length);
            synth.TriggerTsik(0.8);
            synth.Mix(buf, buf.Length);
            int w = 0;
            JitWarmup.Run(() => { if (w++ % 40 == 0) synth.TriggerTsik(0.8); synth.Mix(buf, buf.Length); });
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                if (i == 50)
                    synth.TriggerTsik(0.8);
                synth.Mix(buf, buf.Length);
            }
            Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        }
    }
}
