using System;
using System.Linq;
using System.Numerics;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Bocas de sustentación (spec docs/naves-7-idle.md, 2 y 9, prueba 10), con los manifiestos reales de los scripts de Blender
public class HullLiftTests
{
    private const float Millimetre = 0.001f;
    private const float SlotFactor = 1.24f;   // radio de la ranura, en r
    private const float LipDrop = 0.18f;      // lo que baja el labio de la campana desde el asiento, en r

    private static HullManifest Of(string ship) => ship switch
    {
        "vector" => Hull3DTests.Manifest,
        "blade" => Hull3DBladeTests.Manifest,
        _ => Hull3DHammerTests.Manifest
    };

    private static string DesignOf(string ship) => ship switch { "vector" => "ship_01", "blade" => "ship_02", _ => "ship_03" };

    // Tabla 2.2: r, y de las delanteras y las traseras x, asiento y z
    [Theory]
    [InlineData("vector", 0.15f, 0.36f, -0.233f, -1.60f, 1.55f, -0.077f, 1.55f)]
    [InlineData("blade", 0.12f, 0.30f, -0.077f, -2.20f, 0.60f, -0.100f, 1.40f)]
    [InlineData("hammer", 0.21f, 1.90f, -0.026f, -2.10f, 0.50f, -0.338f, 1.50f)]
    public void Mouths_AreWhereTheSpecSays(string ship, float r, float fx, float fy, float fz, float rx, float ry, float rz)
    {
        HullManifest m = Of(ship);
        Assert.Equal(new[] { "Lift_FL", "Lift_FR", "Lift_RL", "Lift_RR" }, m.Lift.Select(l => l.Name));
        Vector3[] seats = { new(-fx, fy, fz), new(fx, fy, fz), new(-rx, ry, rz), new(rx, ry, rz) };
        for (int i = 0; i < seats.Length; i++)
        {
            HullManifestLift mouth = m.Lift[i];
            Assert.InRange(Vector3.Distance(mouth.Point, seats[i] - new Vector3(0f, LipDrop * r, 0f)), 0f, Millimetre);
            Assert.Equal(r, mouth.R, 4);
            Assert.Equal(SlotFactor * r, mouth.SlotRadius, 3);
        }
    }

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void Points_SitOnTheirMouth_AndLookDown(string ship)
    {
        HullManifest m = Of(ship);
        Assert.InRange(m.Lift.Count, 2, 8);
        foreach (HullManifestLift mouth in m.Lift)
        {
            HullManifestEmpty point = m.Empty(LiftPieces.PointOf(mouth.Name))!;
            Assert.InRange(Vector3.Distance(point.Point, mouth.Point), 0f, Millimetre);
            Assert.InRange(Vector3.Distance(point.Direction!.Value, -Vector3.UnitY), 0f, Millimetre);
        }
    }

    [Theory]
    [InlineData("vector")]
    [InlineData("blade")]
    [InlineData("hammer")]
    public void NothingGoesBelowTheBelly(string ship)
    {
        HullManifest m = Of(ship);
        float belly = ShipDefinitions.Find(DesignOf(ship)).Visual.BellyY;
        Assert.All(m.Lift, mouth => Assert.True(mouth.Point.Y > belly, mouth.Name));
        Assert.Equal(m.Bounds.Min[1], belly, 2);
    }

    // Tipo propio: ni titilan con el daño ni las toca el realce, porque no entran en el estado de las luces
    [Theory]
    [InlineData("vector", "#D9F4FF")]
    [InlineData("blade", "#EFFFF4")]
    [InlineData("hammer", "#FFE6B8")]
    public void Throats_AreLiftLights_OutsideTheShipLights(string ship, string color)
    {
        HullManifest m = Of(ship);
        foreach (HullManifestLift mouth in m.Lift)
        {
            string glow = LiftPieces.GlowOf(mouth.Name);
            HullManifestLight light = Assert.Single(m.Lights, l => l.Name == glow);
            Assert.Equal(ShipLightType.Lift, ShipLightTypes.Parse(light.Type));
            Assert.Null(light.Halo);
            Assert.Equal(color, m.Piece(glow)!.Emission);
        }
        Assert.False(ShipLightTypes.Flickers(ShipLightType.Lift));
        Assert.DoesNotContain(ShipLightCatalog.From(m), d => d.Name.StartsWith("Lift_"));
        Assert.DoesNotContain(HullContract.For(ShipDefinitions.Find(DesignOf(ship)).Visual.Hull3D!.Style).FlickerLights, n => n.StartsWith("Lift_"));
    }

    // Una nave futura: las piezas que se esperan salen de su lista, con 2 bocas, con 8 y sin ninguna
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(8)]
    public void ExpectedPieces_ComeFromTheManifest(int count)
    {
        string mouths = string.Join(",", Enumerable.Range(0, count).Select(i => $"{{\"name\":\"Lift_{i}\",\"position\":[0,-0.1,{i}],\"r\":0.1,\"slotRadius\":0.124}}"));
        HullManifest m = HullManifest.Parse($"{{\"lift\":[{mouths}]}}")!;
        string[] pieces = LiftPieces.Of(m).ToArray();
        Assert.Equal(count == 0 ? 0 : count + 3, pieces.Distinct().Count());
        Assert.Equal(count, LiftPieces.EmptiesOf(m).Count());
        Assert.Empty(m.MissingLift(pieces));
        Assert.Equal(count == 0 ? 0 : 1, m.MissingLift(pieces.Skip(1)).Count());
    }
}
