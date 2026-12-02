namespace Vectory.Audio;

// Cuándo salta y cuándo se corta el golpe al retomar el gas (spec docs/sonido-3-motores-naves.md, 7.1, 7.3 y 7.4): lo único
// que lo decide. Lo leen a la vez el sintetizador (voz y pop) y la bola de fuego (dos bolas en el pop), en el mismo frame.
// Salta al pisar el gas si en el frame anterior g < 0,05 o v < 5 km/h, y al pulsar el boost por encima de 60 km/h (largo y
// agudo; si los dos caen en el mismo frame, gana el del boost). Un solo golpe a la vez. Soltar el gas lo corta; si aún no
// había llegado al pico, sin pop. g es el gas suavizado (τ 0,18 al subir y 0,5 al bajar), como en el sintetizador. Se
// actualiza cada frame; con dt 0 (pausa) no cambia nada. Lógica pura, sin basura.
public sealed class GasKick
{
	private const float GasRise = 0.18f, GasFall = 0.5f;

	private bool _previousGas, _previousBoost;
	private float _g, _v, _t, _peak, _end;
	private bool _popDone;

	public bool Active { get; private set; }
	public float Gas => _g;
	public float Time => _t;
	public float PeakTime => _peak;   // s desde el disparo

	// Lo que sale en este frame
	public bool HasStart { get; private set; }
	public bool StartIsBoost { get; private set; }
	public bool HasCut { get; private set; }
	public bool HasPop { get; private set; }

	// gas: acelerar o boost; speedKmh: la velocidad de la nave
	public void Update(float dt, bool gas, bool boost, float speedKmh, GasBrakeSettings s)
	{
		HasStart = false;
		HasCut = false;
		HasPop = false;
		if (dt <= 0f)
			return;

		bool boostKick = s.Kick && boost && !_previousBoost && speedKmh > s.KickBoostMinSpeed;
		bool gasKick = s.Kick && gas && !_previousGas && (_g < s.KickGasThreshold || _v < s.KickStopSpeed);
		if (boostKick || gasKick)
		{
			float dur = boostKick ? s.KickBoostDuration : 1f;
			Active = true;
			HasStart = true;
			StartIsBoost = boostKick;
			_popDone = false;
			_t = 0f;
			_peak = 0.8f * s.KickDuration * dur;
			_end = _peak + 5f * s.KickFade * dur;
		}
		else if (Active && !gas && _previousGas)
		{
			Active = false;
			HasCut = true;
		}
		else if (Active)
		{
			_t += dt;
			if (!_popDone && _t >= _peak)
			{
				_popDone = true;
				HasPop = true;
			}
			if (_t >= _end)
				Active = false;
		}

		float target = gas ? 1f : 0f;
		_g += (target - _g) * (1f - System.MathF.Exp(-dt / (target > _g ? GasRise : GasFall)));
		_previousGas = gas;
		_previousBoost = boost;
		_v = speedKmh;
	}

	// Recolocación (10): sin golpe y como si el gas estuviera a fondo, para que no salte al seguir pisando
	public void Reset()
	{
		Active = false;
		HasStart = false;
		HasCut = false;
		HasPop = false;
		_g = 1f;
		_previousGas = true;
		_previousBoost = true;
	}
}
