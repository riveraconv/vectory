using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Luces animadas (spec docs/circuito-suelo-pianos-barrera.md, 12, pruebas 8 y 9).
public class KitLightPatternsTests
{
    // ---- 8. Ola ----

    [Fact]
    public void Wave_PeaksTenMetresAheadAndFallsToOneOverE()
    {
        Assert.Equal(2.2f + 1.6f, KitLightPatterns.Wave(10f, 2.2f, 1.6f), 4);
        Assert.Equal(2.2f + 1.6f / MathF.E, KitLightPatterns.Wave(36f, 2.2f, 1.6f), 4);
        Assert.Equal(2.2f + 1.6f / MathF.E, KitLightPatterns.Wave(-16f, 2.2f, 1.6f), 4);
    }

    [Fact]
    public void Wave_DeltaWrapsAroundTheFinish()
    {
        Assert.Equal(10f, KitLightPatterns.WrapDelta(8f, 2140f, 2142f), 3);
        Assert.Equal(-10f, KitLightPatterns.WrapDelta(2132f, 0f, 2142f), 3);
        Assert.Equal(5f, KitLightPatterns.WrapDelta(105f, 100f, 2142f), 3);
    }

    // ---- 9. Barrido ----

    [Fact]
    public void Sweep_PeakInTheMiddleAndBaseElsewhere()
    {
        Assert.Equal(2.9f, KitLightPatterns.Sweep(0.5f), 4);
        Assert.Equal(0.7f, KitLightPatterns.Sweep(0f), 3);
        // Barre en el sentido de la marcha: con más t, la misma fase está más adelante en s
        float f0 = KitLightPatterns.SweepPhase(1f, 100f);
        Assert.Equal(f0, KitLightPatterns.SweepPhase(1.1f, 100f + 0.1f * 2.2f * 45f), 3);
    }

    [Fact]
    public void Crest_BeatsBetweenPointNineAndOnePointFive()
    {
        Assert.Equal(2.2f * 1.2f, KitLightPatterns.CrestBeat(0f), 4);
        Assert.Equal(2.2f * 1.5f, KitLightPatterns.CrestBeat(1f / (4f * 0.8f)), 3);
        Assert.Equal(2.2f * 0.9f, KitLightPatterns.CrestBeat(3f / (4f * 0.8f)), 3);
    }
}
