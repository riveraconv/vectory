using System;
using System.Diagnostics;
using System.Threading;
using Vectory.Audio;
using Xunit;

namespace Vectory.Test.AudioTests;

// Las pruebas de tiempos no corren a la vez que las demás: miden milisegundos reales
[CollectionDefinition("Timing", DisableParallelization = true)]
public class TimingCollection
{
}

// Tiempos del aterrizaje (spec docs/sonido-7-aterrizaje.md v3.0, 7, prueba 8). Se mide lo que el código puede hacer, no lo
// cargado que esté el equipo: vale el mejor de varios intentos (con Godot abierto o el editor lanzando pruebas, uno suelto
// puede tardar el doble). Los límites de la spec son en Release; en Debug, el doble
[Collection("Timing")]
public class LandingTimingTests
{
    private const double Sr = 48000;
    private const int Attempts = 8;
#if DEBUG
    private const double Slack = 2;
#else
    private const double Slack = 1;
#endif

    // Lo que tarda en llegar lo pedido a un renderer con hilo (de pedirlo a recogerlo), en ms
    private static double Delivery(LandingRenderer renderer, int seed, params int[] slots)
    {
        var clock = Stopwatch.StartNew();
        foreach (int slot in slots)
            renderer.Request(slot, LandingSoundLevel.Strong, new EngineRecipe(), seed + slot);
        int left = slots.Length;
        var taken = new bool[slots.Length];
        while (left > 0)
        {
            for (int i = 0; i < slots.Length; i++)
                if (!taken[i] && renderer.TryTake(slots[i], out _, out _))
                {
                    taken[i] = true;
                    left--;
                }
            Thread.Yield();
        }
        return clock.Elapsed.TotalMilliseconds;
    }

    [Fact]
    public void Strong_takes_less_than_25_ms()
    {
        var g = new CollisionGenerator(Sr);
        var b = new float[LandingRenderer.Capacity(Sr)];
        g.RenderLanding(LandingSoundLevel.Strong, new EngineRecipe(), 1, b);
        double best = double.MaxValue;
        for (int seed = 2; seed < 2 + Attempts; seed++)
        {
            var sw = Stopwatch.StartNew();
            g.RenderLanding(LandingSoundLevel.Strong, new EngineRecipe(), seed, b);
            best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
        }
        Assert.True(best < 25 * Slack, $"{best:F1} ms");
    }

    [Fact]
    public void On_its_thread_it_is_ready_in_less_than_30_ms()
    {
        using var renderer = new LandingRenderer(Sr);
        double best = double.MaxValue;
        for (int i = 0; i < Attempts; i++)   // el primero espera también al cálculo en vacío del arranque
            best = Math.Min(best, Delivery(renderer, 5 + i, 0));
        Assert.True(best < 30 * Slack, $"{best:F1} ms");
    }

    [Fact]
    public void Two_rivals_at_once_are_ready_in_less_than_60_ms()
    {
        using var renderer = new LandingRenderer(Sr, 2);
        double best = double.MaxValue;
        for (int i = 0; i < Attempts; i++)   // uno detrás de otro: 30 ms cada uno
            best = Math.Min(best, Delivery(renderer, 20 + 2 * i, 0, 1));
        Assert.True(best < 60 * Slack, $"{best:F1} ms");
    }
}
