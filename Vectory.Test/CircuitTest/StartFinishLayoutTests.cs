using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Meta, semáforo, parrilla y checkpoints del kit (spec docs/circuito-meta-salida.md, 10, prueba 1, y 7): medidas del
// brazo, colocación automática, campos de la parrilla, avisos y Replaces de las fichas. La prueba 10 (firmas) la
// vigila TunnelTestCircuitTests: las piezas no entran en la firma.
public class StartFinishLayoutTests
{
    private const float Lap = 1000f;

    // ---- 1. Cordón inferior del brazo ----

    [Fact]
    public void ArmBottomChord_Is11AtTheTowerAnd13_4AtTheTip()
    {
        Assert.Equal(11f, StartFinishLayout.ArmBottomChord(27f), 4);
        Assert.Equal(13.4f, StartFinishLayout.ArmBottomChord(-23f), 4);
    }

    // ---- Colocación automática ----

    private static readonly (string, KitAutoPlace)[] Pieces =
    {
        ("checkpoint_gantry", KitAutoPlace.Checkpoints),
        ("grid_force_field", KitAutoPlace.GridSlots),
        ("start_finish_tower", KitAutoPlace.Finish),
        ("start_lights_f1", KitAutoPlace.Finish),
    };

    [Fact]
    public void Plan_PutsTheFinishAtZeroOneGantryPerCheckpointAndOneEmitterPerSlot()
    {
        var grid = new List<GridFieldSpot> { new(1, 987f, -10f), new(2, 979f, 10f) };

        List<KitPlacementInput> plan = StartFinishLayout.Plan(Pieces, new[] { 300f, 650f }, grid);

        Assert.Equal(6, plan.Count);
        Assert.All(plan, p => Assert.True(p.Vertical));
        Assert.Equal(new[] { 300f, 650f }, plan.Where(p => p.PieceId == "checkpoint_gantry").Select(p => p.At));
        Assert.Equal(new[] { -10f, 10f }, plan.Where(p => p.PieceId == "grid_force_field").Select(p => p.Lateral));
        Assert.All(plan.Where(p => p.PieceId.StartsWith("start_")), p => Assert.Equal(0f, p.At));
    }

    [Fact]
    public void GridFields_Are4_4mAheadOfTheCenterOfAVectorOnItsSlot()
    {
        List<GridFieldSpot> spots = StartFinishLayout.GridFields(8, 40f, GridSettings.Default, Lap, 4.4f, 4f,
            TrackPlacement.NoseGap);

        Assert.Equal(8, spots.Count);
        // Puesto 1: marca a 12 m; morro a 12,5; centro de VECTOR a 16,5; campo 4,4 m por delante → 12,1 m de la meta
        Assert.Equal(Lap - 12.1f, spots[0].S, 3);
        Assert.Equal(-10f, spots[0].Lateral, 3);
        // Puesto 8: marca a 68 m, a la derecha
        Assert.Equal(Lap - 68.1f, spots[7].S, 3);
        Assert.Equal(10f, spots[7].Lateral, 3);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8 }, spots.Select(s => s.Position));
    }

    // ---- Avisos (7) ----

    [Fact]
    public void Check_WarnsForCheckpointsAndFinishNearATunnel()
    {
        var warnings = new List<string>();
        var tunnels = new List<TrackSpan> { new(400f, 600f), new(995f, 1005f) };

        StartFinishLayout.Check(true, new[] { 300f, 395f, 500f, 615f }, tunnels, null, Lap, 40f, warnings);

        Assert.Equal(3, warnings.Count);
        Assert.Contains(warnings, w => w.Contains("finish"));
        Assert.Contains(warnings, w => w.Contains("checkpoint 2"));
        Assert.Contains(warnings, w => w.Contains("checkpoint 3"));
    }

    [Fact]
    public void Check_WarnsForAPointPieceUnderTheFinishAndForAnotherTrackWidth()
    {
        var warnings = new List<string>();
        var others = new List<(string, float, float)> { ("post", 999f, 30f), ("post", 10f, 30f), ("post", 1f, -40f) };

        StartFinishLayout.Check(true, null, null, others, Lap, 30f, warnings);

        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, w => w.Contains("'post'") && w.Contains("999"));
        Assert.Contains(warnings, w => w.Contains("40 m track"));
    }

    [Fact]
    public void Check_NoWarningsForAGoodCircuit()
    {
        var warnings = new List<string>();

        StartFinishLayout.Check(true, new[] { 300f, 650f }, new List<TrackSpan> { new(400f, 500f) }, null, Lap, 40f, warnings);

        Assert.Empty(warnings);
    }

    // ---- Fichas: lo que sustituye cada una ----

    [Fact]
    public void Replaces_TheFourPiecesRemoveTheOldFinishCheckpointsLightsAndGrid()
    {
        Assert.Equal(new[] { KitVisuals.FinishGate }, TrackKitMountTests.FichaReplaces("start_finish_tower", "start_finish_tower"));
        Assert.Equal(new[] { KitVisuals.StartLights }, TrackKitMountTests.FichaReplaces("start_finish_tower", "start_lights_f1"));
        Assert.Equal(new[] { KitVisuals.CheckpointGates }, TrackKitMountTests.FichaReplaces("checkpoint_gantry", "checkpoint_gantry"));
        Assert.Equal(new[] { KitVisuals.GridMarks }, TrackKitMountTests.FichaReplaces("grid_force_field", "grid_force_field"));
    }
}
