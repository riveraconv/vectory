using System.Numerics;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Luces animadas y luces de la barrera (spec docs/circuito-suelo-pianos-barrera.md, 12, pruebas 8–10), con el parpadeo
// propio de cada luz y el reparto sin saltos de la etapa 3 (decisiones del usuario y del historial).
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

    // ---- Parpadeo propio ----

    [Fact]
    public void Blink_OnForTheDutyOffTheRestWithFades()
    {
        var b = new KitBlinkSettings { Period = 1.6f, Duty = 0.72f, Fade = 0.18f, Low = 0f };

        Assert.Equal(1f, KitLightPatterns.Blink(0.6f, 0f, b), 4);          // encendida
        Assert.Equal(0f, KitLightPatterns.Blink(1.45f, 0f, b), 4);         // apagada
        float rise = KitLightPatterns.Blink(0.09f, 0f, b);                  // a medio fundido
        Assert.InRange(rise, 0.4f, 0.6f);
        Assert.Equal(0.25f, KitLightPatterns.Blink(1.45f, 0f, new KitBlinkSettings { Low = 0.25f }), 4);
    }

    [Fact]
    public void Blink_NeighboursAndSidesAreOutOfStep()
    {
        float a = KitLightPatterns.BlinkPhase(10, false);
        float b = KitLightPatterns.BlinkPhase(11, false);
        float c = KitLightPatterns.BlinkPhase(10, true);

        Assert.True(MathF.Abs(a - b) > 0.2f);
        Assert.Equal(0.5f, MathF.Abs(a - c) % 1f, 4);
    }

    // ---- 10. Luces de la barrera ----

    private static readonly KitBlinkSettings AlwaysOn = new() { Low = 1f };

    // Una luz cada 12 m desde 0 por lado, en una vuelta de 1200 m
    private static List<KitLightPoint> Row(float lap = 1200f, float spacing = 12f, float offset = 0f)
    {
        var points = new List<KitLightPoint>();
        for (float s = offset; s < lap; s += spacing)
        {
            points.Add(new KitLightPoint(new Vector3(20.4f, 1.34f, -s), s, 6f, 16f, "KitBarrierGlow", 1));
            points.Add(new KitLightPoint(new Vector3(-20.4f, 1.34f, -s), s, 6f, 16f, "KitBarrierGlow", -1));
        }
        return points;
    }

    private static List<(float S, int Side, float Energy)> Lit(BarrierLightLayout layout)
    {
        var lit = new List<(float, int, float)>();
        for (int i = 0; i < layout.Slots; i++)
        {
            int p = layout.PointOf(i);
            if (p >= 0)
                lit.Add((layout.Points[p].S, layout.Points[p].Side, layout.EnergyOf(i)));
        }
        return lit;
    }

    [Fact]
    public void Barrier_FourPerSideAroundTheShip()
    {
        var layout = new BarrierLightLayout(Row(), 1200f, 12f);

        layout.Update(100f, 0f, AlwaysOn);

        List<(float S, int Side, float Energy)> lit = Lit(layout);
        Assert.Equal(8, lit.Count);
        foreach (int side in new[] { 1, -1 })
            Assert.Equal(new[] { 84f, 96f, 108f, 120f }, lit.Where(l => l.Side == side).Select(l => l.S).OrderBy(s => s));
    }

    // ---- Difuminado por velocidad (etapa 3, decisión del usuario) ----

    [Fact]
    public void SpeedBlur_ZeroBelowFromOneAboveToAndSmoothBetween()
    {
        Assert.Equal(0f, KitLightPatterns.SpeedBlur(40f, 60f, 100f));
        Assert.Equal(0f, KitLightPatterns.SpeedBlur(60f, 60f, 100f));
        Assert.Equal(0.5f, KitLightPatterns.SpeedBlur(80f, 60f, 100f), 4);
        Assert.Equal(1f, KitLightPatterns.SpeedBlur(100f, 60f, 100f));
        Assert.Equal(1f, KitLightPatterns.SpeedBlur(150f, 60f, 100f));
        Assert.Equal(0.5f, KitLightPatterns.SpeedBlur(-80f, 60f, 100f), 4);   // marcha atrás, igual
    }

    [Fact]
    public void Barrier_RealLightsFadeWithTheBlurAndAreOffAtFullBlur()
    {
        var sharp = new BarrierLightLayout(Row(), 1200f, 12f);
        var half = new BarrierLightLayout(Row(), 1200f, 12f);
        var full = new BarrierLightLayout(Row(), 1200f, 12f);

        sharp.Update(100f, 0f, AlwaysOn);
        half.Update(100f, 0f, AlwaysOn, 0.5f);
        full.Update(100f, 0f, AlwaysOn, 1f);

        for (int i = 0; i < sharp.Slots; i++)
        {
            Assert.Equal(sharp.PointOf(i), full.PointOf(i));   // siguen en su sitio: al frenar vuelven sin recolocarse
            Assert.Equal(sharp.EnergyOf(i) * 0.5f, half.EnergyOf(i), 4);
            Assert.Equal(0f, full.EnergyOf(i));
        }
    }

    [Fact]
    public void Barrier_EnergyZeroAtTheEdgeOfTheWindowAndMoreJustAhead()
    {
        var layout = new BarrierLightLayout(Row(), 1200f, 12f);

        Assert.Equal(0f, layout.Weight(124f, 100f), 4);   // dd = 24 / (2 · 12) = 1
        Assert.Equal(1f, layout.Weight(100f, 100f), 4);
        Assert.True(BarrierLightLayout.Boost(110f, 100f, 1200f) > BarrierLightLayout.Boost(100f, 100f, 1200f));
        Assert.Equal(1.6f, BarrierLightLayout.Boost(110f, 100f, 1200f), 4);
    }

    [Fact]
    public void Barrier_NoJumpWhenALightEntersOrLeaves()
    {
        var layout = new BarrierLightLayout(Row(), 1200f, 12f);
        var before = new Dictionary<(float, int), float>();

        // Al pasar de un tramo al siguiente, la que sale y la que entra valen 0 (o casi)
        layout.Update(107.999f, 0f, AlwaysOn);
        foreach ((float s, int side, float e) in Lit(layout))
            before[(s, side)] = e;
        layout.Update(108.001f, 0f, AlwaysOn);
        foreach ((float s, int side, float e) in Lit(layout))
        {
            float prev = before.TryGetValue((s, side), out float v) ? v : 0f;
            Assert.True(MathF.Abs(e - prev) < 0.01f, $"light at {s} jumped from {prev} to {e}");
        }
        Assert.True(MathF.Abs(before[(84f, 1)]) < 0.01f);
    }

    [Fact]
    public void Barrier_KeepsItsLightsInPlaceAndWrapsAtTheFinish()
    {
        var layout = new BarrierLightLayout(Row(), 1200f, 12f);
        layout.Update(100f, 0f, AlwaysOn);
        var slotOf = new Dictionary<int, int>();
        for (int i = 0; i < layout.Slots; i++)
            slotOf[layout.PointOf(i)] = i;

        layout.Update(110f, 0f, AlwaysOn);
        for (int i = 0; i < layout.Slots; i++)
        {
            int p = layout.PointOf(i);
            if (slotOf.TryGetValue(p, out int old))
                Assert.Equal(old, i);   // la que sigue en el grupo no cambia de luz
        }

        layout.Update(5f, 0f, AlwaysOn);
        Assert.Equal(new[] { 0f, 12f, 24f, 1188f },
            Lit(layout).Where(l => l.Side == 1).Select(l => l.S).OrderBy(s => s));
    }

    [Fact]
    public void Barrier_EnergyFollowsTheBlinkOfEachLight()
    {
        var layout = new BarrierLightLayout(Row(), 1200f, 12f);
        var blink = new KitBlinkSettings();

        for (float t = 0f; t < 3f; t += 0.37f)
        {
            layout.Update(100f, t, blink);
            for (int i = 0; i < layout.Slots; i++)
            {
                int p = layout.PointOf(i);
                KitLightPoint q = layout.Points[p];
                float expected = 6f * layout.Weight(q.S, 100f) * BarrierLightLayout.Boost(q.S, 100f, 1200f)
                    * KitLightPatterns.Blink(t, KitLightPatterns.BlinkPhase(layout.IndexInSide(p), q.Side < 0), blink);
                Assert.Equal(expected, layout.EnergyOf(i), 4);
            }
        }
    }
}
