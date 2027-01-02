using System;
using System.Linq;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Effects;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.EffectsTests;

// Marcas del trompo (spec docs/naves-12-choques.md, 10.1)
public class SpinMarkFieldTests
{
    private const float HalfWidth = 2.5f;

    // Un paso con la nave mirando a −Z en el suelo plano
    private static void Step(SpinMarkField field, float z, bool leaves = true, int ship = 0, float time = 0f, float x = 0f) =>
        field.Step(ship, leaves, null, null, 20f, new Vector3(x, 2f, z), -Vector2.UnitY, HalfWidth, time);

    [Theory]
    [InlineData(true, 0f, 0f, false, true)]         // en trompo, siempre
    [InlineData(true, 0f, 0f, true, false)]         // en el aire, no
    [InlineData(false, 0.74f, 9.1f, false, true)]   // cruzada
    [InlineData(false, 0.74f, -9.1f, false, true)]
    [InlineData(false, 0.74f, 8.9f, false, false)]
    [InlineData(false, 0.76f, 30f, false, false)]
    [InlineData(false, 0.3f, 30f, true, false)]
    [InlineData(false, 1f, 30f, false, false)]      // derrape de siempre
    public void They_come_out_in_a_spin_or_very_crossed(bool spinning, float grip, float side, bool airborne, bool expected) =>
        Assert.Equal(expected, SpinMarkField.Leaves(spinning, grip, side, airborne));

    // Dos, a ±0,72 × semiancho y 2 m detrás, a 4 cm del suelo; un trozo cada 0,3 m como mínimo
    [Fact]
    public void Two_marks_behind_the_ship()
    {
        var field = new SpinMarkField(100);
        Step(field, 0f);
        Step(field, -0.2f);
        Assert.Equal(0, field.Added);
        Step(field, -0.4f, time: 1.5f);
        Assert.Equal(2, field.Added);
        Assert.True(Vector3.Distance(new Vector3(-1.8f, 0.04f, 2f), field[0].From) < 1e-4f);
        Assert.True(Vector3.Distance(new Vector3(-1.8f, 0.04f, 1.6f), field[0].To) < 1e-4f);
        Assert.Equal((Vector3.UnitY, 1.5f), (field[0].Up, field[0].Time));
        Assert.Equal(1.8f, field[1].To.X, 4);
        Step(field, -1.4f);
        Assert.Equal(field[0].To, field[2].From);
    }

    [Fact]
    public void Lifting_off_or_jumping_cuts_them()
    {
        var field = new SpinMarkField(100);
        Step(field, 0f);
        Step(field, -1f);
        Step(field, -2f, leaves: false);
        Step(field, -3f);
        Assert.Equal(2, field.Added);
        Step(field, -4f);
        Assert.Equal(4, field.Added);
        Assert.Equal(-1f, field[2].From.Z, 4);
        // Un salto de posición: ni un trozo hasta allí, y sigue desde el sitio nuevo
        Step(field, -300f);
        Assert.Equal(4, field.Added);
        Step(field, -301f);
        Assert.Equal(-298f, field[4].From.Z, 3);
    }

    [Fact]
    public void Each_ship_has_its_own_and_the_oldest_are_reused()
    {
        var field = new SpinMarkField(6);
        for (int i = 0; i < 3; i++)
        {
            Step(field, -i, ship: 0);
            Step(field, -i, ship: 1, x: 10f);
        }
        Assert.Equal(8, field.Added);
        for (int i = 0; i < field.Capacity; i++)
            Assert.Equal(1f, Vector3.Distance(field[i].From, field[i].To), 3);
        Assert.True(field[0].From.X > 5f && field[1].From.X > 5f);   // las dos últimas, en los huecos de las dos primeras
    }

    // Rojo vivo al nacer, a un tercio al medio segundo y apagada a los 6 s, sin subir nunca
    [Fact]
    public void They_cool_down_and_go_off()
    {
        Assert.Equal((1f, 1f), SpinMarkField.Glow(0f));
        Assert.InRange(SpinMarkField.Glow(0.5f).Heat, 0.3f, 0.36f);
        Assert.InRange(SpinMarkField.Glow(3f).Brightness, 0.1f, 0.2f);
        Assert.InRange(SpinMarkField.Glow(5.99f).Brightness, 0f, 0.001f);
        Assert.Equal((0f, 0f), SpinMarkField.Glow(6f));
        for (float age = 0.05f; age < 6f; age += 0.05f)
        {
            Assert.True(SpinMarkField.Glow(age).Heat < SpinMarkField.Glow(age - 0.05f).Heat);
            Assert.True(SpinMarkField.Glow(age).Brightness < SpinMarkField.Glow(age - 0.05f).Brightness);
        }
    }

    // Una punta que pasa de la barrera corta su trazo (la otra sigue), y al volver no une con lo de antes
    [Fact]
    public void A_tip_past_the_barrier_cuts_only_its_mark()
    {
        TrackFile file = TrackFile.Load("circuit_01");
        TrackFrame track = file.Frame();
        float barrier = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap);
        var field = new SpinMarkField(200);
        void At(float distance, float lateral)
        {
            FramePoint f = track.At(distance);
            var forward = Vector2.Normalize(new Vector2(f.PlanTangent.X, f.PlanTangent.Z));
            field.Step(0, true, track, null, barrier, f.PointAt(lateral, 2f), forward, HalfWidth, 0f);
        }
        At(100f, barrier - 3f);
        At(101f, barrier - 3f);
        Assert.Equal(2, field.Added);
        // La derecha queda 1,3 m fuera; la izquierda, dentro
        At(102f, barrier - 0.5f);
        At(103f, barrier - 0.5f);
        Assert.Equal(4, field.Added);
        for (int i = 2; i < field.Added; i++)
            Assert.True(track.SurfaceUnder(field[i].To.X, field[i].To.Z, field[i].To.Y).Lateral < barrier - 2f);
        // Vuelve dentro: la derecha empieza de nuevo, sin trozo desde donde se cortó
        At(104f, barrier - 3f);
        Assert.Equal(5, field.Added);
        At(105f, barrier - 3f);
        Assert.Equal(7, field.Added);
    }

    // Pegadas al suelo, también en cuestas y peraltes y sobre los pianos; ninguna fuera de la barrera
    [Theory]
    [InlineData("test_hills")]
    [InlineData("circuit_01")]
    public void They_stick_to_the_ground(string circuit)
    {
        TrackFile file = TrackFile.Load(circuit);
        TrackFrame track = file.Frame();
        float half = file.TrackWidth * 0.5f, barrier = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap);
        var kerbs = new TrackVisualSurface(new[] { new KerbSpan(0f, track.LapLength * 0.5f, KitSide.Right) }, half, track.LapLength);
        var field = new SpinMarkField(20000);
        int raised = 0;
        for (int i = 0; i * 1.5f < track.LapLength; i++)
        {
            FramePoint f = track.At(i * 1.5f);
            float spin = i * 0.12f;
            field.Step(0, true, track, kerbs, barrier, f.PointAt(half - 2.5f, 2f), new Vector2(MathF.Sin(spin), MathF.Cos(spin)), HalfWidth, 0f);
        }
        Assert.True(field.Added > 1000);
        for (int i = 0; i < Math.Min(field.Added, field.Capacity); i++)
        {
            SurfacePoint p = track.SurfaceUnder(field[i].To.X, field[i].To.Z, field[i].To.Y);
            float height = (field[i].To.Y - p.SurfaceY) * p.Frame.Normal.Y;
            float extra = kerbs.Extra(p.Distance, p.Lateral);
            raised += extra > 0.05f ? 1 : 0;
            // La marca se levanta por la normal: en el bisel del piano, que cae 13 cm en 28, eso la corre unos centímetros de lado
            float inner = kerbs.Extra(p.Distance, p.Lateral - 0.1f), outer = kerbs.Extra(p.Distance, p.Lateral + 0.1f);
            Assert.InRange(height, 0.03f + MathF.Min(extra, MathF.Min(inner, outer)), 0.05f + MathF.Max(extra, MathF.Max(inner, outer)));
            Assert.True(MathF.Abs(p.Lateral) < barrier);
        }
        Assert.True(raised > 20);
    }
}
