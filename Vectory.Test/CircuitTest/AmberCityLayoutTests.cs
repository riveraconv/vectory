using System.Numerics;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Effects;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Prueba del trazado de Amber City (spec docs/circuito-amber-1-trazado.md, 7, pruebas 1–7): el circuito, el cruce en el que
// la pista pasa por encima de sí misma y que los demás circuitos siguen con la búsqueda de siempre
public class AmberCityLayoutTests
{
    private const string Name = "amber_city_layout";
    private const float Dt = 1f / 60f;
    private const float LowerCrossing = 1407f;   // s del cruce por abajo y por arriba
    private const float UpperCrossing = 3744f;
    private const float SlabEdge = 21.6f;

    private static readonly Lazy<TrackFrame> Amber = new(() => TrackFile.Load(Name).Frame());

    // La búsqueda en planta de antes de esta spec, tal cual
    private static int PlanNearest(TrackFrame frame, float x, float z)
    {
        int best = 0;
        float bestDist = float.MaxValue;
        for (int i = 0; i < frame.Count; i++)
        {
            float dx = x - frame.Plan[i].X;
            float dz = z - frame.Plan[i].Z;
            float d = dx * dx + dz * dz;
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return best;
    }

    private static float LapGap(float a, float b, float lap)
    {
        float gap = MathF.Abs(a - b) % lap;
        return MathF.Min(gap, lap - gap);
    }

    // Un punto sobre la pista: height m en vertical por encima de su superficie
    private static Vector3 Over(TrackFrame frame, float s, float lateral, float height) =>
        frame.PointAt(s, lateral, 0f) + Vector3.UnitY * height;

    // ---- 1. El circuito ----

    [Fact]
    public void File_LengthCheckpointsAndCurves_WithoutWarnings()
    {
        TrackFile file = TrackFile.Load(Name);
        var warnings = new List<string>();
        TrackFrame frame = file.Frame(warnings);

        Assert.Equal(Name, file.Id);
        Assert.True(file.IsTest);
        Assert.InRange(frame.LapLength, 6904f, 6908f);
        Assert.Equal(5, CenterlineBuilder.CheckpointIndices(file.Centerline(), file.CheckpointCount).Count);
        Assert.Equal(10, TrackAnalysis.Analyze(frame.Points, file.TrackWidth, Array.Empty<float>(), 8, maxBanking: frame.MaxAbsBank).Turns);

        // Los mismos avisos que mira Track al cargarlo
        frame.CheckLimits(35f, 15f, warnings);
        Assert.Equal(10, TrackElementValidation.ValidateSpans(file.CurveWarnings, frame.LapLength, "CurveWarnings", 0f, warnings).Count);
        Assert.Single(TrackElementValidation.ValidateCrests(file.CrestWarnings, frame.LapLength, warnings));
        Assert.Empty(warnings);
    }

    // ---- 2. El cruce ----

    [Theory]
    [InlineData(1350f, 1470f)]
    [InlineData(3690f, 3800f)]
    public void Crossing_AlwaysFindsItsOwnTrack(float from, float to)
    {
        TrackFrame frame = Amber.Value;
        int planMistakes = 0;
        for (float s = from; s <= to; s += 2f)
            for (float lateral = -17f; lateral <= 17f; lateral += 1f)
                foreach (float height in new[] { 2f, 8f })
                {
                    Vector3 p = Over(frame, s, lateral, height);
                    string where = $"s {s}, lateral {lateral}, altura {height}";

                    SurfacePoint under = frame.SurfaceUnder(p.X, p.Z, p.Y);
                    Assert.True(LapGap(under.Distance, s, frame.LapLength) < 0.5f, $"{where}: SurfaceUnder en s {under.Distance}");
                    Assert.Equal(lateral, under.Lateral, 0.05f);
                    Assert.Equal(height, under.Height, 0.05f);
                    Assert.True(LapGap(frame.Closest(p).Distance, s, frame.LapLength) < 2f, $"{where}: Closest");

                    float nearest = frame.Cumulative[frame.NearestIndex(p.X, p.Z, p.Y)];
                    Assert.True(LapGap(nearest, s, frame.LapLength) < 5f, $"{where}: NearestIndex en s {nearest}");
                    if (LapGap(frame.Cumulative[PlanNearest(frame, p.X, p.Z)], s, frame.LapLength) > 100f)
                        planMistakes++;
                }
        Assert.True(planMistakes > 100);   // solo en planta fallaba: la prueba pasa por el cruce de verdad
    }

    // Los efectos que buscan la pista con la altura de la nave: marcas y choques entre naves
    [Theory]
    [InlineData(LowerCrossing)]
    [InlineData(UpperCrossing)]
    public void Crossing_MarksAndCrashesStayOnTheirTrack(float s)
    {
        TrackFrame frame = Amber.Value;
        foreach (float lateral in new[] { -15f, -5f, 5f, 15f })
        {
            FramePoint f = frame.At(s);
            Vector3 p = Over(frame, s, lateral, 2f);

            GroundSpot spot = DriftContact.Ground(frame, p, new Vector2(f.PlanTangent.X, f.PlanTangent.Z), 0f, 0f);
            Assert.Equal(p.Y - 2f, spot.Point.Y, 0.05f);

            CrashEvent? crash = CrashEvent.Ships(frame, 0, 1, ImpactLevel.Strong, true, GrazeKind.None, GrazeKind.Side, p, Vector2.Zero,
                CollisionFxSettings.Default);
            Assert.True(LapGap(crash!.Value.AxisDistance, s, frame.LapLength) < 0.5f);
        }
    }

    // ---- 3. La vuelta entera ----

    [Theory]
    [InlineData(17f, 2f)]
    [InlineData(0f, 2f)]
    [InlineData(-17f, 2f)]
    [InlineData(17f, 8f)]
    [InlineData(0f, 8f)]
    [InlineData(-17f, 8f)]
    public void Lap_TheDistanceAdvancesWithoutJumps(float lateral, float height)
    {
        TrackFrame frame = Amber.Value;
        float lap = frame.LapLength;
        Vector3 start = Over(frame, 0f, lateral, height);
        float previous = frame.SurfaceUnder(start.X, start.Z, start.Y).Distance;
        int previousIndex = frame.NearestIndex(start.X, start.Z, start.Y);

        // Hasta pasada la meta. NearestIndex es lo que cuenta los checkpoints: tampoco salta ni retrocede
        for (float s = 2f; s < lap + 10f; s += 2f)
        {
            Vector3 p = Over(frame, s, lateral, height);
            float distance = frame.SurfaceUnder(p.X, p.Z, p.Y).Distance;
            Assert.InRange((distance - previous + lap) % lap, 1f, 3f);
            previous = distance;

            int index = frame.NearestIndex(p.X, p.Z, p.Y);
            Assert.InRange((index - previousIndex + frame.Count) % frame.Count, 0, 2);
            previousIndex = index;
        }
    }

    // ---- 4. Los demás circuitos, como antes ----

    [Theory]
    [InlineData("circuit_01", false)]
    [InlineData("test_oval", false)]
    [InlineData("test_hills", false)]
    [InlineData("circuit_tunnel_test", false)]
    [InlineData(Name, true)]
    public void OnlyAmberCityCrossesItself(string name, bool crosses) =>
        Assert.Equal(crosses, TrackFile.Load(name).Frame().CrossesItself);

    // Dos rectas paralelas a 42 m con la misma cuesta: cerca, pero ninguna pasa por encima de la otra
    [Fact]
    public void CloseParallelStretchesAtTheSameHeightAreNotACrossing()
    {
        var points = new List<Vector3>();
        for (int z = 0; z < 400; z += 4)
            points.Add(new Vector3(0f, 0f, -z));
        for (int i = 0; i < 16; i++)
            points.Add(new Vector3(21f - 21f * MathF.Cos(i * MathF.PI / 16f), 0f, -400f - 21f * MathF.Sin(i * MathF.PI / 16f)));
        for (int z = 400; z > 0; z -= 4)
            points.Add(new Vector3(42f, 0f, -z));
        for (int i = 0; i < 16; i++)
            points.Add(new Vector3(21f + 21f * MathF.Cos(i * MathF.PI / 16f), 0f, 21f * MathF.Sin(i * MathF.PI / 16f)));
        float lap = CenterlineBuilder.CumulativeDistances(points)[points.Count];
        TrackFrame Hills(float first, float second) => new(points, new TrackProfile(
            new[]
            {
                new Vector2(0f, 0f), new Vector2(200f, first), new Vector2(400f, 0f), new Vector2(lap * 0.5f, 0f),
                new Vector2(lap * 0.5f + 200f, second), new Vector2(lap * 0.5f + 400f, 0f)
            }, lap));

        Assert.False(Hills(20f, 20f).CrossesItself);
        Assert.True(Hills(20f, -20f).CrossesItself);
    }

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_oval")]
    [InlineData("test_hills")]
    [InlineData("circuit_tunnel_test")]
    public void OtherCircuits_TheSearchIsTheOldOneToTheBit(string name)
    {
        TrackFrame frame = TrackFile.Load(name).Frame();
        var random = new Random(5);
        for (int i = 0; i < 1500; i++)
        {
            // También fuera de la pista y muy por encima o por debajo
            Vector3 p = frame.PointAt(random.NextSingle() * frame.LapLength, random.NextSingle() * 80f - 40f, 0f)
                + Vector3.UnitY * (random.NextSingle() * 120f - 60f);
            Assert.Equal(PlanNearest(frame, p.X, p.Z), frame.NearestIndex(p.X, p.Z, p.Y));

            // La altura solo entra en Height
            SurfacePoint with = frame.SurfaceUnder(p.X, p.Z, p.Y);
            SurfacePoint without = frame.SurfaceUnder(p.X, p.Z, 0f);
            Assert.Equal(without.Frame, with.Frame);
            Assert.Equal(without.Lateral, with.Lateral);
            Assert.Equal(without.SurfaceY, with.SurfaceY);
            Assert.Equal(p.Y - with.SurfaceY, with.Height);
        }
    }

    // ---- 5. Contactos ----

    private sealed class FakeShip : IContactShip
    {
        private readonly bool _useHull;
        private Vector3 _position;

        public FakeShip(int id, Vector3 position, float s, bool useHull)
        {
            Id = id;
            _useHull = useHull;
            _position = PreviousPosition = position;
            TrackFrame frame = Amber.Value;
            Vector3 ahead = frame.At(s).PlanTangent;
            Physics.SetTrack(frame, BarrierGeometry.Offset(40f, BarrierGeometry.DefaultGap));
            Physics.Place(position, MathF.Atan2(-ahead.X, -ahead.Z), 50f, ShipPhysicsSettings.Default.Boost);
            // Un primer paso sin moverla, para la superficie
            Physics.AfterMove(ref _position, Physics.Dynamics.Velocity, false, Shape.HalfWidth, ShipPhysicsSettings.Default, Dt);
        }

        public int Id { get; }
        public ShipShape Shape => ShipShape.From(VectorShip.Definition.Visual);
        public HullShape? ContactHull => _useHull ? VectorShip.Definition.Visual.CollisionShape : null;
        public ShipPhysics Physics { get; } = new();
        public Vector3 Position => _position;
        public Vector3 PreviousPosition { get; }
        public PassableState Passable { get; } = new();
        public bool CanCollide => true;
        public Slipstream Slipstream { get; } = new();

        public void MoveBy(Vector2 delta)
        {
            _position += new Vector3(delta.X, 0f, delta.Y);
            Physics.AfterContactMove(ref _position);
        }
    }

    private static ShipContactSolver Solve(FakeShip a, FakeShip b, float lap)
    {
        var solver = new ShipContactSolver { LapLength = lap };
        solver.Solve(new IContactShip[] { a, b }, Dt);
        return solver;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Contact_OneOverTheOtherDoNotTouch(bool hull)
    {
        TrackFrame frame = Amber.Value;
        Vector3 above = Over(frame, UpperCrossing, 0f, 2f);
        SurfacePoint lower = frame.SurfaceUnder(above.X, above.Z, above.Y - 39f);
        Assert.True(LapGap(lower.Distance, LowerCrossing, frame.LapLength) < 10f);
        var below = new Vector3(above.X, lower.SurfaceY + 2f, above.Z);

        FakeShip Top() => new(0, above, UpperCrossing, hull);
        FakeShip Bottom() => new(1, below, lower.Distance, hull);

        ShipContactSolver solver = Solve(Top(), Bottom(), frame.LapLength);
        Assert.Empty(solver.Events);
        Assert.False(solver.Touched(0) || solver.Touched(1));
        // Sin mirar la vuelta sí chocaban: cada una está a la misma altura sobre su pista
        Assert.NotEmpty(Solve(Top(), Bottom(), 0f).Events);
    }

    // Juntas en la misma pista, en el cruce y a los dos lados de la meta
    [Theory]
    [InlineData(UpperCrossing, UpperCrossing + 2f, true)]
    [InlineData(UpperCrossing, UpperCrossing + 2f, false)]
    [InlineData(LowerCrossing, LowerCrossing + 2f, true)]
    [InlineData(LowerCrossing, LowerCrossing + 2f, false)]
    [InlineData(-1f, 1f, true)]
    [InlineData(-1f, 1f, false)]
    public void Contact_TogetherOnTheSameTrackTouch(float first, float second, bool hull)
    {
        TrackFrame frame = Amber.Value;
        var a = new FakeShip(0, Over(frame, first, 0f, 2f), first, hull);
        var b = new FakeShip(1, Over(frame, second, 2f, 2f), second, hull);

        ShipContactEvent e = Assert.Single(Solve(a, b, frame.LapLength).Events);

        // La altura del contacto lleva a su pista
        SurfacePoint at = frame.SurfaceUnder(e.Point.X, e.Point.Y, e.Height);
        Assert.True(LapGap(at.Distance, (first + frame.LapLength) % frame.LapLength, frame.LapLength) < 10f);
    }

    // ---- 6. Checkpoints y meta ----

    [Theory]
    [InlineData(0f)]
    [InlineData(17f)]
    [InlineData(-17f)]
    public void Lap_FiveCheckpointsAndTheFinishInOrder(float lateral)
    {
        TrackFile file = TrackFile.Load(Name);
        TrackFrame frame = Amber.Value;
        List<int> checkpoints = CenterlineBuilder.CheckpointIndices(file.Centerline(), file.CheckpointCount);
        var detector = new LineCrossingDetector(frame.Count);
        var crossed = new List<int>();

        // A 100 m/s y 60 pasos por segundo, de pasada la meta a pasada la meta
        for (float s = 10f; s < frame.LapLength + 10f; s += 100f / 60f)
        {
            Vector3 p = Over(frame, s, lateral, 2f);
            detector.Update(frame.NearestIndex(p.X, p.Z, p.Y));
            for (int i = 0; i < checkpoints.Count; i++)
                if (detector.Crossed(checkpoints[i]))
                    crossed.Add(i);
            if (detector.Crossed(0))
                crossed.Add(-1);
        }

        Assert.Equal(new[] { 0, 1, 2, 3, 4, -1 }, crossed);
    }

    // ---- 7. Haces ----

    [Fact]
    public void Anchors_NoneGoesThroughTheTrackBelow()
    {
        TrackFrame frame = Amber.Value;
        Vector3[] all = AnchorField.Tops(frame.At, frame.LapLength, SlabEdge);
        Vector3[] kept = AnchorField.WithoutCrossings(all, frame, SlabEdge);

        // Los dos de s 3.735 y el izquierdo de s 3.780 (en cada estación, primero el derecho), que pasa a 1,7 m del canto
        int[] removed = Enumerable.Range(0, all.Length).Where(i => !kept.Contains(all[i])).ToArray();
        Assert.Equal(new[] { 2 * 83, 2 * 83 + 1, 2 * 84 + 1 }, removed);

        // Y con otra cuenta: la losa a cada metro, sin otro tramo debajo de los que quedan
        FramePoint[] slab = Enumerable.Range(0, (int)frame.LapLength).Select(s => frame.At(s)).ToArray();
        for (int i = 0; i < all.Length; i++)
        {
            if (removed.Contains(i))
                continue;
            foreach (FramePoint f in slab)
            {
                float y = all[i].Y - f.Position.Y;
                if (y <= 0f || y > AnchorField.DefaultLength || LapGap(f.Distance, i / 2 * 45f, frame.LapLength) < 100f)
                    continue;
                Vector3 rel = all[i] - f.Position;
                Assert.False(MathF.Abs(Vector3.Dot(rel, f.PlanTangent)) < 0.6f && MathF.Abs(Vector3.Dot(rel, f.PlanRight)) < SlabEdge,
                    $"haz {i} sobre s {f.Distance}");
            }
        }
    }

    [Theory]
    [InlineData("circuit_01")]
    [InlineData("test_oval")]
    [InlineData("test_hills")]
    [InlineData("circuit_tunnel_test")]
    public void Anchors_TheOtherCircuitsKeepThemAll(string name)
    {
        TrackFrame frame = TrackFile.Load(name).Frame();
        Vector3[] all = AnchorField.Tops(frame.At, frame.LapLength, SlabEdge);

        Assert.Same(all, AnchorField.WithoutCrossings(all, frame, SlabEdge));
    }
}
