namespace Vectory.Ship;

// Ficha del movimiento en marcha de una nave (spec docs/naves-8-movimiento.md, 3.1): lo que hay que escribir para una nave
// nueva. Los valores por defecto son los de una nave sin ficha. Ángulos en grados, distancias en metros, omega en rad/s.
public sealed record RideProfile
{
	// Parte de la inclinación máxima
	public float BankScale { get; init; } = 1f;
	public float BankOmega { get; init; } = 10f;
	public float BankDamping { get; init; } = 0.6f;
	public float PitchOmega { get; init; } = 9f;
	public float PitchDamping { get; init; } = 0.6f;
	// Morro arriba con todo el gas y morro abajo con todo el freno
	public float ThrottlePitch { get; init; } = 4.5f;
	public float BrakePitch { get; init; } = 7f;
	// Morro hacia dentro de la curva y deriva del casco hacia fuera
	public float YawIn { get; init; } = 4f;
	public float SlideOut { get; init; } = 0.3f;
	// Fuerza de la vida a tope, la suspensión, el tirón del boost y el latigazo (1 = la de VECTOR)
	public float Life { get; init; } = 0.8f;
	public float Suspension { get; init; } = 1f;
	public float BoostKick { get; init; } = 1f;
	public float Whip { get; init; } = 1f;

	public static readonly RideProfile Default = new();
}
