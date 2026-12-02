using Vectory.Ship;

namespace Vectory.Audio;

// Una banda del soplo (spec docs/sonido-3-motores-naves.md, 4.2): paso banda a f0 · ratio, con su amplitud y su Q
public readonly record struct CoreBand(double Ratio, double Amp, double Q);

// El núcleo «soplo» de una nave (4.3): nota f0 (Hz), bandas, cuerpo de ruido marrón, tono de osciladores (0 = sin tono)
// y frecuencia base del filtro del núcleo (lpb, Hz)
public sealed record ShipCore(string Name, double F0, CoreBand[] Bands, double Body, double Tone, double Lpb);

// Los tres núcleos, con los valores de la maqueta designs/sonido-motores-naves.html (F1 de la maqueta). Datos puros.
public static class CoreCatalog
{
	// Carreras: soplo a 270 Hz con cuerpo
	public static readonly ShipCore Vector = new("VECTOR", 270,
		new[] { new CoreBand(1, 1, 10), new CoreBand(2, 0.5, 8), new CoreBand(0.5, 0.35, 6) }, 0.6, 0, 1800);

	// Militar: más agudo y tenso, con una quinta
	public static readonly ShipCore Blade = new("BLADE", 392,
		new[] { new CoreBand(1, 1, 14), new CoreBand(1.5, 0.4, 12), new CoreBand(2, 0.35, 10) }, 0.3, 0, 2800);

	// Industrial: más grave, con zumbido de máquina
	public static readonly ShipCore Hammer = new("HAMMER", 247,
		new[] { new CoreBand(1, 0.8, 9), new CoreBand(2, 0.4, 8) }, 0.6, 0.45, 1700);

	// El núcleo de una nave por su id (ShipCatalog); uno desconocido suena como VECTOR, la nave por defecto
	public static ShipCore For(string shipId) => shipId switch
	{
		ShipCatalog.Ship02 => Blade,
		ShipCatalog.Ship03 => Hammer,
		_ => Vector
	};
}
