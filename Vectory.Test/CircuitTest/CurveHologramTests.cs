using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Chevrons holográficos y luz naranja de curva (etapa 5 de circuito-suelo-pianos-barrera, 15.1): pruebas 16–19 de la spec.
public class CurveHologramTests
{
    private const float Lap = 2000f;
    private const float Half = 20f;

    private static readonly List<TrackSpan> Warning = new() { new TrackSpan(300f, 400f) };

    // ---- 16. Paneles ----

    [Fact]
    public void Panels_one_per_chevron_and_row_at_19_m_on_the_outer_side()
    {
        List<ChevronSpot> spots = CurveChevronLayout.Layout(Warning, _ => 0.8f);

        List<HologramPanel> panels = HologramLayout.Layout(spots, Half);

        Assert.Equal(30, panels.Count);
        Assert.All(panels, p => Assert.Equal(KitSide.Left, p.Side));
        Assert.All(panels, p => Assert.Equal(-19f, p.Lateral, 4));
        Assert.Equal(15, panels.Count(p => p.Height == 1.0f));
        Assert.Equal(15, panels.Count(p => p.Height == 2.25f));
        // Orden de buildHolo: la fila baja del tramo y luego la alta, ids 1, 2, 3…
        Assert.Equal(Enumerable.Range(1, 30), panels.Select(p => p.Id));
        Assert.Equal(1.0f, panels[14].Height);
        Assert.Equal(2.25f, panels[15].Height);
        Assert.Equal(308f, panels[15].S, 3);
        Assert.Empty(HologramLayout.Layout(CurveChevronLayout.Layout(new List<TrackSpan>(), _ => 1f), Half));
    }

    [Fact]
    public void Panels_of_a_left_turn_go_on_the_right_barrier()
    {
        var warnings = new List<TrackSpan> { new(300f, 400f), new(600f, 650f) };
        List<ChevronSpot> spots = CurveChevronLayout.Layout(warnings, w => w.Start < 500f ? 0.8f : -0.8f);

        List<HologramPanel> panels = HologramLayout.Layout(spots, Half);

        Assert.All(panels.Where(p => p.S > 500f), p => Assert.Equal(19f, p.Lateral, 4));
        // El segundo tramo empieza su fila baja tras las dos filas del primero
        HologramPanel first = panels.First(p => p.S > 500f);
        Assert.Equal(31, first.Id);
        Assert.Equal(1.0f, first.Height);
    }

    // ---- 17. CurveOrangeSpans ----

    [Fact]
    public void Orange_factor_fades_in_and_out_over_3_m_on_the_outer_side_only()
    {
        CurveOrangeSpans orange = CurveOrangeSpans.FromWarnings(Warning, _ => 0.8f, Lap);

        Assert.Equal(0f, orange.Factor(299f, KitSide.Left), 4);
        Assert.Equal(0f, orange.Factor(401f, KitSide.Left), 4);
        Assert.Equal(0.5f, orange.Factor(301.5f, KitSide.Left), 4);
        Assert.Equal(0.5f, orange.Factor(398.5f, KitSide.Left), 4);
        Assert.Equal(1f, orange.Factor(350f, KitSide.Left), 4);
        Assert.Equal(0f, orange.Factor(350f, KitSide.Right), 4);
    }

    [Fact]
    public void Orange_span_across_the_finish_works_the_same()
    {
        var warnings = new List<TrackSpan> { new(1950f, 2050f) };
        CurveOrangeSpans orange = CurveOrangeSpans.FromWarnings(warnings, _ => 0.8f, Lap);

        Assert.Equal(1f, orange.Factor(1990f, KitSide.Left), 4);
        Assert.Equal(1f, orange.Factor(10f, KitSide.Left), 4);
        Assert.Equal(0.5f, orange.Factor(48.5f, KitSide.Left), 4);
        Assert.Equal(0f, orange.Factor(60f, KitSide.Left), 4);
        Assert.Equal(0f, CurveOrangeSpans.Empty.Factor(10f, KitSide.Left));
    }

    // ---- 18. Color de la fila ----

    [Fact]
    public void Row_light_turns_orange_on_the_outer_side_and_stays_blue_opposite()
    {
        CurveOrangeSpans orange = CurveOrangeSpans.FromWarnings(Warning, _ => 0.8f, Lap);
        var blue = new Vector3(0x4A, 0x7D, 0xFF) / 255f;
        var orangeColor = new Vector3(0xFF, 0x9D, 0x32) / 255f;

        Assert.Equal(orangeColor, orange.LightColor(blue, orangeColor, 350f, KitSide.Left));
        Assert.Equal(blue, orange.LightColor(blue, orangeColor, 350f, KitSide.Right));
    }

    // ---- 19. Barrido del holograma ----

    [Fact]
    public void Hologram_sweep_is_the_chevron_sweep_times_1_2()
    {
        Assert.Equal(3.48f, KitLightPatterns.HoloSweep(0.5f), 3);
        Assert.Equal(0.84f, KitLightPatterns.HoloSweep(0f), 2);
    }
}
