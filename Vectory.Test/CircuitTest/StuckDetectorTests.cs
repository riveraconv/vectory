using Vectory.Circuit;
using Xunit;

namespace Vectory.Test.CircuitTest;

// Contador de atasco (spec docs/naves-9-colision.md, 5.3)
public class StuckDetectorTests
{
    private const float Dt = 0.1f;

    private static void Run(StuckDetector detector, int steps, bool contact, float kmh, bool airborne = false)
    {
        for (int i = 0; i < steps; i++)
            detector.Update(Dt, contact, kmh / 3.6f, airborne);
    }

    [Fact]
    public void It_counts_the_seconds_touching_and_slow()
    {
        var detector = new StuckDetector();
        Run(detector, 20, true, 5f);
        Assert.Equal(2f, detector.Current, 3);
        Run(detector, 1, true, 11f);
        Assert.Equal(0f, detector.Current);
        Run(detector, 10, true, 0f);
        Assert.Equal(1f, detector.Current, 3);
        Assert.Equal(2f, detector.Longest, 3);
        Assert.Equal(3f, detector.Total, 3);
    }

    [Fact]
    public void Slow_without_contact_or_in_the_air_does_not_count()
    {
        var detector = new StuckDetector();
        Run(detector, 100, false, 0f);
        Run(detector, 100, true, 0f, airborne: true);
        Assert.Equal(0f, detector.Total);
    }
}
