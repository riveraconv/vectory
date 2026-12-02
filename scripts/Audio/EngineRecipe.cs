using System;

namespace Vectory.Audio;

// Receta del sonido de tu nave (spec docs/sonido-3-motores-naves.md, 11): capas (núcleo y las de la sección 5, por
// EngineLayer), tono, bamboleo, difuminado en punta y volumen general. Sale del Inspector (bloque «Sintetizador» del
// Player, subgrupos «Capas» y «Núcleo»); el Player pasa siempre el mismo objeto. Las velocidades van en km/h de VECTOR
// (punta 396): en las demás naves se escalan por su punta (3.2). Datos puros.
public sealed class EngineRecipe
{
	public const double ReferenceTopKmh = 396;   // punta base de VECTOR: la de los umbrales de la spec

	// Encendido y volumen de cada capa (1 = 100 %): núcleo, rugido, empuje, aire, boost, turbina y propulsor
	public readonly bool[] Layers = { true, true, true, true, true, true, true };
	// Empuje, aire y turbina, a la mitad de la spec (0,6, 0,5 y 0,6; decisión del usuario: el soplido de ruido molestaba todo
	// el rato y la turbina destacaba)
	public readonly float[] Volumes = { 1f, 0.7f, 0.3f, 0.25f, 1f, 0.3f, 0.5f };

	public float Rise = 0.18f;          // subida de tono con la velocidad
	public float Saturation = 140f;     // sat, km/h: velocidad a la que llega el tono
	public float Push = 0.05f;          // empujón de tono por gas
	public float Bright = 0.7f;         // brillo por gas
	public float Wobble = 0.4f;         // bamboleo antigravedad
	public float WobbleFast = 3.6f;     // Hz: ritmo del bamboleo a 0 km/h
	public float WobbleDeep = 1.6f;     // amplitud del bamboleo en punta (×)
	// Difuminado en punta de todo lo continuo (núcleo, rugido, empuje, aire, turbina y propulsor; también en los rivales):
	// del 90 % a la punta, hasta la mitad; el boost lo quita. La spec solo difuminaba el núcleo, de 370 km/h al 53 %
	// (decisión del usuario: en punta, empujando, el sonido fijo cansaba)
	public float FadeFrom = 356.4f;     // km/h: desde aquí se difumina hasta la punta…
	public float FadeLevel = 0.5f;      // …hasta este volumen
	public float Master = 1f;           // salida tanh(m · master); ajustar de oído (8)
}

// Las cuentas del núcleo (4.1, 4.4 y 4.5), por bloque. v y top en km/h; k = top / 396 escala los umbrales. Lógica pura.
public static class CoreMath
{
	private const double WobbleSlowHz = 2.2;   // ritmo del bamboleo desde 200 km/h
	private const double WobbleKmh = 200;
	private const double BoostPitch = 0.06;

	public static double Scale(double topKmh) => topKmh / EngineRecipe.ReferenceTopKmh;

	// Factor de tono (4.1): Pn / (1 + rise + push), de unos 0,81 parado y sin gas a 1 en punta con gas
	public static double PitchRate(double v, double top, double g, double b, EngineRecipe r)
	{
		double sat = r.Saturation * Scale(top);
		double s = (1 - Math.Exp(-v / sat)) / (1 - Math.Exp(-top / sat));
		double pn = 1 + r.Rise * Math.Min(1.15, s) + r.Push * g + BoostPitch * b;
		return pn / (1 + r.Rise + r.Push);
	}

	// Bajón de vueltas (4.1): lo que multiplica el tono sin gas, con unl de 0 a 1
	public static double RevDip(double unl, double v, double top, double amount) =>
		1 - amount * unl * Math.Min(1, top > 0 ? v / top : 0);

	// Difuminado en punta (4.4, ampliado): 1 hasta FadeFrom, FadeLevel desde la punta, smoothstep entre medias
	public static double HighFade(double v, double top, EngineRecipe r)
	{
		double from = r.FadeFrom * Scale(top), span = top - from;
		double k = span > 0 ? (v - from) / span : v >= top ? 1 : 0;
		return 1 - (1 - r.FadeLevel) * SynthMath.Smooth(k);
	}

	// Difuminado en punta de todo lo continuo: HighFade, que el boost (b, de 0 a 1) quita mientras dura
	public static double TopFade(double v, double top, double b, EngineRecipe r) =>
		1 - (1 - HighFade(v, top, r)) * (1 - Math.Clamp(b, 0, 1));

	// Ritmo del bamboleo (4.5), Hz: WobbleFast parado, 2,2 desde 200 km/h
	public static double WobbleRate(double v, double top, EngineRecipe r) =>
		r.WobbleFast + (WobbleSlowHz - r.WobbleFast) * Math.Min(1, v / (WobbleKmh * Scale(top)));

	// Amplitud extra en altas (4.5): 1 hasta 200 km/h, WobbleDeep en punta
	public static double WobbleDepth(double v, double top, EngineRecipe r)
	{
		double from = WobbleKmh * Scale(top), span = top - from;
		double k = span > 0 ? Math.Clamp((v - from) / span, 0, 1) : 0;
		return 1 + (r.WobbleDeep - 1) * k;
	}

	// Profundidad del bamboleo de volumen y amplitud del de tono (cents), con wd de WobbleDepth
	public static double WobbleGain(double wd, EngineRecipe r) => Math.Min(0.45, r.Wobble * 0.16 * wd);
	public static double WobbleCents(double wd, EngineRecipe r) => r.Wobble * 9 * wd;

	// Filtro del núcleo (4.4), Hz
	public static double Cutoff(ShipCore core, double g, double b, bool cockpit, EngineRecipe r) =>
		core.Lpb + r.Bright * 5200 * g + 1500 * b - (cockpit ? 300 : 0);

	// Ganancia del núcleo (4.4), sin la capa: hiF · (0,5 + 0,5·g + 0,15·b) · cabina
	public static double Gain(double hiF, double g, double b, bool cockpit) =>
		hiF * (0.5 + 0.5 * g + 0.15 * b) * (cockpit ? 0.9 : 1);
}
