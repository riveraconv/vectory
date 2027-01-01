using System;
using System.Runtime.CompilerServices;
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
	private int _length, _oldLength, _oldFade, _cutFade;
	private double _position, _oldPosition;   // enteras a velocidad 1
	private double _gain, _oldGain, _rate = 1, _oldRate = 1;

	public LandingVoice(double sampleRate)
	{
		_fadeLength = Math.Max(1, (int)Math.Round(sampleRate * FadeSeconds));
	}

	public bool Active => _buffer != null || _old != null;
	public int Position => (int)_position;   // muestras ya sonadas del aterrizaje de ahora
	public int Length => _length;

	// Empieza el aterrizaje de las primeras length muestras de buffer; si suena otro, se funde en 5 ms. rate: velocidad a la
	// que se reproduce (menos de 1, más grave y más largo)
	public void Play(float[] buffer, int length, double gain, double rate = 1)
	{
		if (buffer == null || length <= 0)
			return;
		if (_buffer != null)
		{
			_old = _buffer;
			_oldLength = _length;
			_oldPosition = _position;
			_oldGain = _gain;
			_oldRate = _rate;
			_oldFade = _cutFade > 0 ? Math.Min(_cutFade, _fadeLength) : _fadeLength;
		}
		_buffer = buffer;
		_length = Math.Min(length, buffer.Length);
		_position = 0;
		_gain = gain;
		_rate = rate > 0 ? rate : 1;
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
			y = Read(_buffer, _length, _position) * g;
			_position += _rate;
			if (_position >= _length || (_cutFade == 0 && g < _gain))
				_buffer = null;
		}
		if (_old != null)
		{
			y += Read(_old, _oldLength, _oldPosition) * _oldGain * ((double)_oldFade-- / _fadeLength);
			_oldPosition += _oldRate;
			if (_oldFade <= 0 || _oldPosition >= _oldLength)
				_old = null;
		}
		return y;
	}

	// Suma n muestras a output, × un volumen en rampa (from + step por muestra). Lo mismo que Sample una a una: en Debug, llamar
	// muestra a muestra cuesta varias veces más
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void AddTo(float[] output, int offset, int n, double from, double step)
	{
		int i = 0;
		if (_buffer != null && _old == null && _cutFade == 0)
		{
			float[] buffer = _buffer;
			int length = _length;
			double position = _position, gain = _gain, rate = _rate;
			for (; i < n && position < length; i++)
			{
				int k = (int)position;
				double a = buffer[k], b = k + 1 < length ? buffer[k + 1] : 0;
				output[offset + i] += (float)((a + (b - a) * (position - k)) * gain * (from + step * (i + 1)));
				position += rate;
			}
			_position = position;
			if (position >= length)
				_buffer = null;
			return;
		}
		for (; i < n; i++)
			output[offset + i] += (float)(Sample() * (from + step * (i + 1)));
	}

	// Entre dos muestras, en línea recta
	private static double Read(float[] buffer, int length, double position)
	{
		int i = (int)position;
		double part = position - i;
		return part == 0 ? buffer[i] : buffer[i] + ((i + 1 < length ? buffer[i + 1] : 0f) - buffer[i]) * part;
	}
}
