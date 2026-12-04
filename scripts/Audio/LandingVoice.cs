using System;
using Vectory.Ship;

namespace Vectory.Audio;

// Nivel del sonido de aterrizaje (spec docs/sonido-7-aterrizaje.md, 3.1 y 4): None no suena (por debajo del mínimo)
public enum LandingSoundLevel
{
	None,
	Soft,
	Medium,
	Strong
}

// Cuentas del aterrizaje que no dependen de la voz (spec docs/sonido-7-aterrizaje.md). Lógica pura.
public static class LandingSound
{
	// Nivel por la velocidad de caída: los umbrales de pista-3d (LandingImpact, sin duplicarlos); por debajo de su media,
	// suave; por debajo de minSpeed, nada (el aviso sale también en saltos mínimos)
	public static LandingSoundLevel Level(float fallSpeed, float minSpeed, in LandingSettings thresholds)
	{
		if (!(fallSpeed >= minSpeed))
			return LandingSoundLevel.None;
		return LandingImpact.Level(fallSpeed, thresholds) switch
		{
			LandingLevel.Strong => LandingSoundLevel.Strong,
			LandingLevel.Medium => LandingSoundLevel.Medium,
			_ => LandingSoundLevel.Soft
		};
	}
}

// Voz del aterrizaje (spec docs/sonido-7-aterrizaje.md v3.0, 2.3 y 3): reproduce el búfer que calcula
// CollisionGenerator.RenderLanding (LandingRenderer, fuera de la mezcla), × LandingVolume, como una voz de un golpe. Una sola voz por nave: si llega otro
// aterrizaje con el anterior sonando, el viejo se funde en 5 ms mientras empieza el nuevo. Cut la funde en 5 ms; Stop la
// calla al momento (recolocación, F10). El búfer no es suyo: lo reserva LandingRenderer, que no lo reescribe mientras
// suena o se funde. Sin basura. Lógica pura.
public sealed class LandingVoice
{
	public const double FadeSeconds = 0.005;

	private readonly int _fadeLength;
	private float[] _buffer, _old;
	private int _length, _position, _oldLength, _oldPosition, _oldFade, _cutFade;
	private double _gain, _oldGain;

	public LandingVoice(double sampleRate)
	{
		_fadeLength = Math.Max(1, (int)Math.Round(sampleRate * FadeSeconds));
	}

	public bool Active => _buffer != null || _old != null;
	public int Position => _position;   // muestras ya sonadas del aterrizaje de ahora
	public int Length => _length;

	// Empieza el aterrizaje de las primeras length muestras de buffer; si suena otro, se funde en 5 ms
	public void Play(float[] buffer, int length, double gain)
	{
		if (buffer == null || length <= 0)
			return;
		if (_buffer != null)
		{
			_old = _buffer;
			_oldLength = _length;
			_oldPosition = _position;
			_oldGain = _gain;
			_oldFade = _cutFade > 0 ? Math.Min(_cutFade, _fadeLength) : _fadeLength;
		}
		_buffer = buffer;
		_length = Math.Min(length, buffer.Length);
		_position = 0;
		_gain = gain;
		_cutFade = 0;
	}

	// Fundido de 5 ms y se calla
	public void Cut()
	{
		if (_buffer != null && _cutFade == 0)
			_cutFade = _fadeLength;
	}

	// Se calla al momento
	public void Stop()
	{
		_buffer = _old = null;
		_cutFade = _oldFade = 0;
	}

	public double Sample()
	{
		double y = 0;
		if (_buffer != null)
		{
			double g = _gain;
			if (_cutFade > 0)
				g *= (double)_cutFade-- / _fadeLength;
			y = _buffer[_position++] * g;
			if (_position >= _length || (_cutFade == 0 && g < _gain))
				_buffer = null;
		}
		if (_old != null)
		{
			y += _old[_oldPosition++] * _oldGain * ((double)_oldFade-- / _fadeLength);
			if (_oldFade <= 0 || _oldPosition >= _oldLength)
				_old = null;
		}
		return y;
	}
}
