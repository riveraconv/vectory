using System;
using Vectory.Audio;

namespace Vectory.Effects;

// Ajustes de la bola de fuego del petardeo (spec docs/sonido-2b-petardeo-bola-fuego.md, 4 y 5): grupo «Petardeo» del
// Player. Medidas en m, tiempos en s. Datos puros.
public sealed class AfterfireSettings
{
	public float Size = 1f;
	public float Brightness = 1f;
	public bool Reflection = true;    // reflejo en la pista

	// Bola (4.2, 4.3)
	public float BallLife = 0.2f;
	public float BallBehind = 0.45f;  // por detrás de la boca, en su eje
	public float BallRadiusStart = 0.3f;   // radio = (inicio + crecimiento·(1 − (1 − k)³)) × (0,7 + 0,3·a) × tamaño
	public float BallRadiusGrow = 0.85f;
	public float BallDeform = 0.7f;   // abultado del ruido, × el radio
	public float BallGlow = 1.8f;     // brillo = esto · (1 − k) + base
	public float BallGlowBase = 0.3f;

	// Destello (4.4)
	public float FlashLife = 0.12f;
	public float FlashBehind = 0.35f;
	public float FlashSize = 1.6f;    // m: lado = esto × (0,6 + 0,8·(1 − f)) × tamaño
	public float FlashGain = 1.5f;

	// Reflejo en la pista (4.5)
	public float ReflectionLife = 0.25f;
	public float ReflectionBehind = 0.6f;
	public float ReflectionWidth = 3.2f;
	public float ReflectionLength = 4.8f;
	public float ReflectionGain = 0.25f;   // 0,9 en la maqueta: se veía como un foco (decisión del usuario, más sutil)
	public float ReflectionLift = 0.02f;   // sobre la pista
}

// Un golpe del petardeo en pantalla: su bola, su destello y, si toca, su reflejo. Edad en s (es también el reloj τ de la
// bola), fuerza a del golpe, boca y semilla (0–50) del ruido.
public struct AfterfireBurst
{
	public bool Alive;
	public float Age;
	public float Strength;
	public int Nozzle;
	public float Seed;
	public bool Reflection;
}

// Vida de las bolas de fuego del petardeo de una nave (spec docs/sonido-2b-petardeo-bola-fuego.md, 4 y 6): por cada golpe
// de GasBrakeEvents, en el mismo frame, una bola, un destello y un reflejo en la boca del golpe, con su fuerza a. Grupo
// fijo de 6 (sin basura); si se agota, se recicla el más viejo. Con dt 0 (pausa) no cambia nada. Lógica pura.
public sealed class AfterfireFx
{
	public const int Max = 6;

	private readonly AfterfireBurst[] _bursts = new AfterfireBurst[Max];
	private readonly SynthRandom _rng;

	public AfterfireSettings Settings = new();

	public AfterfireFx(int seed)
	{
		_rng = new SynthRandom(seed);
	}

	public AfterfireBurst Burst(int i) => _bursts[i];

	// low: PARTICLES en LOW (sin reflejo)
	public void Update(float dt, GasBrakeEvents events, bool low)
	{
		if (dt <= 0f)
			return;
		AfterfireSettings s = Settings;

		for (int i = 0; i < Max; i++)
		{
			ref AfterfireBurst b = ref _bursts[i];
			if (!b.Alive)
				continue;
			b.Age += dt;
			if (b.Age >= MathF.Max(s.BallLife, MathF.Max(s.FlashLife, b.Reflection ? s.ReflectionLife : 0f)))
				b.Alive = false;
		}

		if (events.HasPop)
			Spawn(events.Pop.Strength, events.Pop.Nozzle, low);
	}

	// Una bola, un destello y un reflejo en una boca, con fuerza a: los del petardeo y las dos del pop del golpe al retomar
	// (docs/sonido-3-motores-naves.md, 7.4). Después de Update en el mismo frame.
	public void Spawn(float strength, int nozzle, bool low)
	{
		AfterfireSettings s = Settings;
		int slot = 0;
		for (int i = 0; i < Max; i++)
		{
			if (!_bursts[i].Alive)
			{
				slot = i;
				break;
			}
			if (_bursts[i].Age > _bursts[slot].Age)
				slot = i;
		}
		_bursts[slot] = new AfterfireBurst
		{
			Alive = true,
			Age = 0f,
			Strength = strength,
			Nozzle = nozzle,
			Seed = 50f * (float)_rng.Next(),
			Reflection = s.Reflection && !low
		};
	}

	// Recolocación: sin bolas, destellos ni reflejos
	public void Reset()
	{
		Array.Clear(_bursts);
	}

	public int AliveBalls()
	{
		int n = 0;
		for (int i = 0; i < Max; i++)
			if (BallAlive(_bursts[i], Settings))
				n++;
		return n;
	}

	// --- Bola (4.2) ---
	public static bool BallAlive(in AfterfireBurst b, AfterfireSettings s) => b.Alive && b.Age < s.BallLife;
	public static float BallK(in AfterfireBurst b, AfterfireSettings s) => Math.Clamp(b.Age / s.BallLife, 0f, 1f);

	public static float BallRadius(in AfterfireBurst b, AfterfireSettings s)
	{
		float k = BallK(b, s), e = 1f - (1f - k) * (1f - k) * (1f - k);
		return (s.BallRadiusStart + s.BallRadiusGrow * e) * (0.7f + 0.3f * b.Strength) * s.Size;
	}

	// a × brillo: lo que multiplica el color en el shader (0 = no se ve)
	public static float BallStrength(in AfterfireBurst b, AfterfireSettings s) =>
		BallAlive(b, s) ? b.Strength * s.Brightness : 0f;

	// --- Destello (4.4) ---
	public static bool FlashAlive(in AfterfireBurst b, AfterfireSettings s) => b.Alive && b.Age < s.FlashLife;
	public static float FlashFade(in AfterfireBurst b, AfterfireSettings s) =>
		MathF.Exp(-4f * Math.Clamp(b.Age / s.FlashLife, 0f, 1f));
	public static float FlashSide(in AfterfireBurst b, AfterfireSettings s) =>
		s.FlashSize * (0.6f + 0.8f * (1f - FlashFade(b, s))) * s.Size;
	public static float FlashIntensity(in AfterfireBurst b, AfterfireSettings s) =>
		FlashAlive(b, s) ? s.FlashGain * FlashFade(b, s) * b.Strength * s.Brightness : 0f;

	// --- Reflejo (4.5) ---
	public static bool ReflectionAlive(in AfterfireBurst b, AfterfireSettings s) => b.Alive && b.Reflection && b.Age < s.ReflectionLife;
	public static float ReflectionIntensity(in AfterfireBurst b, AfterfireSettings s) =>
		ReflectionAlive(b, s) ? s.ReflectionGain * MathF.Exp(-4f * Math.Clamp(b.Age / s.ReflectionLife, 0f, 1f)) * b.Strength * s.Brightness : 0f;
}
