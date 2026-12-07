using System.Numerics;
using System.Text.RegularExpressions;
using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Montaje del suelo, los pianos y la barrera del kit (spec docs/circuito-suelo-pianos-barrera.md, 12, pruebas 1, 2 y
// 4–7): KerbPlanner, colocaciones planificadas, chevrons de curva, tramo de cresta, Replaces de las fichas y límites.
// Las firmas de los 4 circuitos las vigila TunnelTestCircuitTests (las piezas no entran en ella).
public class TrackKitMountTests
{
    // ---- Ejes de prueba: tangente en planta a partir de la curvatura (+ a la derecha) ----

    // Rumbo θ(s) integrando la curvatura por tramos (inicio, fin, curvatura); tangente (sin θ, 0, −cos θ)
    private static Func<float, Vector3> Path(params (float Start, float End, float K)[] turns) => s =>
    {
        float theta = 0f;
        foreach ((float a, float b, float k) in turns)
            theta += k * Math.Clamp(s - a, 0f, b - a);
        return new Vector3(MathF.Sin(theta), 0f, -MathF.Cos(theta));
    };

    private static List<KerbSpan> Side(List<KerbSpan> spans, KitSide side) => spans.Where(k => k.Side == side).ToList();

    // ---- 1. KerbPlanner con Circuit_Tunnel-Test ----

    [Fact]
    public void Kerbs_TunnelTestCircuitApexInsideAndExitOutside()
    {
        TrackFrame frame = TrackFile.Load("circuit_tunnel_test").Frame();

        List<KerbSpan> spans = KerbPlanner.Plan(s => frame.At(s).PlanTangent, frame.LapLength, new KerbPlannerSettings());

        List<KerbSpan> right = Side(spans, KitSide.Right);
        List<KerbSpan> left = Side(spans, KitSide.Left);
        Assert.Equal(2, right.Count);
        Assert.Equal(2, left.Count);
        Assert.InRange(right[0].Start, 426.5f, 430.5f);
        Assert.InRange(right[0].End, 642.5f, 646.5f);
        Assert.InRange(right[1].Start, 1497.5f, 1501.5f);
        Assert.InRange(right[1].End, 1713.5f, 1717.5f);
        Assert.InRange(left[0].Start, 681.8f, 685.8f);
        Assert.InRange(left[0].End, 840f, 844f);
        Assert.InRange(left[1].Start, 1752.8f, 1756.8f);
        Assert.InRange(left[1].End, 1911f, 1915f);
    }

    [Fact]
    public void Kerbs_AnSCurveGivesTwoCurvesAndTheSameTurnMerges()
    {
        var settings = new KerbPlannerSettings();

        List<KerbCurve> s = KerbPlanner.Curves(Path((200f, 300f, 0.01f), (305f, 405f, -0.01f)), 1000f, settings);
        List<KerbCurve> same = KerbPlanner.Curves(Path((200f, 300f, 0.01f), (305f, 405f, 0.01f)), 1000f, settings);

        Assert.Equal(2, s.Count);
        Assert.Equal(1, s[0].Sign);
        Assert.Equal(-1, s[1].Sign);
        Assert.Single(same);
        Assert.InRange(same[0].Start, 197f, 201f);
        Assert.InRange(same[0].End, 404f, 408f);
    }

    // ---- 2. KerbPlanner: recta, a mano, meta y cortos ----

    [Fact]
    public void Kerbs_NothingOnAStraightOrAWideCurve()
    {
        Assert.Empty(KerbPlanner.Plan(Path(), 1000f, new KerbPlannerSettings()));
        Assert.Empty(KerbPlanner.Plan(Path((200f, 600f, 1f / 800f)), 1000f, new KerbPlannerSettings()));
    }

    [Fact]
    public void Kerbs_AnExitThatCrossesTheFinishIsCutThere()
    {
        // Curva a la derecha de 900 a 980: salida por fuera (izquierda) de ≈ 964 a ≈ 1040
        List<KerbSpan> left = Side(KerbPlanner.Plan(Path((900f, 980f, 0.01f)), 1000f, new KerbPlannerSettings()), KitSide.Left);

        Assert.Equal(2, left.Count);
        Assert.Equal(0f, left[0].Start);
        Assert.InRange(left[0].End, 38f, 42f);
        Assert.InRange(left[1].Start, 962f, 966f);
        Assert.Equal(1000f, left[1].End);
    }

    [Fact]
    public void Kerbs_ShorterThanTheMinimumAreDropped()
    {
        // Curva de ≈ 44 m: vértice de ≈ 19 m, salida de ≈ 69 m
        var settings = new KerbPlannerSettings { MinKerb = 25f };

        List<KerbSpan> spans = KerbPlanner.Plan(Path((300f, 342f, 0.01f)), 1000f, settings);

        Assert.Empty(Side(spans, KitSide.Right));
        Assert.Single(Side(spans, KitSide.Left));
    }

    [Fact]
    public void Planned_WithoutSpansTakesThePlannerAndWithSpansKeepsThem()
    {
        var planned = new List<KerbSpan> { new(100f, 150f, KitSide.Right), new(160f, 220f, KitSide.Left), new(400f, 450f, KitSide.Right) };
        var raw = new List<KitPlacementInput>
        {
            new() { PieceId = "kerb_ramp", Side = KitSide.Both },
            new() { PieceId = "barrier_panels", Side = KitSide.Both },
        };
        KitSpanPlanner Planner(string id) => id == "kerb_ramp" ? KitSpanPlanner.Kerbs : KitSpanPlanner.None;

        List<KitPlacementInput> auto = TrackKitPlanning.ExpandPlanned(raw, Planner, () => planned);

        Assert.Equal(3, auto.Count);
        KitPlacementInput right = auto.Single(p => p.PieceId == "kerb_ramp" && p.Side == KitSide.Right);
        KitPlacementInput left = auto.Single(p => p.PieceId == "kerb_ramp" && p.Side == KitSide.Left);
        Assert.Equal(new[] { new Vector2(100f, 150f), new Vector2(400f, 450f) }, right.Spans);
        Assert.Equal(new[] { new Vector2(160f, 220f) }, left.Spans);
        List<KitPlacement> valid = TrackKitLayout.Validate(auto,
            id => id == "kerb_ramp" ? KitPieceKind.Spans : KitPieceKind.Continuous, 1000f, new List<string>());
        Assert.Equal(3, valid.Count);

        // A mano: se usan esos y el planificador ni se llama
        var manual = new List<KitPlacementInput> { new() { PieceId = "kerb_ramp", Side = KitSide.Left, Spans = new[] { new Vector2(10f, 30f) } } };
        List<KitPlacementInput> kept = TrackKitPlanning.ExpandPlanned(manual, Planner, () => throw new InvalidOperationException());
        Assert.Same(manual[0], Assert.Single(kept));
    }

    [Fact]
    public void Planned_OnlyTheSidesOfThePlacement()
    {
        var planned = new List<KerbSpan> { new(100f, 150f, KitSide.Right), new(160f, 220f, KitSide.Left) };
        var raw = new List<KitPlacementInput> { new() { PieceId = "kerb_ramp", Side = KitSide.Left } };

        List<KitPlacementInput> result = TrackKitPlanning.ExpandPlanned(raw, _ => KitSpanPlanner.Kerbs, () => planned);

        Assert.Equal(KitSide.Left, Assert.Single(result).Side);
    }

    [Fact]
    public void Floor_OnlyTheDrawnStyleStays()
    {
        var raw = new List<KitPlacementInput>
        {
            new() { PieceId = "track_slab" }, new() { PieceId = "floor_wet" }, new() { PieceId = "floor_wipeout" },
        };
        FloorStyle FloorOf(string id) => id switch
        {
            "floor_wet" => FloorStyle.WetComposite,
            "floor_wipeout" => FloorStyle.WipeoutHD,
            _ => FloorStyle.Random
        };

        Assert.Equal(new[] { "track_slab", "floor_wet" },
            TrackKitPlanning.KeepFloor(raw, FloorOf, FloorStyle.WetComposite).Select(p => p.PieceId));
        Assert.Equal(new[] { "track_slab", "floor_wipeout" },
            TrackKitPlanning.KeepFloor(raw, FloorOf, FloorStyle.WipeoutHD).Select(p => p.PieceId));
    }

    // ---- 4. Chevrons ----

    [Fact]
    public void Chevrons_RightTurnGoOnTheLeftBarrierEverySixMetres()
    {
        var warnings = new List<TrackSpan> { new(300f, 400f) };

        List<ChevronSpot> spots = CurveChevronLayout.Layout(warnings, _ => 0.8f);

        Assert.All(spots, c => Assert.Equal(KitSide.Left, c.Side));
        Assert.Equal(308f, spots[0].S, 3);
        Assert.Equal(392f, spots[^1].S, 3);
        Assert.Equal(15, spots.Count);
        Assert.Empty(CurveChevronLayout.Layout(new List<TrackSpan>(), _ => 1f));
        Assert.All(CurveChevronLayout.Layout(warnings, _ => -0.8f), c => Assert.Equal(KitSide.Right, c.Side));
    }

    [Fact]
    public void Chevrons_OnePointPieceOnTheFaceOfEachBarrierThatCarriesThem()
    {
        var spots = new List<ChevronSpot> { new(308f, KitSide.Left), new(500f, KitSide.Right) };
        var raw = new List<KitPlacementInput>
        {
            new() { PieceId = "barrier_panels", Side = KitSide.Both },
            new() { PieceId = "barrier_panels", Side = KitSide.Left },   // repetida: no duplica
            new() { PieceId = "track_slab" },
        };

        List<KitPlacementInput> chevrons = TrackKitPlanning.Chevrons(raw,
            id => id == "barrier_panels" ? "barrier_chevron" : "", spots, 20f);

        Assert.Equal(2, chevrons.Count);
        Assert.All(chevrons, c => Assert.Equal("barrier_chevron", c.PieceId));
        Assert.Equal(308f, chevrons[0].At);
        Assert.Equal(-20.49f, chevrons[0].Lateral, 4);
        Assert.Equal(500f, chevrons[1].At);
        Assert.Equal(20.49f, chevrons[1].Lateral, 4);
        Assert.Empty(TrackKitPlanning.Chevrons(raw, id => id == "barrier_panels" ? "barrier_chevron" : "",
            new List<ChevronSpot>(), 20f));
    }

    // ---- 5. Cresta ----

    [Fact]
    public void Crest_OrangeFrom955To1045WithAFade()
    {
        var crests = new List<float> { 1000f };

        TrackSpan span = Assert.Single(CrestStripe.Spans(crests));
        Assert.Equal(955f, span.Start);
        Assert.Equal(1045f, span.End);
        Assert.Equal(1f, CrestStripe.Weight(1000f, crests, 3000f));
        Assert.Equal(1f, CrestStripe.Weight(956.5f, crests, 3000f));
        Assert.Equal(0.5f, CrestStripe.Weight(955f, crests, 3000f), 4);
        Assert.Equal(0.5f, CrestStripe.Weight(1045f, crests, 3000f), 4);
        Assert.Equal(0f, CrestStripe.Weight(953.5f, crests, 3000f));
        Assert.Equal(0f, CrestStripe.Weight(1200f, crests, 3000f));
        // Da la vuelta por la meta
        Assert.Equal(1f, CrestStripe.Weight(2990f, new List<float> { 20f }, 3000f));
    }

    // ---- 6. Replaces de las fichas ----

    private static string[] FichaReplaces(string folder, string id)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(System.IO.Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        string text = File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "assets", "track_kit", folder, id + ".tres"));
        Match m = Regex.Match(text, @"^Replaces = PackedStringArray\(([^)]*)\)", RegexOptions.Multiline);
        return m.Success ? Regex.Matches(m.Groups[1].Value, "\"([^\"]*)\"").Select(x => x.Groups[1].Value).ToArray() : Array.Empty<string>();
    }

    [Fact]
    public void Replaces_TheKitRemovesFloorLinesBarrierLinesAndChevronsOnly()
    {
        var warnings = new List<string>();
        var items = new List<(IReadOnlyList<string>, KitSide)>
        {
            (FichaReplaces("track_slab", "track_slab"), KitSide.Both),
            (FichaReplaces("floor_wet", "floor_wet"), KitSide.Both),
            (FichaReplaces("kerb_ramp", "kerb_ramp"), KitSide.Both),
            (FichaReplaces("barrier_panels", "barrier_panels"), KitSide.Both),
            (FichaReplaces("barrier_panels", "barrier_chevron"), KitSide.Both),
        };

        HashSet<string> removed = KitVisuals.Collect(items, warnings);

        Assert.Empty(warnings);
        Assert.Equal(new HashSet<string>(KitVisuals.Known), removed);
        Assert.Equal(new[] { KitVisuals.TrackLines }, FichaReplaces("floor_wipeout", "floor_wipeout"));
    }

    [Fact]
    public void Replaces_ChevronKeysFollowTheSideOfThePlacement()
    {
        var items = new List<(IReadOnlyList<string>, KitSide)>
        {
            (new[] { KitVisuals.CurveChevronsLeft, KitVisuals.CurveChevronsRight }, KitSide.Right),
        };

        Assert.Equal(new[] { KitVisuals.CurveChevronsRight }, KitVisuals.Collect(items, null));
    }

    // ---- 7. Física ----

    [Fact]
    public void Barrier_TheCollisionLimitStaysAtHalfWidthPlusHalfAMetre()
    {
        Assert.Equal(20.5f, BarrierGeometry.Offset(40f, BarrierGeometry.DefaultGap), 4);
    }
}
