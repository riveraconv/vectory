namespace Vectory.Audio;

// Gas y freno retenidos de un rival, solo para su sonido (spec docs/sonido-5-rivales-completos.md, etapa 0; decisión del
// usuario): la IA pisa y suelta el gas a pulsos (unas 12 veces por segundo) y frena a golpes de unos 3 frames. Con eso el
// tsik de BLADE saltaría sin parar, el bajón y la bajada del núcleo 2 temblarían y la frenada apenas se oiría. Aquí el gas
// solo cuenta como suelto tras GasHold s sin pisar, y el freno sigue pisado hasta BrakeHold s después del último pulso.
// Con 0 s, las entradas tal cual. La IA no cambia. Lógica pura, sin basura.
public sealed class RivalDriveHold
{
	public const float DefaultGasHold = 0.25f;
	public const float DefaultBrakeHold = 0.3f;

	private double _gasOff = double.MaxValue, _brakeOff = double.MaxValue;   // s sin pisar

	public bool Gas { get; private set; }
	public bool Brake { get; private set; }

	// Cada bloque (dt > 0); gas: acelerar o boost
	public void Update(double dt, bool gas, bool brake, double gasHold, double brakeHold)
	{
		if (gas)
		{
			_gasOff = 0;
			Gas = true;
		}
		else
		{
			_gasOff += dt;
			if (_gasOff > gasHold)
				Gas = false;
		}
		if (brake)
		{
			_brakeOff = 0;
			Brake = true;
		}
		else
		{
			_brakeOff += dt;
			if (_brakeOff > brakeHold)
				Brake = false;
		}
	}

	// Recolocación: suelto y sin freno al momento
	public void Reset()
	{
		Gas = false;
		Brake = false;
		_gasOff = double.MaxValue;
		_brakeOff = double.MaxValue;
	}
}
