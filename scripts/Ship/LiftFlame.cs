using System;
using System.Numerics;

namespace Vectory.Ship;

// Reglas de los thrusters de sustentación (spec docs/naves-7-idle.md, 5.1–5.3): potencia, largo, brillo y luz. Los dibuja
// LiftThrusters. Lógica pura.
public static class LiftFlame
{
	// Potencia T
	private const float PowerBase = 0.35f;
	private const float PowerLoad = 0.75f;
	private const float PowerPuff = 0.55f;
	public const float MinPower = 0.01f;   // por debajo no se dibuja

	// Largo (m)
	private const float LengthBase = 0.35f;
	private const float LengthPower = 1.25f;
	public const float MaxLength = 1.6f * LengthScale;
	private const float LengthScale = 0.5f;   // la mitad que en la spec (decisión del usuario)
	public const float TrackGap = 0.15f;
	public const float Flicker = 0.08f;
	private const float FlickerRate = 61f;   // rad/s
	private const float FlickerStep = 2f;    // desfase entre bocas

	public const float MouthWidth = 0.85f;   // radio en la boca, en r

	private const float BrightnessPower = 1.25f;
	private const float MaxBrightness = 1.7f;
	private const float ThroatPower = 3.2f;

	// Luz: 7 en la maqueta, en unidades de Godot con la misma escala que las luces en pista (× 0,25)
	private const float LightPower = 1.75f;
	private const float LightDay = 0.45f;
	private const float LightFadeTime = 0.4f;   // s

	// Lejos no hace falta mover la llama en cada frame (m y s)
	private const float NearDistance = 25f;
	private const float FarDistance = 60f;
	private const float MiddleInterval = 1f / 30f;
	private const float FarInterval = 1f / 15f;

	private const float MidMix = 0.6f;

	public static float Power(float fx, float output, float load, bool puffing) =>
		fx * output * (PowerBase + PowerLoad * load + (puffing ? PowerPuff : 0f));

	// room: metros de la boca a la pista. El tope vale para el titileo entero: ni en su punto más largo se pasa
	public static float Length(float power, float room, float time, int mouth)
	{
		float max = MathF.Max(0f, MathF.Min(MaxLength, (room - TrackGap) * LengthScale));
		float length = MathF.Min((LengthBase + LengthPower * power) * LengthScale, max / (1f + Flicker));
		return length * (1f + Flicker * MathF.Sin(time * FlickerRate + mouth * FlickerStep));
	}

	public static float Brightness(float power) => MathF.Min(MaxBrightness, power * BrightnessPower);

	public static float Throat(float power) => power * ThroatPower;

	// totalPower: la suma de las T de la nave
	public static float LightEnergy(float totalPower, bool night) => totalPower * LightPower * (night ? 1f : LightDay);

	// Cuánta luz y calor tiene la nave (0–1): entran y salen poco a poco al entrar o salir de las cercanas
	public static float FadeNear(float weight, bool near, float dt) =>
		Math.Clamp(weight + (near ? dt : -dt) / LightFadeTime, 0f, 1f);

	// Cada cuánto se escribe la llama a esa distancia de la cámara (s); 0, en cada frame
	public static float WriteInterval(float distance) =>
		distance <= NearDistance ? 0f : distance <= FarDistance ? MiddleInterval : FarInterval;

	// Color medio de la llama, entre los dos de la ficha
	public static Vector3 MidColor(in IdleFlameColors colors) => Vector3.Lerp(colors.Core, colors.Out, MidMix);
}

// Los rivales que llevan luz y calor debajo (spec docs/naves-7-idle.md, 5.3): los más cercanos a la cámara. Al que ya la
// lleva hay que sacarle un margen para quitársela, así no cambia a cada momento. Lógica pura, sin reservar memoria.
public sealed class NearestShips
{
	public const int Count = 3;
	public const float Margin = 3f;   // m

	private readonly bool[] _chosen;
	private readonly bool[] _next;

	public NearestShips(int ships)
	{
		_chosen = new bool[ships];
		_next = new bool[ships];
	}

	public bool this[int ship] => _chosen[ship];

	// distances: metros de cada nave a la cámara
	public void Update(ReadOnlySpan<float> distances)
	{
		Array.Clear(_next);
		for (int n = 0; n < Count; n++)
		{
			int best = -1;
			float bestDistance = float.PositiveInfinity;
			for (int i = 0; i < _next.Length; i++)
			{
				float distance = distances[i] - (_chosen[i] ? Margin : 0f);
				if (_next[i] || !(distance < bestDistance))
					continue;
				best = i;
				bestDistance = distance;
			}
			if (best < 0)
				break;
			_next[best] = true;
		}
		Array.Copy(_next, _chosen, _next.Length);
	}
}
