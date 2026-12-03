using System;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Capas de tu nave (spec docs/sonido-3-motores-naves.md, 13: pruebas 7–9)
public class EngineLayerTests
{
    private const double Sr = 44100;
    private const double Top = EngineRecipe.ReferenceTopKmh;

    [Fact]
    public void The_default_layers_are_the_ones_of_the_spec()
    {
        var r = new EngineRecipe();
        Assert.All(r.Layers, Assert.True);
        // Los de la maqueta, con el núcleo 2 al 100 % (sonido-4, 10), salvo núcleo, aire, turbina y firma (0,3, 0,2,
        // 0,25 y 0,75; decisión del usuario)
        Assert.Equal(new[] { 0.3f, 0.7f, 0.6f, 0.2f, 1f, 0.25f, 0.5f, 1f, 0.75f }, r.Volumes);
        Assert.Equal(EngineLayer.Count, r.Layers.Length);
    }

    // 7
    [Theory]
    [InlineData(0)]
    [InlineData(250)]
    [InlineData(290)]
    public void Turbine_and_jet_are_silent_below_their_speed(double v)
    {
        Assert.Equal(0, LayerMath.TurbineAmount(v, Top));
        Assert.Equal(0, LayerMath.JetAmount(v, Top));
        Assert.Equal(0, LayerMath.TurbineAmount(299.9, Top));
    }

    [Fact]
    public void Turbine_and_jet_are_full_at_the_top()
    {
        Assert.Equal(1, LayerMath.TurbineAmount(Top, Top), 6);
        Assert.Equal(1, LayerMath.JetAmount(400, Top), 6);
        Assert.True(LayerMath.JetAmount(Top, Top) > 0.99);
        Assert.Equal(2300, LayerMath.TurbineFrequency(300, Top), 6);
        Assert.Equal(3800, LayerMath.TurbineFrequency(496, Top), 6);

        // En el sintetizador, por debajo de 290 km/h ni se calculan
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = (float)(250 / Top), Accelerate = true };
        Run(synth, 1);
        Assert.Equal((0.0, 0.0), (synth.Layers.TurbineGain, synth.Layers.JetGain));
        synth.SpeedRatio = 1f;
        Run(synth, 2);
        Assert.True(synth.Layers.TurbineGain > 0.3 * 0.05 * 0.5 * 0.99);   // en punta, difuminada a la mitad
        Assert.True(synth.Layers.JetGain > 0.5 * 0.09 * 0.5 * 0.98);
    }

    // 8
    [Fact]
    public void The_air_is_half_in_chase_than_in_the_cockpit()
    {
        Assert.Equal(0.5, LayerMath.AirGain(300, Top, false) / LayerMath.AirGain(300, Top, true), 6);
        Assert.Equal(0.22, LayerMath.AirGain(Top, Top, true), 6);
        Assert.Equal(0.22 * 1.69, LayerMath.AirGain(600, Top, true), 6);   // va hasta 1,3
    }

    // 9
    [Fact]
    public void With_every_layer_and_the_core_off_the_output_is_exact_silence()
    {
        var synth = new EngineSynth(Sr, 3) { SpeedRatio = 1.2f, Accelerate = true, BoostActive = true };
        Array.Fill(synth.Recipe.Layers, false);
        foreach (float x in Run(synth, 1))
            Assert.Equal(0f, x);
    }

    [Theory]
    [InlineData(EngineLayer.Rumble)]
    [InlineData(EngineLayer.Thrust)]
    [InlineData(EngineLayer.Air)]
    [InlineData(EngineLayer.Boost)]
    [InlineData(EngineLayer.Turbine)]
    [InlineData(EngineLayer.Jet)]
    public void Each_layer_alone_is_finite_bounded_and_audible_at_the_top_with_boost(int layer)
    {
        var synth = new EngineSynth(Sr, 5 + layer) { SpeedRatio = 1.2f, Accelerate = true, BoostActive = true, Cockpit = true };
        Array.Fill(synth.Recipe.Layers, false);
        synth.Recipe.Layers[layer] = true;
        synth.Recipe.Volumes[layer] = 1.5f;
        Run(synth, 2);
        float[] output = Run(synth, 0.5);
        double sum = 0;
        foreach (float v in output)
        {
            Assert.False(float.IsNaN(v));
            Assert.InRange(v, -2f, 2f);
            sum += v * (double)v;
        }
        Assert.True(Math.Sqrt(sum / output.Length) > 0.001, $"layer {layer}");
    }

    [Fact]
    public void Everything_together_stays_finite_and_bounded()
    {
        foreach (ShipCore core in new[] { CoreCatalog.Vector, CoreCatalog.Blade, CoreCatalog.Hammer })
        {
            var synth = new EngineSynth(Sr, 2, core) { Accelerate = true };
            for (double s = 0; s <= 1.26; s += 0.0625)
            {
                synth.SpeedRatio = (float)s;
                synth.BoostActive = s > 0.9;
                synth.Cockpit = s > 0.5;
                foreach (float v in Run(synth, 0.1))
                {
                    Assert.False(float.IsNaN(v), core.Name);
                    Assert.InRange(v, -2f, 2f);   // sin saturar (sonido-4): los picos de poco más de 1 los recoge el bus Master
                }
            }
        }
    }

    [Fact]
    public void The_boost_whoosh_starts_with_the_boost_and_ends_at_1_2_s()
    {
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = 0.5f, Accelerate = true };
        Run(synth, 0.2);
        Assert.False(synth.Layers.WhooshActive);
        synth.BoostActive = true;
        Run(synth, 0.1);
        Assert.True(synth.Layers.WhooshActive);
        Run(synth, 1.15);
        Assert.False(synth.Layers.WhooshActive);

        // Recolocar lo corta
        synth.BoostActive = false;
        Run(synth, 0.1);
        synth.BoostActive = true;
        Run(synth, 0.1);
        synth.ResetDrive();
        Assert.False(synth.Layers.WhooshActive);
    }

    [Fact]
    public void Thrust_follows_the_gas_and_is_lower_in_the_cockpit()
    {
        var synth = new EngineSynth(Sr, 1) { SpeedRatio = 1f };
        Run(synth, 1);
        Assert.True(synth.Layers.ThrustGain < 0.001);
        synth.Accelerate = true;
        Run(synth, 2);
        double chase = synth.Layers.ThrustGain;
        Assert.Equal(0.6 * 0.28, chase, 3);   // en punta, sin difuminar (maqueta)
        synth.Cockpit = true;
        Run(synth, 1);
        Assert.Equal(0.6, synth.Layers.ThrustGain / chase, 2);
    }

    // Difuminado en punta como en la maqueta (sonido-4, decisión del usuario): solo el núcleo, de 370 km/h al 53 % en la
    // punta; el boost no lo quita y las capas no bajan
    [Fact]
    public void At_the_top_only_the_core_fades_and_the_boost_does_not_lift_it()
    {
        var cruise = new EngineSynth(Sr, 1) { SpeedRatio = 365f / 396f, Accelerate = true };
        Run(cruise, 3);
        var top = new EngineSynth(Sr, 1) { SpeedRatio = 1f, Accelerate = true };
        Run(top, 3);
        Assert.Equal(40.0 / 75, top.HighFade, 2);
        Assert.Equal(1, cruise.HighFade, 6);
        Assert.Equal(1, top.Layers.AirGain / LayerMath.AirGain(Top, Top, false) / top.Recipe.Volumes[EngineLayer.Air], 2);
        Assert.Equal(1, top.Layers.ThrustGain / (0.6 * 0.28), 2);
        Assert.Equal(1, top.Layers.RumbleGain / (0.7 * 0.9), 2);

        top.BoostActive = true;
        top.SpeedRatio = 1.2f;
        Run(top, 3);
        Assert.Equal(40.0 / 75, top.HighFade, 2);
        Assert.Equal(0.55, top.Layers.BoostGain, 3);
    }

    private static float[] Run(EngineSynth synth, double seconds)
    {
        var output = new float[(int)(seconds * Sr)];
        synth.Mix(output, output.Length);
        return output;
    }
}
