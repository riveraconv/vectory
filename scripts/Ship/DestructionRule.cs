using Vectory.Circuit;

namespace Vectory.Ship;

// Cuándo se destruye una nave, la tuya o un rival (spec docs/naves-13-destruccion.md, 2 y 17.1): con la carrera en marcha, un golpe fuerte que cuenta, contra
// el muro o contra otra nave y sea cual sea tu papel, si ya llevaba en nivel 3 al menos Margin segundos. Una vez por carrera.
// Cada nave tiene la suya, y solo en RACE. Lógica pura.
public sealed class DestructionRule
{
	private const double Rounding = 1e-4;   // s: la suma de los pasos no da justo el margen

	private readonly DestructionSettings _settings;

	public DestructionRule(in DestructionSettings settings) => _settings = settings;

	// s de carrera que lleva en nivel 3
	public double SevereTime { get; private set; }

	public bool Destroyed { get; private set; }

	// Cada paso, antes de sus golpes: level es el nivel con el que la nave llega a ellos
	public void Step(int level, bool racing, float dt)
	{
		if (racing && !Destroyed)
			SevereTime = level >= DamageModel.MaxLevel ? SevereTime + dt : 0;
	}

	// Un golpe de este paso. isNewImpact: cuenta (ni es un roce ni repite otro). True si destruye la nave: ese golpe ya no suma
	// puntos ni pasa por el trompo o el siniestro
	public bool Hit(ImpactLevel level, bool isNewImpact, bool racing)
	{
		if (Destroyed || !racing || !isNewImpact || level != ImpactLevel.Strong || SevereTime <= 0
			|| SevereTime + Rounding < _settings.Margin)
			return false;
		Destroyed = true;
		return true;
	}

	// Depuración (Mayúsculas + F2): destruida sin mirar el nivel. False si ya lo estaba o la carrera no está en marcha
	public bool Force(bool racing)
	{
		if (Destroyed || !racing)
			return false;
		Destroyed = true;
		return true;
	}
}
