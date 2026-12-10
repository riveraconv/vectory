using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Spec docs/circuito-meta-salida.md, etapa 4: pruebas 2 a 7
public class StartFinishReactionsTests
{
    private static StartSequence NewSequence() => new(new StartSettings
    {
        FirstLightDelay = 1.0,
        LightInterval = 1.0,
        LightCount = 5,
        GoDuration = 1.0
    });

    private static StartSequence At(double seconds)
    {
        // Un solo paso hasta el momento: sumar décimas en double se queda corto (60 × 0,1 < 6)
        StartSequence s = NewSequence();
        s.Update(seconds);
        return s;
    }

    // 2: columnas del semáforo (la secuencia de carrera, sin cambios) y sin destello en el GO
    [Theory]
    [InlineData(0.5, 0)]
    [InlineData(3.5, 3)]
    [InlineData(5.9, 5)]
    [InlineData(6.0, 0)]
    [InlineData(9.0, 0)]
    public void The_start_lights_light_one_column_per_second_and_go_out_at_GO(double t, int columns)
    {
        Assert.Equal(columns, At(t).LightsOn);
    }

    // 3: cuenta en el marcador
    [Fact]
    public void The_board_counts_READY_then_5_to_1_then_GO_then_race()
    {
        Assert.Equal(BoardMode.Ready, BoardCountdown.Of(true, 0, 5, -3, 0.7).Mode);
        for (int n = 1; n <= 5; n++)
        {
            BoardCountdown c = BoardCountdown.Of(true, n, 5, -1, 0.7);
            Assert.Equal(BoardMode.Number, c.Mode);
            Assert.Equal(6 - n, c.Number);
        }
        BoardCountdown go = BoardCountdown.Of(true, 0, 5, 0, 0.7);
        Assert.Equal(BoardMode.Go, go.Mode);
        Assert.Equal(1.0, go.GoFlash, 6);
        Assert.Equal(BoardMode.Go, BoardCountdown.Of(true, 0, 5, 0.69, 0.7).Mode);
        Assert.Equal(BoardMode.Race, BoardCountdown.Of(true, 0, 5, 0.7, 0.7).Mode);
        Assert.Equal(BoardMode.Race, BoardCountdown.Of(false, 0, 5, -1, 0.7).Mode);
    }

    // 4: destellos
    [Fact]
    public void Flashes_start_at_one_end_at_their_time_and_restart()
    {
        var finish = new KitFlash(0.6);
        Assert.Equal(0, finish.Value);
        finish.Trigger();
        Assert.Equal(1, finish.Value);
        finish.Update(0.3);
        Assert.Equal(0.25, finish.Value, 6);
        finish.Update(0.3);
        Assert.Equal(0, finish.Value);
        finish.Trigger();
        Assert.Equal(1, finish.Value);

        var checkpoint = new KitFlash(0.45);
        checkpoint.Trigger();
        checkpoint.Update(0.2);
        checkpoint.Trigger();
        Assert.Equal(1, checkpoint.Value);
        checkpoint.Update(0.45);
        Assert.Equal(0, checkpoint.Value);
    }

    // 5: campo de fuerza en el GO
    [Fact]
    public void The_field_flashes_then_dissolves_top_down_and_hides()
    {
        GridFieldGo before = GridFieldGo.At(-0.5, 0.35f, 0.6f);
        Assert.Equal(1f, before.Cut);
        Assert.False(before.Line);
        Assert.True(before.Visible);
        Assert.Equal(1f, before.Boost);

        GridFieldGo start = GridFieldGo.At(0, 0.35f, 0.6f);
        Assert.Equal(1f, start.Cut);
        Assert.Equal(2.3f, start.Boost);
        Assert.Equal(2.3f, GridFieldGo.At(0.079, 0.35f, 0.6f).Boost);
        Assert.Equal(1f, GridFieldGo.At(0.08, 0.35f, 0.6f).Boost);

        Assert.Equal(0.5f, GridFieldGo.At(0.175, 0.35f, 0.6f).Cut, 4);
        GridFieldGo done = GridFieldGo.At(0.35, 0.35f, 0.6f);
        Assert.Equal(0f, done.Cut);
        Assert.False(done.Visible);
        Assert.False(GridFieldGo.At(3, 0.35f, 0.6f).Visible);
        Assert.Equal(0.5f, GridFieldGo.At(0.3, 0.35f, 0.6f).EmitterLight, 4);
        Assert.Equal(0f, GridFieldGo.At(0.6, 0.35f, 0.6f).EmitterLight);
    }

    [Fact]
    public void The_field_shader_gives_your_slot_1_35()
    {
        string shader = System.IO.File.ReadAllText(System.IO.Path.Combine(RepoRoot(), "shaders", "track_kit", "force_field.gdshader"));
        Assert.Contains("uniform float player_brightness = 1.35;", shader);
    }

    // 6: arpegio solo si el cruce termina vuelta (el primero tras la salida no)
    [Fact]
    public void The_arpeggio_does_not_play_on_the_first_crossing_after_the_start()
    {
        var tracker = new RaceTracker(2, 3);
        var cue = new FinishCrossCue();
        tracker.LapCompleted += (_, _, _) => cue.LapCompleted();
        tracker.Start();

        // Salida desde la parrilla: la nave cruza la meta justo después del GO
        cue.LineCrossed();
        tracker.FinishLineCrossed();
        cue.Take(out bool whoosh, out bool arpeggio);
        Assert.True(whoosh);
        Assert.False(arpeggio);

        for (int lap = 0; lap < 3; lap++)
        {
            tracker.Tick(30);
            tracker.CheckpointCrossed(0);
            tracker.CheckpointCrossed(1);
            cue.LineCrossed();
            tracker.FinishLineCrossed();
            cue.Take(out whoosh, out arpeggio);
            Assert.True(whoosh);
            Assert.True(arpeggio);   // también en la última
        }
    }

    // 7: paso por el checkpoint
    [Fact]
    public void A_better_sector_shows_BETTER_and_a_worse_one_WORSE()
    {
        var pass = new CheckpointPassModel();
        pass.Pass(true, null, 1, 20.786, 21.0);
        Assert.Equal("YOU", pass.Who);
        Assert.True(pass.IsPlayer);
        Assert.Equal("S2", pass.Sector);
        Assert.Equal(PassBig.Better, pass.BigKind);
        Assert.Equal("BETTER", pass.Label);
        Assert.Equal("-0.214", pass.Big);

        pass.Pass(true, null, 0, 21.164, 21.0);
        Assert.Equal(PassBig.Worse, pass.BigKind);
        Assert.Equal("WORSE", pass.Label);
        Assert.Equal("+0.164", pass.Big);
    }

    [Fact]
    public void Without_a_previous_best_the_pass_shows_the_time_and_a_rival_shows_its_nickname()
    {
        var pass = new CheckpointPassModel();
        pass.Pass(false, "Vortex", 2, 21.5, null);
        Assert.False(pass.IsPlayer);
        Assert.Equal("VORTEX", pass.Who);
        Assert.Equal("S3", pass.Sector);
        Assert.Equal(PassBig.Time, pass.BigKind);
        Assert.Equal("", pass.Label);
        Assert.Equal("0:21.500", pass.Big);
    }

    [Fact]
    public void The_pass_fades_in_holds_fades_out_and_is_replaced()
    {
        var pass = new CheckpointPassModel(2f);
        Assert.False(pass.Showing);
        pass.Pass(true, null, 0, 20, null);
        pass.Update(0.05);
        Assert.Equal(0.5f, pass.Alpha, 4);
        pass.Update(1.0);
        Assert.Equal(1f, pass.Alpha);
        pass.Update(0.8);
        Assert.Equal(0.5f, pass.Alpha, 3);
        pass.Pass(false, "Rex", 0, 20, null);
        pass.Update(0.1);
        Assert.Equal(1f, pass.Alpha);
        Assert.Equal("REX", pass.Who);
        pass.Update(2.0);
        Assert.False(pass.Showing);
    }

    [Fact]
    public void The_pass_lasts_five_seconds_by_default()
    {
        var pass = new CheckpointPassModel();
        pass.Pass(true, null, 0, 20, null);
        pass.Update(4.5);
        Assert.True(pass.Showing);
        pass.Update(0.6);
        Assert.False(pass.Showing);
    }

    // Reposo del cartel central: cronómetro a la décima y récord de la pista
    [Fact]
    public void The_idle_gantry_shows_the_lap_clock_in_tenths_and_the_track_record()
    {
        var idle = new CheckpointIdleModel();
        Assert.True(idle.Update(0, null));
        Assert.Equal("0:00.0", idle.LapClock);
        Assert.Equal(CheckpointIdleModel.NoTime, idle.RecordText);
        Assert.False(idle.Update(0.05, null));
        Assert.True(idle.Update(0.1, null));
        Assert.Equal("0:00.1", idle.LapClock);
        Assert.True(idle.Update(83.47, 81.902));
        Assert.Equal("1:23.4", idle.LapClock);
        Assert.Equal("1:21.902", idle.RecordText);
        Assert.False(idle.Update(83.49, 81.902));
        Assert.Equal("10:00.0", CheckpointIdleModel.Tenths(6000));
    }

    // Ánimos holográficos de la meta
    [Fact]
    public void Each_rival_crossing_picks_a_new_cheer_never_the_same_twice_in_a_row()
    {
        var cheer = new FinishCheerModel(2.5f, 7);
        Assert.Equal(-1, cheer.Message);
        int previous = -1;
        var seen = new System.Collections.Generic.HashSet<int>();
        for (int i = 0; i < 200; i++)
        {
            cheer.Cross();
            Assert.InRange(cheer.Message, 0, FinishCheerModel.Messages.Length - 1);
            Assert.NotEqual(previous, cheer.Message);
            Assert.Equal(FinishCheerModel.Colors[cheer.Message], cheer.Color);
            previous = cheer.Message;
            seen.Add(cheer.Message);
        }
        Assert.Equal(FinishCheerModel.Messages.Length, seen.Count);
        Assert.Equal(FinishCheerModel.Messages.Length, FinishCheerModel.Colors.Length);
    }

    [Fact]
    public void The_cheer_fades_in_holds_fades_out_and_a_new_crossing_restarts_it()
    {
        var cheer = new FinishCheerModel(2.5f, 1);
        cheer.Update(0.1);
        Assert.Equal(0f, cheer.Alpha);
        cheer.Cross();
        cheer.Update(0.04);
        Assert.Equal(0.5f, cheer.Alpha, 3);
        cheer.Update(1.5);
        Assert.Equal(1f, cheer.Alpha);
        cheer.Update(0.71);
        Assert.Equal(0.5f, cheer.Alpha, 2);
        cheer.Cross();
        cheer.Update(0.1);
        Assert.Equal(1f, cheer.Alpha);
        cheer.Update(2.5);
        Assert.Equal(0f, cheer.Alpha);
    }

    private static string RepoRoot()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        return dir!.FullName;
    }
}
