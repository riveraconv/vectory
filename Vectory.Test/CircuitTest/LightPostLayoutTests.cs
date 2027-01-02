using System.Numerics;
using Vectory.Circuit;
using Vectory.Ghost;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Postes de luz, montaje (spec docs/circuito-postes.md, 9, pruebas 1–5 y 8): cifras de 4.6 en los 4 circuitos, lados,
// zonas prohibidas, búsqueda de hueco del pórtico, colocación con peralte y firmas.
public class LightPostLayoutTests
{
    private static readonly LightPostSettings Defaults = new();
    private static readonly PostStyle[] SidePosts = { PostStyle.Mast, PostStyle.Halo, PostStyle.LedArm };

    // Los datos de un circuito real, como los pasa Track.BuildLightPosts
    private static LightPostTrack Track(string name)
    {
        TrackFile file = TrackFile.Load(name);
        TrackFrame frame = file.Frame();
        List<Vector3> line = file.Centerline();
        float[] cumulative = CenterlineBuilder.CumulativeDistances(line);
        LightPostTrack track = LightPostTrack.From(frame);
        track.Tunnels = file.Tunnels.Select(t => new TrackSpan(t.X, t.Y)).ToList();
        track.Checkpoints = CenterlineBuilder.CheckpointIndices(line, file.CheckpointCount).Select(i => cumulative[i]).ToList();
        track.Crests = file.CrestWarnings;
        track.Exclusions = LightPostLayout.ValidateExclusions(file.PostExclusions, frame.LapLength, null);
        return track;
    }

    // Un circuito inventado a partir de la curvatura (+ a la derecha); la tangente vuelve al rumbo inicial en la meta
    private static LightPostTrack Synthetic(float lap, params (float Start, float End, float K)[] turns) => new()
    {
        LapLength = lap,
        PlanTangent = s =>
        {
            float theta = 0f;
            foreach ((float a, float b, float k) in turns)
                theta += k * Math.Clamp(s - a, 0f, b - a);
            return new Vector3(MathF.Sin(theta), 0f, -MathF.Cos(theta));
        },
        BankDegrees = _ => 0f
    };

    private static List<float> Positions(LightPostPlan plan) => plan.Spots.Select(p => p.S).ToList();

    private static void AssertGap(LightPostPlan plan, float lap, float min)
    {
        for (int i = 0; i < plan.Spots.Count; i++)
        {
            float gap = LightPostLayout.LapDistance(plan.Spots[(i + 1) % plan.Spots.Count].S, plan.Spots[i].S, lap);
            Assert.True(gap >= min - 0.01f, $"s {plan.Spots[i].S}: {gap} m al siguiente");
        }
    }

    // ---- 1. Cifras de 4.6 ----

    [Theory]
    [InlineData("circuit_01", 52, 36, 4)]
    [InlineData("test_oval", 24, 12, 2)]
    [InlineData("test_hills", 32, 12, 6)]
    [InlineData("circuit_tunnel_test", 31, 10, 9)]
    public void Posts_CountsOfEachCircuit(string name, int curve, int straight, int skipped)
    {
        LightPostTrack track = Track(name);
        foreach (PostStyle style in SidePosts)
        {
            LightPostPlan plan = LightPostLayout.Plan(style, track, Defaults);
            Assert.Equal((curve, straight, skipped),
                (plan.Spots.Count(p => p.OnCurve), plan.Spots.Count(p => !p.OnCurve), plan.Skipped.Count));
            AssertGap(plan, track.LapLength, 30f);
            Assert.Equal(plan.Spots, LightPostLayout.Plan(style, Track(name), Defaults).Spots);
        }
    }

    [Theory]
    [InlineData("circuit_01", 31, new[] { 2609, 2730, 2851, 3458 })]
    [InlineData("test_oval", 9, new[] { 307, 429, 1165, 1287 })]
    [InlineData("test_hills", 10, new[] { 417, 536, 655, 1012, 1131, 1488, 1607, 1726 })]
    [InlineData("circuit_tunnel_test", 15, new[] { 893, 1012, 1131 })]
    public void Gantries_CountsAndSkippedSitesOfEachCircuit(string name, int placed, int[] skipped)
    {
        LightPostTrack track = Track(name);

        LightPostPlan plan = LightPostLayout.Plan(PostStyle.Gantry, track, Defaults);

        Assert.Equal(skipped, plan.Skipped.Select(s => (int)MathF.Round(s)).ToArray());
        Assert.Equal(placed, plan.Spots.Count);
        Assert.All(plan.Spots, p => Assert.Equal(KitSide.Both, p.Side));
        AssertGap(plan, track.LapLength, 80f);
        Assert.Equal(plan.Spots, LightPostLayout.Plan(PostStyle.Gantry, Track(name), Defaults).Spots);
    }

    [Theory]
    [InlineData("circuit_01", PostStyle.Mast)]
    [InlineData("test_oval", PostStyle.Halo)]
    [InlineData("test_hills", PostStyle.LedArm)]
    [InlineData("circuit_tunnel_test", PostStyle.Gantry)]
    [InlineData("amber_city_layout", PostStyle.Mast)]
    public void EachCircuitHasItsStyle(string name, PostStyle style)
    {
        // Mast es el valor por defecto: Godot puede quitar su línea del .tres al guardarlo
        Assert.Equal(style, TrackFile.Load(name).PostStyle);
    }

    // ---- 2. Lados ----

    [Fact]
    public void Curves_AlwaysOnTheOutside()
    {
        // Derecha de 200 a 500 e izquierda de 600 a 900
        LightPostPlan plan = LightPostLayout.Plan(PostStyle.Mast, Synthetic(1200f, (200f, 500f, 0.01f), (600f, 900f, -0.01f)), Defaults);

        List<LightPostSpot> right = plan.Spots.Where(p => p.OnCurve && p.S < 550f).ToList();
        List<LightPostSpot> left = plan.Spots.Where(p => p.OnCurve && p.S > 550f).ToList();
        Assert.Equal(10, right.Count);
        Assert.Equal(10, left.Count);
        Assert.All(right, p => Assert.Equal(KitSide.Left, p.Side));
        Assert.All(left, p => Assert.Equal(KitSide.Right, p.Side));
    }

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_oval")]
    [InlineData("test_hills")]
    public void Curves_OfTheRealCircuitsAreOnTheOutside(string name)
    {
        LightPostTrack track = Track(name);
        foreach (LightPostSpot p in LightPostLayout.Plan(PostStyle.Mast, track, Defaults).Spots.Where(p => p.OnCurve))
        {
            // El giro de ± 15 m, contra la muestra suelta
            float k = KerbPlanner.Curvature(track.PlanTangent, p.S, 15f, track.LapLength);
            Assert.True(k > 0f ? p.Side == KitSide.Left : p.Side == KitSide.Right, $"s {p.S}: {k}, {p.Side}");
        }
    }

    [Fact]
    public void Straights_AlternateAlsoWhenOneIsSkipped()
    {
        LightPostTrack track = Synthetic(600f);
        LightPostPlan all = LightPostLayout.Plan(PostStyle.Mast, track, Defaults);
        track.Exclusions = new[] { new TrackSpan(140f, 160f) };
        LightPostPlan cut = LightPostLayout.Plan(PostStyle.Mast, track, Defaults);

        Assert.Equal(new[] { 30f, 90f, 150f, 210f, 270f, 330f, 390f, 450f, 510f, 570f }, Positions(all));
        for (int i = 0; i < all.Spots.Count; i++)
            Assert.Equal(i % 2 == 0 ? KitSide.Right : KitSide.Left, all.Spots[i].Side);
        Assert.Equal(new[] { 150f }, cut.Skipped);
        Assert.Equal(all.Spots.Where(p => p.S != 150f), cut.Spots);
    }

    [Fact]
    public void Straights_TheCounterGoesOnAndTheOneThatCrossesTheFinishIsTheLast()
    {
        // Rectas de 300 a 480 (3 postes) y de 800 a 1.000 + 120 (5): empieza la primera después de la meta, por la derecha
        LightPostPlan plan = LightPostLayout.Plan(PostStyle.Mast, Synthetic(1000f, (120f, 300f, 0.01f), (480f, 800f, 0.01f)), Defaults);

        List<LightPostSpot> first = plan.Spots.Where(p => !p.OnCurve && p.S is > 300f and < 480f).ToList();
        List<LightPostSpot> last = plan.Spots.Where(p => !p.OnCurve && p.S is < 120f or > 800f)
            .OrderBy(p => p.S < 120f ? p.S + 1000f : p.S).ToList();
        // Las curvas se alargan ~1 m con el muestreo: la primera recta se queda en 2
        Assert.Equal(new[] { KitSide.Right, KitSide.Left }, first.Take(2).Select(p => p.Side));
        KitSide next = first.Count % 2 == 0 ? KitSide.Right : KitSide.Left;
        Assert.NotEmpty(last);
        Assert.Equal(next, last[0].Side);
        for (int i = 1; i < last.Count; i++)
            Assert.NotEqual(last[i - 1].Side, last[i].Side);
    }

    [Fact]
    public void Straights_ShorterThanSixtyMetresHaveNone()
    {
        LightPostPlan plan = LightPostLayout.Plan(PostStyle.Mast, Synthetic(1000f, (100f, 300f, 0.01f), (350f, 550f, 0.01f)), Defaults);

        Assert.DoesNotContain(plan.Spots, p => !p.OnCurve && p.S is > 290f and < 360f);
    }

    [Fact]
    public void Curves_ACurveThatCrossesTheFinishAndTheStraightsAfterIt()
    {
        // Derecha de 900 a 100 (cruza la meta) e izquierda de 300 a 500: rectas de ~197 m (3 postes) y ~397 m (6)
        LightPostPlan plan = LightPostLayout.Plan(PostStyle.Mast,
            Synthetic(1000f, (0f, 100f, 0.01f), (300f, 500f, -0.01f), (900f, 1000f, 0.01f)), Defaults);

        List<LightPostSpot> crossing = plan.Spots.Where(p => p.OnCurve && p.S is < 150f or > 850f).ToList();
        Assert.Equal(6, crossing.Count);
        Assert.Equal(3, crossing.Count(p => p.S < 150f));
        Assert.All(crossing, p => Assert.Equal(KitSide.Left, p.Side));
        // La primera recta después de la meta empieza por la derecha y el contador sigue en la otra
        const KitSide R = KitSide.Right, L = KitSide.Left;
        Assert.Equal(new[] { R, L, R, L, R, L, R, L, R }, plan.Spots.Where(p => !p.OnCurve).Select(p => p.Side));
        Assert.Empty(plan.Skipped);
    }

    // ---- 3. Zonas prohibidas ----

    [Fact]
    public void Forbidden_TunnelsAndMouths()
    {
        LightPostTrack track = Synthetic(1000f);
        track.Tunnels = new[] { new TrackSpan(500f, 700f) };
        foreach (bool gantry in new[] { false, true })
        {
            Assert.False(LightPostLayout.IsForbidden(459.9f, gantry, track, Defaults));
            Assert.True(LightPostLayout.IsForbidden(460.1f, gantry, track, Defaults));
            Assert.True(LightPostLayout.IsForbidden(600f, gantry, track, Defaults));
            Assert.True(LightPostLayout.IsForbidden(739.9f, gantry, track, Defaults));
            Assert.False(LightPostLayout.IsForbidden(740.1f, gantry, track, Defaults));
        }
        // El margen de una boca pegada a la meta sigue al otro lado
        track.Tunnels = new[] { new TrackSpan(20f, 200f) };
        Assert.True(LightPostLayout.IsForbidden(980.1f, false, track, Defaults));
        Assert.False(LightPostLayout.IsForbidden(979.9f, false, track, Defaults));
    }

    [Fact]
    public void Forbidden_FinishAndCheckpointsWithMoreRoomForTheGantry()
    {
        LightPostTrack track = Synthetic(1000f);
        track.Checkpoints = new[] { 400f };
        foreach (float gate in new[] { 0f, 400f })
        {
            foreach (int sign in new[] { -1, 1 })
            {
                float At(float d) => (gate + sign * d + 1000f) % 1000f;
                Assert.True(LightPostLayout.IsForbidden(At(11.9f), false, track, Defaults));
                Assert.False(LightPostLayout.IsForbidden(At(12.1f), false, track, Defaults));
                Assert.True(LightPostLayout.IsForbidden(At(39.9f), true, track, Defaults));
                Assert.False(LightPostLayout.IsForbidden(At(40.1f), true, track, Defaults));
            }
        }
    }

    [Theory]
    [InlineData(500f)]
    [InlineData(20f)]    // la zona empieza antes de la meta
    [InlineData(900f)]   // y aquí acaba después
    public void Forbidden_CrestsFrom70BeforeTo260After(float crest)
    {
        LightPostTrack track = Synthetic(1000f);
        track.Crests = new[] { crest };
        float At(float d) => (crest + d + 1000f) % 1000f;
        foreach (bool gantry in new[] { false, true })
        {
            Assert.False(LightPostLayout.IsForbidden(At(-70.5f), gantry, track, Defaults));
            Assert.True(LightPostLayout.IsForbidden(At(-69.5f), gantry, track, Defaults));
            Assert.True(LightPostLayout.IsForbidden(At(259.5f), gantry, track, Defaults));
            Assert.False(LightPostLayout.IsForbidden(At(260.5f), gantry, track, Defaults));
        }
    }

    [Fact]
    public void Forbidden_ExclusionsAlsoAcrossTheFinish()
    {
        var warnings = new List<string>();
        var raw = new Vector2[] { new(300f, 350f), new(950f, 50f), new(200f, 200f), new(-5f, 10f), new(990f, 1010f), new(float.NaN, 10f) };
        LightPostTrack track = Synthetic(1000f);
        track.Exclusions = LightPostLayout.ValidateExclusions(raw, 1000f, warnings);

        Assert.Equal(2, track.Exclusions.Count);
        Assert.Equal(4, warnings.Count);
        foreach (bool gantry in new[] { false, true })
        {
            foreach (float s in new[] { 300f, 325f, 350f, 950f, 999f, 45f, 50f })
                Assert.True(LightPostLayout.IsForbidden(s, gantry, track, Defaults), $"s {s}");
            foreach (float s in new[] { 299f, 351f, 949f, 51f })
                Assert.False(LightPostLayout.IsForbidden(s, gantry, track, Defaults), $"s {s}");
        }
    }

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_oval")]
    [InlineData("test_hills")]
    [InlineData("circuit_tunnel_test")]
    [InlineData("amber_city_layout")]
    public void Forbidden_NoneOfThePlacedOnesIsInAZone(string name)
    {
        LightPostTrack track = Track(name);
        Assert.All(LightPostLayout.Plan(PostStyle.Mast, track, Defaults).Spots,
            p => Assert.False(LightPostLayout.IsForbidden(p.S, false, track, Defaults)));
        Assert.All(LightPostLayout.Plan(PostStyle.Gantry, track, Defaults).Spots,
            p => Assert.False(LightPostLayout.IsForbidden(p.S, true, track, Defaults)));
    }

    // ---- 4. Pórtico ----

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_oval")]
    [InlineData("test_hills")]
    [InlineData("circuit_tunnel_test")]
    [InlineData("amber_city_layout")]
    public void Gantry_OnlyOnFlatTrackWithAWideEnoughRadius(string name)
    {
        LightPostTrack track = Track(name);
        foreach (LightPostSpot p in LightPostLayout.Plan(PostStyle.Gantry, track, Defaults).Spots)
        {
            foreach (float d in new[] { -10f, 0f, 10f })
            {
                float s = (p.S + d + track.LapLength) % track.LapLength;
                Assert.True(MathF.Abs(track.BankDegrees(s)) <= 0.1f, $"s {s}: peralte");
                Assert.True(MathF.Abs(KerbPlanner.Curvature(track.PlanTangent, s, 2f, track.LapLength)) <= 1f / 140f, $"s {s}: radio");
            }
        }
    }

    [Fact]
    public void Gantry_LooksForRoomForwardFirst()
    {
        // Sitios en 60, 180, 300, 420 y 540 (vuelta de 600)
        LightPostTrack track = Synthetic(600f);
        Assert.Equal(new[] { 60f, 180f, 300f, 420f, 540f }, Positions(LightPostLayout.Plan(PostStyle.Gantry, track, Defaults)));

        // Libre a los dos lados a la misma distancia: hacia delante
        track.Exclusions = new[] { new TrackSpan(293f, 307f) };
        Assert.Contains(310f, Positions(LightPostLayout.Plan(PostStyle.Gantry, track, Defaults)));

        // Más cerca hacia atrás
        track.Exclusions = new[] { new TrackSpan(293f, 312f) };
        Assert.Contains(290f, Positions(LightPostLayout.Plan(PostStyle.Gantry, track, Defaults)));

        // Sin hueco en ±40: no se pone
        track.Exclusions = new[] { new TrackSpan(259f, 341f) };
        LightPostPlan none = LightPostLayout.Plan(PostStyle.Gantry, track, Defaults);
        Assert.Equal(new[] { 300f }, none.Skipped);
        Assert.Equal(new[] { 60f, 180f, 420f, 540f }, Positions(none));
    }

    [Theory]
    [InlineData(339f, 340f)]   // el único hueco, a +40
    [InlineData(341f, 260f)]   // y a -40
    public void Gantry_SearchReachesFortyMetres(float end, float expected)
    {
        LightPostTrack track = Synthetic(600f);
        track.Exclusions = new[] { new TrackSpan(261f, end) };

        LightPostPlan plan = LightPostLayout.Plan(PostStyle.Gantry, track, Defaults);

        Assert.Equal(new[] { 60f, 180f, expected, 420f, 540f }, Positions(plan));
        Assert.Empty(plan.Skipped);
    }

    [Fact]
    public void Gantry_KeepsTheGapWithTheOnesAlreadyPlacedAlsoAcrossTheFinish()
    {
        // El de 180 se va a 220 (a 80 justos del de 300)
        LightPostTrack track = Synthetic(600f);
        track.Exclusions = new[] { new TrackSpan(141f, 219f) };
        Assert.Equal(new[] { 60f, 220f, 300f, 420f, 540f }, Positions(LightPostLayout.Plan(PostStyle.Gantry, track, Defaults)));

        // Con 90 m de separación, el de 300 ya no cabe en su sitio
        var wide = new LightPostSettings { GantryMinGap = 90f };
        Assert.Equal(new[] { 60f, 220f, 310f, 420f, 540f }, Positions(LightPostLayout.Plan(PostStyle.Gantry, track, wide)));

        // Al cerrar la vuelta: el primero queda en 45, así que el último, que solo tiene hueco desde 566, está a 79 m o menos
        track.Exclusions = new[] { new TrackSpan(46f, 119f), new TrackSpan(499f, 565f) };
        LightPostPlan closing = LightPostLayout.Plan(PostStyle.Gantry, track, Defaults);
        Assert.Contains(45f, Positions(closing));
        Assert.Contains(540f, closing.Skipped);
    }

    [Fact]
    public void Gantry_NotWithBankOrATightRadiusAtTenMetres()
    {
        LightPostTrack track = Synthetic(1000f, (300f, 400f, 1f / 130f), (600f, 700f, 1f / 150f));
        Assert.False(LightPostLayout.GantryFits(292f, track, Defaults));
        Assert.True(LightPostLayout.GantryFits(287f, track, Defaults));
        Assert.True(LightPostLayout.GantryFits(650f, track, Defaults));

        track.BankDegrees = s => s > 850f ? 0.2f : 0.1f;
        Assert.True(LightPostLayout.GantryFits(835f, track, Defaults));
        Assert.False(LightPostLayout.GantryFits(845f, track, Defaults));
    }

    // ---- 5. Colocación con peralte ----

    [Fact]
    public void Banked_PostAndBaseMeetOnTheTrack()
    {
        TrackFrame frame = TrackFile.Load("test_hills").Frame();
        // En el peralte de 25° (en llano y con pendiente donde la haya), en la bajada y en el de 12°
        foreach (float s in new[] { 400f, 650f, 730f, 1100f, 1600f })
        {
            FramePoint f = frame.At(s);
            foreach (KitSide side in new[] { KitSide.Right, KitSide.Left })
            {
                float sign = side == KitSide.Left ? -1f : 1f;
                foreach (PostStyle style in SidePosts)
                {
                    bool lip = style == PostStyle.LedArm;
                    var joint = lip ? new Vector3(0.78f, 2.96f, 0f) : new Vector3(1.75f, 0f, 0f);
                    Vector3 want = frame.PointAt(s, sign * (20f + joint.X), joint.Y);

                    LightPostFrame post = LightPostLayout.PostFrame(f, style, side, 20f);
                    LightPostFrame plate = LightPostLayout.BaseFrame(f, side, 20f);

                    Assert.True(Vector3.Distance(want, post.PointAt(joint, side)) < 0.01f, $"{style} s {s} {side}: poste");
                    Assert.True(Vector3.Distance(want, plate.PointAt(joint, side)) < 0.01f, $"{style} s {s} {side}: base");
                    // El poste, vertical y girado en planta; la base, con la normal y la tangente de la pista
                    Assert.True(Vector3.Distance(Vector3.UnitY, post.Y) < 1e-5f);
                    Assert.True(Vector3.Distance(f.PlanTangent, post.Z) < 1e-5f);
                    Assert.True(Vector3.Distance(f.Normal, plate.Y) < 1e-5f);
                    Assert.True(Vector3.Distance(f.Tangent, plate.Z) < 1e-5f);
                    // El brazo (x negativa) mira a la pista
                    Assert.True(sign * Vector3.Dot(post.PointAt(new Vector3(-4f, 12f, 0f), side) - want, f.PlanRight) < 0f);
                    // Rotaciones sin reflejo: la izquierda va con otra malla, no con escala negativa
                    Assert.Equal(1f, Vector3.Dot(Vector3.Cross(post.X, post.Y), post.Z), 4);
                    Assert.Equal(1f, Vector3.Dot(Vector3.Cross(plate.X, plate.Y), plate.Z), 4);
                }
            }
        }
        Assert.Equal(-25f, frame.At(650f).Bank * 180f / MathF.PI, 1);
    }

    [Fact]
    public void Gantry_StandsOnTheAxis()
    {
        FramePoint f = TrackFile.Load("circuit_tunnel_test").Frame().At(100f);

        LightPostFrame g = LightPostLayout.PostFrame(f, PostStyle.Gantry, KitSide.Both, 20f);

        Assert.Equal(f.Position, g.Origin);
        Assert.True(Vector3.Distance(f.PointAt(21.85f, 0f), g.PointAt(new Vector3(21.85f, 0f, 0f), KitSide.Both)) < 0.01f);
    }

    // ---- 8. Sin postes, tipo forzado y firmas ----

    [Fact]
    public void None_PlansNothing()
    {
        LightPostPlan plan = LightPostLayout.Plan(PostStyle.None, Track("circuit_01"), Defaults);

        Assert.Empty(plan.Spots);
        Assert.Empty(plan.Skipped);
        Assert.Null(LightPostLayout.PieceId(PostStyle.None));
    }

    [Fact]
    public void Force_GoesOverTheStyleOfTheCircuit()
    {
        Assert.Equal(PostStyle.Halo, LightPostLayout.Resolve(default, PostStyle.Halo));
        Assert.Equal(PostStyle.None, LightPostLayout.Resolve(ForcedPostStyle.None, PostStyle.Halo));
        foreach (PostStyle style in Enum.GetValues<PostStyle>())
            Assert.Equal(style, LightPostLayout.Resolve(Enum.Parse<ForcedPostStyle>(style.ToString()), PostStyle.Mast));
    }

    [Theory]
    [InlineData("circuit_01", "57dfd23466f3c04b")]
    [InlineData("test_oval", "6c12e71554827e1b")]
    [InlineData("test_hills", "6799b548b08beb9f")]
    [InlineData("circuit_tunnel_test", "113fd53c6b53585f")]
    public void Signatures_OfTheFourCircuitsAreUnchanged(string name, string signature)
    {
        TrackFile file = TrackFile.Load(name);
        TrackFrame frame = file.Frame();

        Assert.Equal(signature, TrackSignature.Compute(frame.Points, file.TrackWidth, frame.SampleBanks));
    }

    // ---- Fichas ----

    [Theory]
    [InlineData(PostStyle.Mast)]
    [InlineData(PostStyle.Gantry)]
    [InlineData(PostStyle.Halo)]
    [InlineData(PostStyle.LedArm)]
    public void Pieces_PointToObjectsOfTheManifest(PostStyle style)
    {
        string folder = Path.Combine(Root(), "assets", "track_kit", "light_posts");
        KitManifest manifest = KitManifest.Parse(File.ReadAllText(Path.Combine(folder, "light_posts.manifest.json")))!;
        string id = LightPostLayout.PieceId(style);
        string[] lines = File.ReadAllLines(Path.Combine(folder, id + ".tres"));
        string Field(string field) => lines.FirstOrDefault(l => l.StartsWith(field + " = "))?[(field.Length + 3)..].Trim('"') ?? "";

        Assert.Equal(id, Field("Id"));
        Assert.Equal(((int)KitAutoPlace.LightPosts).ToString(), Field("AutoPlace"));
        Assert.Equal("", Field("Replaces"));
        Assert.Equal(KitManifestObject.Point, manifest.Object(Field("Object")).Role);
        if (style == PostStyle.Gantry)
            Assert.Equal("", Field("BaseObject"));
        else
            Assert.Equal(KitManifestObject.Point, manifest.Object(Field("BaseObject")).Role);
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        return dir!.FullName;
    }
}
