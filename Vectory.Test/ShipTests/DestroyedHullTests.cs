using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Cascos rotos (spec docs/naves-13-destruccion.md, 4.3 y 4.4), con los manifiestos reales de los scripts de Blender
public class DestroyedHullTests
{
    public static IEnumerable<object[]> Ships => ShipDefinitions.All.Select(d => new object[] { d.Id });

    private static string PathOf(string resource)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, resource.Replace("res://", ""));
    }

    private static ShipHull3DProfile Profile(string ship) => ShipDefinitions.Find(ship).Visual.Hull3D!;
    private static DestroyedHullManifest Load(string ship) =>
        DestroyedHullManifest.Parse(File.ReadAllText(PathOf(Profile(ship).DestroyedManifestPath)))!;
    private static HullManifest Healthy(string ship) => HullManifest.Parse(File.ReadAllText(PathOf(Profile(ship).ManifestPath)))!;

    // Los nombres de material de un .glb, de su cabecera JSON
    private static HashSet<string> MaterialsOf(string resource)
    {
        using var reader = new BinaryReader(File.OpenRead(PathOf(resource)));
        reader.ReadBytes(12);
        int length = reader.ReadInt32();
        reader.ReadInt32();
        using var json = System.Text.Json.JsonDocument.Parse(reader.ReadBytes(length));
        return json.RootElement.GetProperty("materials").EnumerateArray().Select(m => m.GetProperty("name").GetString()!).ToHashSet();
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void EveryShip_HasItsDestroyedHull(string ship)
    {
        ShipHull3DProfile profile = Profile(ship);
        Assert.True(profile.HasDestroyedHull);
        Assert.True(File.Exists(PathOf(profile.DestroyedModelPath)));
        Assert.NotEmpty(Load(ship).Meshes);
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void Manifest_HasFourFiresAndItsExtremes(string ship)
    {
        DestroyedHullManifest manifest = Load(ship);
        Assert.Equal(4, manifest.Fire.Count);
        Assert.InRange(manifest.Extremes.Count, 39, 77);
        Assert.All(manifest.Extremes.Concat(manifest.Fire), p => Assert.InRange(p.Length(), 0.01f, 7f));
        Assert.InRange(manifest.Triangles, 1, 130000);
        Assert.InRange(manifest.Meshes.Count, 1, 40);
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void Meshes_HaveAKnownKind_AndTheOnesThatMakeAWreck(string ship)
    {
        DestroyedHullManifest manifest = Load(ship);
        Assert.Equal(manifest.Meshes.Count, manifest.Meshes.Select(m => m.Name).Distinct().Count());
        Assert.DoesNotContain(manifest.Meshes, m => m.Kind == DestroyedPieceKind.Unknown);
        foreach (DestroyedPieceKind kind in new[] { DestroyedPieceKind.Skin, DestroyedPieceKind.Skeleton, DestroyedPieceKind.Guts,
            DestroyedPieceKind.Glass, DestroyedPieceKind.Lights })
            Assert.Contains(manifest.Meshes, m => m.Kind == kind);
    }

    // La pintura se coge del casco sano por el nombre del material: si falta uno, esa pieza saldría sin pintar
    [Theory]
    [MemberData(nameof(Ships))]
    public void Materials_AreTheOnesOfTheHealthyHull_OrItsOwn(string ship)
    {
        HashSet<string> healthy = MaterialsOf(Profile(ship).ModelPath), own = MaterialsOf(Profile(ship).DestroyedModelPath);
        Assert.All(Load(ship).Meshes, m =>
        {
            Assert.Contains(m.Material, own);
            if (!m.HasOwnMaterial)
                Assert.Contains(m.Material, healthy);
        });
    }

    [Theory]
    [MemberData(nameof(Ships))]
    public void PiecesThatDependOnThePaint_FindTheirHealthyPiece(string ship)
    {
        DestroyedHullManifest manifest = Load(ship);
        HullManifest healthy = Healthy(ship);
        var names = manifest.Meshes.Select(m => m.Name).ToHashSet();
        List<string> changing = manifest.Tips.Concat(manifest.LeadingEdges).Concat(manifest.Decals).ToList();
        Assert.All(changing.Concat(manifest.Stripes).Concat(manifest.Pins).Concat(manifest.Hazards), n => Assert.Contains(n, names));
        Assert.All(changing, n => Assert.NotNull(manifest.SourcePiece(n, healthy)));
        // Lo que solo sale con librea se esconde sin ella; las puntas y los bordes se quedan
        Assert.All(manifest.Meshes, m => Assert.Equal(m.Kind is DestroyedPieceKind.Livery or DestroyedPieceKind.Decal,
            manifest.NeedsLivery(m.Name)));
        Assert.NotEmpty(healthy.Livery);
        Assert.Null(manifest.SourcePiece(manifest.Meshes.First(m => m.Kind == DestroyedPieceKind.Skin).Name, healthy));
    }

    [Fact]
    public void MergedDecals_TakeTheDrawingOfTheLeftOne()
    {
        var manifest = new DestroyedHullManifest { Decals = { "Decal_Logo", "Decal_Nose" } };
        var healthy = new HullManifest { Decals = { "Decal_Logo_L", "Decal_Logo_R", "Decal_Nose" } };
        Assert.Equal("Decal_Logo_L", manifest.SourcePiece("Decal_Logo", healthy));
        Assert.Equal("Decal_Nose", manifest.SourcePiece("Decal_Nose", healthy));
    }

    [Theory]
    [InlineData("skin", DestroyedPieceKind.Skin)]
    [InlineData("guts", DestroyedPieceKind.Guts)]
    [InlineData("wing", DestroyedPieceKind.Unknown)]
    [InlineData("99", DestroyedPieceKind.Unknown)]
    [InlineData("", DestroyedPieceKind.Unknown)]
    public void Kind_IsReadByName(string name, DestroyedPieceKind kind) =>
        Assert.Equal(kind, new DestroyedHullMesh { KindName = name }.Kind);

    [Fact]
    public void BrokenText_GivesNull_AndAProfileWithoutPathsHasNoDestroyedHull()
    {
        Assert.Null(DestroyedHullManifest.Parse("{ nope"));
        Assert.Null(DestroyedHullManifest.Parse(""));
        Assert.Null(DestroyedHullManifest.Parse("{ \"meshes\": null }"));
        Assert.False(new ShipHull3DProfile("a", "b", "c", HullStyle.Racing).HasDestroyedHull);
    }

    [Fact]
    public void Heat_CoolsDownWithoutGoingOut()
    {
        Assert.Equal(1.25f, DestroyedHeat.At(0f), 3);
        Assert.Equal(1.25f, DestroyedHeat.At(-1f), 3);
        for (float t = 0f; t < 20f; t += 0.5f)
            Assert.True(DestroyedHeat.At(t + 0.5f) < DestroyedHeat.At(t));
        Assert.InRange(DestroyedHeat.At(5f), 0.70f, 0.75f);
        Assert.Equal(0.42f, DestroyedHeat.At(60f), 3);
        for (float t = 0f; t < 30f; t += 0.07f)
            Assert.InRange(DestroyedHeat.Shown(t), DestroyedHeat.At(t) * 0.7f - 1e-4f, DestroyedHeat.At(t) + 1e-4f);
    }
}
