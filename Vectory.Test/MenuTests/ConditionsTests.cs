using System.Linq;
using Vectory.Circuit;
using Vectory.Game;
using Vectory.Menu;
using Xunit;

namespace Vectory.Test.MenuTests;

// Fila CONDITIONS de SELECT CIRCUIT (spec docs/circuito-luz-ambiente.md, 2.4 y 8)
public class ConditionsTests
{
    private const string Circuit01 = "res://circuits/circuit_01.tres";
    private const string TestOval = "res://circuits/test_oval.tres";
    private static readonly string[] TwoCircuits = { Circuit01, TestOval };

    private static readonly AmbienceChoice[] Order =
    {
        AmbienceChoice.Random, AmbienceChoice.Day, AmbienceChoice.Sunset,
        AmbienceChoice.Night, AmbienceChoice.Haze, AmbienceChoice.Rain
    };

    [Fact]
    public void Order_ForwardWithWrap()
    {
        var selector = new ConditionsSelector(AmbienceChoice.Random, null!);
        foreach (AmbienceChoice expected in Order.Skip(1).Append(AmbienceChoice.Random))
        {
            selector.Next();
            Assert.Equal(expected, selector.Choice);
        }
    }

    [Fact]
    public void Order_BackwardWithWrap()
    {
        var selector = new ConditionsSelector(AmbienceChoice.Random, null!);
        foreach (AmbienceChoice expected in Order.Reverse())
        {
            selector.Previous();
            Assert.Equal(expected, selector.Choice);
        }
    }

    [Fact]
    public void Filter_OnlyTheCircuitAmbiencesPlusRandom()
    {
        var selector = new ConditionsSelector(AmbienceChoice.Day, new[] { "d2", "n1" });

        Assert.Equal(new[] { AmbienceChoice.Random, AmbienceChoice.Day, AmbienceChoice.Night }, selector.Available);
        selector.Next();
        Assert.Equal(AmbienceChoice.Night, selector.Choice);
        selector.Next();
        Assert.Equal(AmbienceChoice.Random, selector.Choice);
    }

    [Fact]
    public void SavedNotValidInCircuit_GoesToRandom()
    {
        var selector = new ConditionsSelector(AmbienceChoice.Rain, new[] { "n1", "d2" });

        Assert.Equal(AmbienceChoice.Random, selector.Choice);
    }

    [Fact]
    public void DefaultNightNotValidInCircuit_GoesToRandom()
    {
        var selector = new ConditionsSelector(AmbienceCatalog.DefaultChoice, new[] { "d1", "d2", "d3" });

        Assert.Equal(AmbienceChoice.Random, selector.Choice);
    }

    [Fact]
    public void Logic_StartsWithNightByDefault_AndStartSelected()
    {
        var logic = new CircuitSelectLogic(GameMode.Race, TwoCircuits, null);

        Assert.Equal(AmbienceChoice.Night, logic.Ambience);
        Assert.Equal(CircuitSelectLogic.StartId, logic.Menu.Confirm());
        Assert.False(logic.ConditionsSelected);
        Assert.Equal("CONDITIONS   ‹ NIGHT ›", logic.Menu.Options[0].Label);
    }

    [Fact]
    public void Logic_SavedChoice_AndLabelFollowsChanges()
    {
        var logic = new CircuitSelectLogic(GameMode.TimeTrial, TwoCircuits, null, AmbienceChoice.Haze);
        logic.Menu.MovePrevious();

        Assert.True(logic.ConditionsSelected);
        Assert.Equal(AmbienceChoice.Haze, logic.Ambience);
        logic.NextAmbience();
        Assert.Equal(AmbienceChoice.Rain, logic.Ambience);
        Assert.Equal("CONDITIONS   ‹ RAIN ›", logic.Menu.Options[0].Label);
        logic.NextAmbience();
        Assert.Equal("CONDITIONS   ‹ RANDOM ›", logic.Menu.Options[0].Label);
        logic.PreviousAmbience();
        logic.PreviousAmbience();
        Assert.Equal(AmbienceChoice.Haze, logic.Ambience);
    }

    [Fact]
    public void Logic_ChoosingConditions_AdvancesAndDoesNothingElse()
    {
        var logic = new CircuitSelectLogic(GameMode.Race, TwoCircuits, null, AmbienceChoice.Random);

        Assert.Equal(CircuitSelectAction.None, logic.Choose(CircuitSelectLogic.ConditionsId));
        Assert.Equal(AmbienceChoice.Day, logic.Ambience);
    }

    [Fact]
    public void Logic_CircuitChange_FiltersAndFallsBackToRandom()
    {
        var ambiences = new IReadOnlyList<string>[] { Array.Empty<string>(), new[] { "d2" } };
        var logic = new CircuitSelectLogic(GameMode.Race, TwoCircuits, Circuit01, AmbienceChoice.Night, ambiences);

        Assert.Equal(AmbienceChoice.Night, logic.Ambience);
        logic.NextCircuit();
        Assert.Equal(AmbienceChoice.Random, logic.Ambience);
        Assert.Equal("CONDITIONS   ‹ RANDOM ›", logic.Menu.Options[0].Label);
        logic.NextAmbience();
        Assert.Equal(AmbienceChoice.Day, logic.Ambience);
        logic.NextAmbience();
        Assert.Equal(AmbienceChoice.Random, logic.Ambience);
    }

    [Fact]
    public void MeasureMenu_HasEveryConditionsText()
    {
        MenuModel menu = CircuitSelectLogic.MeasureMenu();

        foreach (AmbienceChoice choice in Order)
            Assert.Contains(menu.Options, o => o.Label == CircuitSelectFormat.Conditions(choice));
        Assert.Contains(menu.Options, o => o.Label == CircuitSelectLogic.StartLabel);
    }

    // Memoria por modo (en memoria; la del archivo está en SettingsStoreTests)
    [Fact]
    public void Settings_RememberPerMode()
    {
        var settings = new GameSettings();

        Assert.Equal(AmbienceChoice.Night, settings.AmbienceFor(GameMode.Race));
        Assert.Equal(AmbienceChoice.Night, settings.AmbienceFor(GameMode.TimeTrial));
        settings.SetAmbience(GameMode.Race, AmbienceChoice.Rain);
        settings.SetAmbience(GameMode.TimeTrial, AmbienceChoice.Random);
        Assert.Equal(AmbienceChoice.Rain, settings.AmbienceFor(GameMode.Race));
        Assert.Equal(AmbienceChoice.Random, settings.AmbienceFor(GameMode.TimeTrial));
    }
}
