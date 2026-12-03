using System;
using System.Threading;

namespace Vectory.Test.AudioTests;

// Para las pruebas de «sin basura»: el JIT escalonado de .NET recompila los métodos calientes (y su OSR) en el hilo que los
// llama, y eso reserva memoria aunque nuestro código no reserve nada (con DOTNET_TieredCompilation=0 no pasa). Antes de
// medir, se repite el paso hasta que el JIT ha terminado de subirlos de nivel.
public static class JitWarmup
{
    public static void Run(Action step)
    {
        for (int round = 0; round < 3; round++)
        {
            for (int i = 0; i < 200; i++)
                step();
            Thread.Sleep(150);
        }
    }
}
