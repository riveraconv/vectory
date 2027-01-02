using Vectory.Menu;
using Vectory.Ship;
using Xunit;

namespace Vectory.Test.ShipTests;

// Bloque GLOBAL del panel de ajuste (spec docs/circuito-amber-1-trazado.md, 4; pruebas 8 y 9)
public class GlobalTuningTests
{
    private static readonly string[] Ships = { ShipCatalog.Ship01, ShipCatalog.Ship02, ShipCatalog.Ship03 };

    private static TuningLab Open() => new(ShipDefinitions.All, ShipCatalog.Ship01);

    private static int[] Bits(ShipTuning t) => new[]
    {
        BitConverter.SingleToInt32Bits(t.MaxSpeed), BitConverter.SingleToInt32Bits(t.Acceleration),
        BitConverter.SingleToInt32Bits(t.BrakeDeceleration), BitConverter.SingleToInt32Bits(t.Drag),
        BitConverter.SingleToInt32Bits(t.OverspeedDecay), BitConverter.SingleToInt32Bits(t.TurnRate),
        BitConverter.SingleToInt32Bits(t.SteerResponse), BitConverter.SingleToInt32Bits(t.LateralGrip),
        BitConverter.SingleToInt32Bits(t.AccelCurve), BitConverter.SingleToInt32Bits(t.MinThrust)
    };

    [Fact]
    public void Today_GivesBackTheThreeShips_BitByBit()
    {
        var global = new GlobalTuning();
        Assert.True(global.IsToday);
        foreach (ShipDefinition ship in ShipDefinitions.All)
            Assert.Equal(Bits(ship.Technical), Bits(global.Apply(ship.Technical)));
        Assert.Equal(BitConverter.SingleToInt32Bits(100f / 3.6f), BitConverter.SingleToInt32Bits(global.ApplyBoost(100f / 3.6f)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BackToToday_IsBitByBit_WithTheShipsRetouched_AndWithLinear(bool linear)
    {
        TuningLab lab = Open();
        lab.SetPercent(ShipCatalog.Ship02, ShipParameter.MaxSpeed, 13);
        lab.SetPercent(ShipCatalog.Ship03, ShipParameter.TurnRate, -7);
        lab.SetAccelCurve(ShipCatalog.Ship01, 2.6f);
        lab.SetLinearAcceleration(linear);

        lab.Global.SetFast();
        lab.Global.SetToday();

        foreach (string id in Ships)
            Assert.Equal(Bits(lab.Tuning(id)), Bits(lab.Global.Apply(lab.Tuning(id))));
    }

    [Fact]
    public void Fast_LeavesVectorInTheValuesOfTheTable()
    {
        var global = new GlobalTuning();
        global.SetFast();
        ShipTuning vector = global.Apply(ShipDefinitions.Default.Technical);

        Assert.False(global.IsToday);
        Assert.Equal(601.92f, vector.MaxSpeed * 3.6f, 2);
        Assert.Equal(57.5f, vector.Acceleration, 3);
        Assert.Equal(45f, vector.BrakeDeceleration, 3);
        Assert.Equal(67f, vector.TurnRate * 180f / MathF.PI, 1);
        Assert.Equal(7.5f, vector.LateralGrip, 3);
        Assert.Equal(3.5f, vector.Drag, 3);
        Assert.Equal(150f, global.ApplyBoost(100f), 3);

        // Lo que no es de GLOBAL no cambia
        ShipTuning today = ShipDefinitions.Default.Technical;
        Assert.Equal(today.OverspeedDecay, vector.OverspeedDecay);
        Assert.Equal(today.SteerResponse, vector.SteerResponse);
        Assert.Equal(today.AccelCurve, vector.AccelCurve);
        Assert.Equal(today.MinThrust, vector.MinThrust);
    }

    [Fact]
    public void Fast_IsInheritedByBladeAndHammer_ThroughTheirMultipliers()
    {
        var global = new GlobalTuning();
        global.SetFast();
        ShipTuning vector = global.Apply(ShipDefinitions.Default.Technical);

        foreach (ShipDefinition ship in ShipDefinitions.All)
        {
            ShipTuning t = global.Apply(ship.Technical);
            Assert.Equal(vector.MaxSpeed * ship.Multipliers.MaxSpeed, t.MaxSpeed, 3);
            Assert.Equal(vector.Acceleration * ship.Multipliers.Acceleration, t.Acceleration, 3);
            Assert.Equal(vector.BrakeDeceleration * ship.Multipliers.BrakeDeceleration, t.BrakeDeceleration, 3);
            Assert.Equal(vector.TurnRate * ship.Multipliers.TurnRate, t.TurnRate, 4);
            Assert.Equal(vector.LateralGrip * ship.Multipliers.LateralGrip, t.LateralGrip, 3);
            Assert.Equal(vector.Drag, t.Drag, 4);
        }
    }

    [Theory]
    [InlineData(GlobalParameter.TopSpeed, 80, 200)]
    [InlineData(GlobalParameter.Acceleration, 80, 400)]
    [InlineData(GlobalParameter.Brake, 30, 230)]
    [InlineData(GlobalParameter.Turn, 40, 160)]
    [InlineData(GlobalParameter.Grip, 50, 200)]
    [InlineData(GlobalParameter.CoastDrag, 40, 160)]
    [InlineData(GlobalParameter.Boost, 50, 200)]
    public void EachRow_IsClampedToItsRange(GlobalParameter parameter, int min, int max)
    {
        var global = new GlobalTuning();

        global.SetPercent(parameter, -50);
        Assert.Equal(min, global.Percent(parameter));
        Assert.False(global.IsToday);
        global.SetPercent(parameter, 999);
        Assert.Equal(max, global.Percent(parameter));
        Assert.False(global.SetPercent(parameter, max + 1));
    }

    [Fact]
    public void MovingGlobal_IsNotUsingAnotherShip()
    {
        TuningLab lab = Open();
        lab.Global.SetFast();

        Assert.False(lab.Touched);
        Assert.Equal(ShipCatalog.Ship03, lab.DrivenShipId(ShipCatalog.Ship03));
    }

    [Fact]
    public void Reset_BringsGlobalBackToToday_WithAnyShip()
    {
        foreach (string id in Ships)
        {
            TuningLab lab = Open();
            lab.Global.SetFast();
            lab.Reset(id);

            Assert.True(lab.Global.IsToday);
            Assert.False(lab.Touched);
        }
    }

    // Con una fila movida, los campos de las demás siguen siendo los de hoy, al bit
    [Theory]
    [InlineData(GlobalParameter.TopSpeed, 0)]
    [InlineData(GlobalParameter.Acceleration, 1)]
    [InlineData(GlobalParameter.Brake, 2)]
    [InlineData(GlobalParameter.CoastDrag, 3)]
    [InlineData(GlobalParameter.Turn, 5)]
    [InlineData(GlobalParameter.Grip, 7)]
    [InlineData(GlobalParameter.Boost, -1)]
    public void MovingOneRow_ChangesOnlyItsOwnField(GlobalParameter parameter, int field)
    {
        var global = new GlobalTuning();
        global.SetPercent(parameter, 90);

        foreach (ShipDefinition ship in ShipDefinitions.All)
        {
            int[] today = Bits(ship.Technical);
            int[] moved = Bits(global.Apply(ship.Technical));
            for (int i = 0; i < today.Length; i++)
            {
                if (i == field)
                    Assert.NotEqual(today[i], moved[i]);
                else
                    Assert.Equal(today[i], moved[i]);
            }
        }
        Assert.Equal(parameter == GlobalParameter.Boost ? 90f : 100f, global.ApplyBoost(100f), 3);
    }

    [Fact]
    public void Fast_OverARetouchedShipAndLinear_ScalesWhatThePanelGives()
    {
        TuningLab lab = Open();
        lab.SetPercent(ShipCatalog.Ship02, ShipParameter.MaxSpeed, 10);
        lab.SetLinearAcceleration(true);
        lab.Global.SetFast();

        ShipTuning panel = lab.Tuning(ShipCatalog.Ship02);
        ShipTuning driven = lab.Global.Apply(panel);

        Assert.Equal(panel.MaxSpeed * 1.52f, driven.MaxSpeed, 3);
        Assert.Equal(AccelerationCurve.Linear, driven.AccelCurve);
        Assert.Equal(panel.MinThrust, driven.MinThrust);
    }

    [Fact]
    public void DumpText_CarriesGlobal_WithPercentsAndVectorValues()
    {
        TuningLab lab = Open();
        Assert.Contains("[TuningLab] Global (VECTOR values): TODAY\nTOP SPEED = 100 %  // 396 KM/H", lab.DumpText());

        lab.Global.SetFast();
        Assert.EndsWith("[TuningLab] Global (VECTOR values)\n"
            + "TOP SPEED = 152 %  // 602 KM/H\n"
            + "ACCELERATION = 230 %  // 57.5 M/S²\n"
            + "BRAKE = 100 %  // 45.0 M/S²\n"
            + "TURN = 90 %  // 67.0 °/S\n"
            + "GRIP = 150 %  // 7.50\n"
            + "COAST DRAG = 70 %  // 3.5 M/S²\n"
            + "BOOST = 150 %  // +150 KM/H", lab.DumpText());
    }
}

public class GlobalTuningMarkTests
{
    private readonly GlobalTuning _global = new();

    [Fact]
    public void AlwaysToday_EverythingCounts()
    {
        var mark = new GlobalTuningMark(_global);

        Assert.False(mark.CloseLap(false));
        Assert.False(mark.CloseLap(false));
        Assert.False(mark.RaceMarked);
    }

    [Fact]
    public void ThereAndBack_InTheMiddleOfALap_MarksOnlyThatLap_AndTheRace()
    {
        var mark = new GlobalTuningMark(_global);
        Assert.False(mark.CloseLap(false));

        _global.SetPercent(GlobalParameter.Turn, 99);
        _global.SetPercent(GlobalParameter.Turn, 100);

        Assert.True(_global.IsToday);
        Assert.True(mark.LapMarked);
        Assert.True(mark.CloseLap(false));
        Assert.False(mark.CloseLap(false));
        Assert.True(mark.RaceMarked);
    }

    [Fact]
    public void LapStartedOutOfToday_DoesNotCount_ThoughItEndsInToday()
    {
        _global.SetFast();
        var mark = new GlobalTuningMark(_global);   // carrera cargada con FAST puesto (RESTART)

        Assert.True(mark.CloseLap(false));
        Assert.True(mark.CloseLap(false));   // sin tocar nada, sigue en FAST
        _global.SetToday();
        Assert.True(mark.CloseLap(false));
        Assert.False(mark.CloseLap(false));
        Assert.True(mark.RaceMarked);
    }

    [Fact]
    public void BeforeTheLine_CountsForTheFirstLap()
    {
        var mark = new GlobalTuningMark(_global);
        _global.SetFast();
        _global.SetToday();

        Assert.True(mark.CloseLap(false));
        Assert.False(mark.CloseLap(false));
    }

    // TODAY pulsado justo antes de la meta a la velocidad de FAST: la vuelta siguiente saldría con ventaja
    [Fact]
    public void CarryingMoreThanTodaysTopSpeed_MarksTheNextLapToo_ButNoMore()
    {
        var mark = new GlobalTuningMark(_global);
        _global.SetFast();
        _global.SetToday();

        Assert.True(mark.CloseLap(true));
        Assert.True(mark.CloseLap(true));    // la heredada; otro boost en la meta no alarga la cadena
        Assert.False(mark.CloseLap(true));
    }

    // Por encima de la punta con un boost de hoy: no quita nada
    [Fact]
    public void CarryingABoostFromACleanLap_MarksNothing()
    {
        var mark = new GlobalTuningMark(_global);

        Assert.False(mark.CloseLap(true));
        Assert.False(mark.CloseLap(true));
    }

    [Fact]
    public void RestartInToday_StartsClean()
    {
        _global.SetFast();
        _global.SetToday();
        var mark = new GlobalTuningMark(_global);

        Assert.False(mark.RaceMarked);
        Assert.False(mark.CloseLap(false));
    }

    // F12 con FAST puesto: la vuelta en curso y la carrera ya no valen
    [Fact]
    public void ResetOfThePanel_InTheMiddleOfALap_KeepsTheMark()
    {
        var lab = new TuningLab(ShipDefinitions.All, ShipCatalog.Ship01);
        lab.Global.SetFast();
        var mark = new GlobalTuningMark(lab.Global);

        lab.Reset(ShipCatalog.Ship01);

        Assert.True(mark.CloseLap(false));
        Assert.False(mark.CloseLap(false));
        Assert.True(mark.RaceMarked);
    }

    [Fact]
    public void SettingTheSameValue_MarksNothing()
    {
        var mark = new GlobalTuningMark(_global);
        _global.SetToday();
        _global.SetPercent(GlobalParameter.Boost, 100);

        Assert.False(mark.RaceMarked);
        Assert.False(mark.LapMarked);
    }
}
