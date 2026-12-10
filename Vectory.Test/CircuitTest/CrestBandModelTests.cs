using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Seguidilla de la señal de cresta (spec docs/circuito-cresta.md, 11, pruebas 1 y 2)
public class CrestBandModelTests
{
    // ---- 1. Ritmo ----

    [Theory]
    [InlineData(260f, 0.5f)]
    [InlineData(1000f, 0.5f)]
    [InlineData(0f, 2.4f)]
    [InlineData(130f, 0.975f)]
    public void Rate_FromFarToTheLip(float ahead, float expected)
    {
        Assert.Equal(expected, CrestBandModel.Rate(ahead), 4);
    }

    [Fact]
    public void AheadDistance_IsMeasuredForwardAndWrapsAfterTheLip()
    {
        Assert.Equal(100f, CrestBandModel.AheadDistance(896.3f, 996.3f, 2142f), 3);
        Assert.Equal(0f, CrestBandModel.AheadDistance(996.3f, 996.3f, 2142f), 3);
        // Recién pasado: casi una vuelta, el ritmo vuelve a 0,5
        float after = CrestBandModel.AheadDistance(1000f, 996.3f, 2142f);
        Assert.Equal(2142f - 3.7f, after, 2);
        Assert.Equal(0.5f, CrestBandModel.Rate(after), 4);
    }

    // ---- 2. Fase continua ----

    [Fact]
    public void Phase_DoesNotJumpWhenTheRateChanges()
    {
        var model = new CrestBandModel();
        const float dt = 1f / 60f;
        model.Advance(dt, 1000f);
        float a = model.Phase;
        model.Advance(dt, 0f);   // de 0,5 a 2,4 de golpe
        float b = model.Phase;

        Assert.Equal(dt * 0.5f, a, 5);
        Assert.Equal(dt * 0.5f + dt * 2.4f, b, 5);
    }

    [Fact]
    public void Phase_StaysInZeroToOneAndFreezesWithoutTime()
    {
        var model = new CrestBandModel();
        for (int i = 0; i < 600; i++)
        {
            model.Advance(1f / 60f, 0f);
            Assert.InRange(model.Phase, 0f, 1f);
        }
        // 10 s a 2,4: 24 barridos justos, vuelve a 0
        Assert.InRange(MathF.Min(model.Phase, 1f - model.Phase), 0f, 1e-3f);

        float frozen = model.Phase;
        model.Advance(0f, 0f);
        Assert.Equal(frozen, model.Phase);
    }
}
