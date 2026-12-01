namespace Vectory.Audio;

public enum SynthKind
{
	Burner,   // AFTERBURNER: postcombustión grave y turbulenta, con gruñido afinado
	Fm        // ANTIGRAV: zumbido FM con latido de levitación
}

// Un motor sintético (spec docs/sonido-1b-motores-sinteticos.md, 4.7): tono de lo a hi Hz, filtro principal de
// (lp0 + lp1·u) Hz con su q, saturación y ganancia
public sealed record SynthVariant(string Key, string Name, SynthKind Kind, double Low, double High, double Lp0, double Lp1,
	double Q, double Drive, double Gain);

// Los dos motores del combo elegido, 5-B (spec docs/sonido-1c-motor-5b.md, 1 y 3): AFTERBURNER como motor avión y
// ANTIGRAV como motor nave, con los valores de la maqueta designs/sonido-motor-sintetico.html (AFTERBURNER lleva
// ganancia 0,85, la de la maqueta; la tabla de la 1b dice 1,0). Datos puros.
public static class SynthCatalog
{
	public static readonly SynthVariant Afterburner = new("5", "AFTERBURNER", SynthKind.Burner, 45, 180, 300, 1600, 0.9, 1.6, 0.85);
	public static readonly SynthVariant Antigrav = new("B", "ANTIGRAV", SynthKind.Fm, 50, 200, 1800, 3600, 0.8, 1.5, 0.7);
}
