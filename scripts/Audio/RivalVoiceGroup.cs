using System;

namespace Vectory.Audio;

// Volumen de conjunto de los rivales: que ocho motores a la vez no suenen como ocho, sino como el más fuerte de ellos.
// Cada rival apunta en su hueco, cada paso de física, lo fuerte que le llega a la cámara por la distancia (el mismo
// alcance / d del AudioStreamPlayer3D, con su tope de +6 dB); y todos leen el mismo factor:
// más fuerte / √(Σ de cada uno al cuadrado). Con uno solo cerca vale 1 (un adelantamiento suena entero); con n iguales,
// 1/√n, y el grupo suma lo mismo que uno solo. Lo tiene el Player, uno por carrera. Huecos fijos, sin basura. Lógica pura.
public sealed class RivalVoiceGroup
{
	public const int Capacity = 16;
	public const float MaxWeight = 2f;   // +6 dB: el MaxDb del reproductor 3D

	private readonly float[] _weights = new float[Capacity];
	private readonly bool[] _used = new bool[Capacity];

	public bool Enabled = true;

	// Un hueco libre, o −1 si no queda (entonces ese rival no cuenta y suena con factor 1)
	public int Register()
	{
		for (int i = 0; i < Capacity; i++)
		{
			if (!_used[i])
			{
				_used[i] = true;
				_weights[i] = 0f;
				return i;
			}
		}
		return -1;
	}

	public void Unregister(int slot)
	{
		if (slot < 0 || slot >= Capacity)
			return;
		_used[slot] = false;
		_weights[slot] = 0f;
	}

	public void Report(int slot, float weight)
	{
		if (slot >= 0 && slot < Capacity)
			_weights[slot] = weight;
	}

	// Lo que le llega a la cámara de un rival por la distancia: alcance / d, hasta +6 dB; 0 si calla (más de 400 m)
	public static float Weight(float distance, float reach)
	{
		if (distance > RivalEngineSynth.SilenceDistance)
			return 0f;
		if (distance <= 0f)
			return MaxWeight;
		return Math.Min(MaxWeight, reach / distance);
	}

	// El factor que multiplica a todos los rivales
	public float Factor => Enabled ? GroupFactor(_weights, Capacity) : 1f;

	public static float GroupFactor(float[] weights, int count)
	{
		float max = 0f, sum = 0f;
		for (int i = 0; i < count; i++)
		{
			float w = weights[i];
			sum += w * w;
			if (w > max)
				max = w;
		}
		return sum > 0f ? max / MathF.Sqrt(sum) : 1f;
	}
}
