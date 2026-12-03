using Vectory.Ship;

namespace Vectory.Audio;

// Una banda del soplo (spec docs/sonido-3-motores-naves.md, 4.2): paso banda a f0 · ratio, con su amplitud y su Q
public readonly record struct CoreBand(double Ratio, double Amp, double Q);

// La válvula de descarga de una nave (6.3), ya calculada (en la maqueta sale de una semilla fija): banda de F0 Hz que baja
// a F0·F1k en D s con su Q, campana a Pk Hz, aleteo de R0 a R1 Hz (cuadrada o sierra que sube) redondeado por un paso
// bajo de Sm Hz, y «pssh» inicial (0 = sin él)
public sealed record ShipValve(double F0, double F1k, double Q, double Pk, double R0, double R1, bool Square, double Sm,
	double D, double Pssh);

// Voz del núcleo 2 antigravedad (spec docs/sonido-4-nucleo2-firma.md, 2.1): K1 golpe (el soplo de la nave), K2 golpe doble
// (más su octava de arriba) y K3 golpe con cuerpo (más un tono grave)
public enum AntiGravVoice
{
	Kick,
	KickDouble,
	KickBody
}

// Firma de la nave (sonido-4, 4): V2 brillo de flujo (VECTOR), B2 campo con tsik (BLADE) y H1 subgrave con quejido al frenar
// (HAMMER)
public enum SignatureVoice
{
	FlowShine,
	Field,
	SubBass
}

// Cola del boost (spec docs/sonido-6-cola-boost.md, 3): V3 estela de aire (VECTOR), B1 postquemador (BLADE) y H3 turbina
// pesada (HAMMER). El valor sirve de índice en los ajustes de cada cola (EngineRecipe.TailDur y TailLevel)
public enum BoostTailVoice
{
	AirWake,
	Afterburner,
	HeavyTurbine
}

// El núcleo «soplo» de una nave (4.3): nota f0 (Hz), bandas, cuerpo de ruido marrón, tono de osciladores (0 = sin tono),
// frecuencia base del filtro del núcleo (lpb, Hz), su válvula de descarga, la voz de su núcleo 2, su firma (sonido-4, 8) y
// la cola de su boost (sonido-6, 6)
public sealed record ShipCore(string Name, double F0, CoreBand[] Bands, double Body, double Tone, double Lpb, ShipValve Valve,
	AntiGravVoice AntiGrav, SignatureVoice Signature, BoostTailVoice Tail);

// Los tres núcleos, sus válvulas, la voz de su núcleo 2, su firma y la cola del boost, con los valores de la maqueta designs/sonido-motores-naves.html (F1 de la maqueta). Datos puros.
public static class CoreCatalog
{
	// Carreras: soplo a 270 Hz con cuerpo
	public static readonly ShipCore Vector = new("VECTOR", 270,
		new[] { new CoreBand(1, 1, 10), new CoreBand(2, 0.5, 8), new CoreBand(0.5, 0.35, 6) }, 0.6, 0, 1800,
		new ShipValve(2543, 0.714, 1.42, 6237, 15.37, 13.95, false, 96.6, 0.535, 0), AntiGravVoice.Kick, SignatureVoice.FlowShine,
		BoostTailVoice.AirWake);

	// Militar: más agudo y tenso, con una quinta
	public static readonly ShipCore Blade = new("BLADE", 392,
		new[] { new CoreBand(1, 1, 14), new CoreBand(1.5, 0.4, 12), new CoreBand(2, 0.35, 10) }, 0.3, 0, 2800,
		new ShipValve(3294, 0.645, 3.94, 6114, 22.98, 7.94, true, 91.1, 1.066, 0.388), AntiGravVoice.KickDouble, SignatureVoice.Field,
		BoostTailVoice.Afterburner);

	// Industrial: más grave, con zumbido de máquina
	public static readonly ShipCore Hammer = new("HAMMER", 247,
		new[] { new CoreBand(1, 0.8, 9), new CoreBand(2, 0.4, 8) }, 0.6, 0.45, 1700,
		new ShipValve(3662, 0.732, 1.60, 5491, 21.55, 13.06, true, 81.9, 1.046, 0.271), AntiGravVoice.KickBody, SignatureVoice.SubBass,
		BoostTailVoice.HeavyTurbine);

	// El núcleo de una nave por su id (ShipCatalog); uno desconocido suena como VECTOR, la nave por defecto
	public static ShipCore For(string shipId) => shipId switch
	{
		ShipCatalog.Ship02 => Blade,
		ShipCatalog.Ship03 => Hammer,
		_ => Vector
	};
}
