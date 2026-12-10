using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Spec docs/circuito-meta-salida.md, etapa 3: ajuste del texto de los carteles (test 8) y LAP n del pórtico (test 9)
public class ScreenModelsTests
{
    [Fact]
    public void A_short_name_keeps_the_max_size_without_squeezing()
    {
        // "VECTORY": unos 0,8 del tamaño por letra
        TextFit fit = TextFit.Fit(7 * 0.8f, 95f, 648f);
        Assert.Equal(95f, fit.Size);
        Assert.Equal(1f, fit.ScaleX);
    }

    [Fact]
    public void A_name_that_is_a_bit_long_shrinks_but_does_not_squeeze()
    {
        TextFit fit = TextFit.Fit(10f, 95f, 648f);
        Assert.Equal(64.8f, fit.Size, 3);
        Assert.Equal(1f, fit.ScaleX);
        Assert.True(fit.Width(10f) <= 648f + 1e-3f);
    }

    [Fact]
    public void A_40_char_name_goes_down_to_55_percent_and_squeezes()
    {
        TextFit fit = TextFit.Fit(40 * 0.8f, 95f, 648f);
        Assert.Equal(95f * TextFit.DefaultMinFraction, fit.Size, 3);
        Assert.True(fit.ScaleX < 1f);
        Assert.Equal(648f, fit.Width(40 * 0.8f), 2);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(5f)]
    [InlineData(12f)]
    [InlineData(40f)]
    [InlineData(200f)]
    public void The_text_is_never_wider_than_its_space(float widthPerSize)
    {
        TextFit fit = TextFit.Fit(widthPerSize, 95f, 648f);
        Assert.True(fit.Width(widthPerSize) <= 648f + 1e-2f);
        Assert.True(fit.ScaleX <= 1f);
    }

    [Fact]
    public void The_gantry_LAP_follows_the_player_lap()
    {
        var model = new CheckpointBoardModel("Neon Ring");
        Assert.True(model.UpdateLap(0, 3));
        Assert.Equal("LAP 1", model.LapText);
        Assert.False(model.UpdateLap(1, 3));
        Assert.True(model.UpdateLap(2, 3));
        Assert.Equal("LAP 2", model.LapText);
        Assert.True(model.UpdateLap(4, 3));
        Assert.Equal("LAP 3", model.LapText);
        Assert.True(model.UpdateLap(7, 0));
        Assert.Equal("LAP 7", model.LapText);
        Assert.Equal("NEON RING", model.CircuitName);
        Assert.Equal("CHECKPOINT 2", CheckpointBoardModel.IdleText(2));
    }

    [Fact]
    public void The_board_highlights_LAST_for_four_seconds_after_a_lap()
    {
        var board = new StartFinishBoardModel();
        Assert.True(board.Update(0.016f, 1, 3, 4, null, null));
        Assert.Equal("LAP 1/3", board.LapText);
        Assert.Equal("P4", board.PositionText);
        Assert.Equal(StartFinishBoardModel.NoTime, board.LastText);
        Assert.False(board.Update(0.016f, 1, 3, 4, null, null));

        Assert.True(board.Update(0.016f, 2, 3, 2, 61.5, 61.5));
        Assert.Equal("1:01.500", board.LastText);
        Assert.True(board.LastHighlighted);
        Assert.False(board.Update(3.9f, 2, 3, 2, 61.5, 61.5));
        Assert.True(board.Update(0.2f, 2, 3, 2, 61.5, 61.5));
        Assert.False(board.LastHighlighted);
    }

    [Fact]
    public void Without_position_the_board_shows_no_P()
    {
        var board = new StartFinishBoardModel();
        board.Update(0.016f, 3, 0, 0, 70.0, 68.25);
        Assert.Equal("", board.PositionText);
        Assert.Equal("LAP 3", board.LapText);
        Assert.Equal("1:08.250", board.BestText);
        Assert.False(board.LastHighlighted);
    }
}
