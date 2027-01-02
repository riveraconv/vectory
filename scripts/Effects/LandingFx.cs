using System;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;

namespace Vectory.Effects;

// Lo que saca un nivel de aterrizaje (valores en HIGH): chispas y brasas desde la panza
public sealed class LandingLevelFx
{
	public int Sparks;
	public int Embers;

	public LandingLevelFx(int sparks, int embers)
	{
		Sparks = sparks;
		Embers = embers;
	}
}

// Ajustes de los efectos de aterrizaje (spec docs/efectos-3-aterrizaje.md, 6), con los valores de la maqueta
// designs/efectos-aterrizaje.html. Los umbrales de nivel no van aquí: son los de pista-3d (LandingSettings).
// Distancias en m, velocidades en m/s, tiempos en s. Lógica pura: solo datos.
public sealed class LandingFxSettings
{
	public LandingLevelFx Medium = new(20, 0);
	public LandingLevelFx Strong = new(70, 12);

	// --- Chispas (3). Nacen bajo la panza real de la nave (decisión del usuario: la nave flota a 2 m y en la pista se
	// verían separadas de ella), con su inclinación.
	public float SparkWidthFraction = 0.8f;     // del semiancho, a cada lado
	public float SparkAhead = 2f;               // m por delante del centro; hasta la popa
	public float SparkBellyDrop = 0.06f;        // m por debajo de la panza
	public float SparkSideMin = 3f, SparkSideMax = 9f;     // m/s hacia fuera por su lado
	public float SparkSideRandom = 1f;                     // ± m/s de lado
	public float SparkUpMin = 1f, SparkUpMax = 5f;         // m/s por la normal de la superficie
	public float EmberSideMin = 1f, EmberSideMax = 3f;
	public float EmberUpMin = 0.5f, EmberUpMax = 2f;
	public float SparkInherit = 0.7f;                      // de la velocidad de la nave
	public float SparkAlongMin = -4f, SparkAlongMax = 2f;  // m/s a lo largo: de 4 menos a 2 más
	public float SparkLifeMin = 0.2f, SparkLifeMax = 0.6f;
	public float EmberLifeMin = 0.9f, EmberLifeMax = 1.4f;

	public LandingLevelFx LevelOf(LandingLevel level) => level switch
	{
		LandingLevel.Medium => Medium,
		LandingLevel.Strong => Strong,
		_ => null
	};

	public static LandingFxSettings Default => new();
}

// Cuánto ha salido de un aterrizaje
public readonly record struct LandingBurst(int Sparks, int Embers);

// Chispas de un aterrizaje (spec docs/efectos-3-aterrizaje.md, 3; el agua o el polvo, en BurstEmitter.Land), con PARTICLES (quality: 0,25 / 0,5 / 1)
// y un generador inyectado; se meten en las chispas de los choques. Lógica pura.
public sealed class LandingEmitter
{
	private readonly LandingFxSettings _s;
	private readonly Random _random;

	public LandingEmitter(LandingFxSettings settings, Random random)
	{
		_s = settings ?? throw new ArgumentNullException(nameof(settings));
		_random = random ?? throw new ArgumentNullException(nameof(random));
	}

	// Cuántas chispas y brasas saca un nivel con PARTICLES: al menos 1 chispa; las brasas pueden quedarse en 0
	public LandingBurst CountFor(LandingLevel level, float quality)
	{
		LandingLevelFx l = _s.LevelOf(level);
		if (l == null)
			return default;
		return new LandingBurst(Math.Max(1, SparkEmitter.Scaled(l.Sparks, quality)), SparkEmitter.Scaled(l.Embers, quality));
	}

	// Un aterrizaje. pose: la nave que se ve, con su inclinación; velocity: su velocidad en planta (X, Z); halfWidth y
	// back: su semiancho de colisión y lo que llega su popa desde el centro; bellyY: altura de su panza en sus ejes;
	// frame: la superficie (null: suelo plano en y = 0). Devuelve lo que ha entrado.
	public LandingBurst Emit(LandingLevel level, TrackFrame frame, in ShipPose pose, Vector2 velocity, float halfWidth,
		float back, float bellyY, float quality, SparkField sparks)
	{
		LandingLevelFx l = _s.LevelOf(level);
		if (l == null)
			return default;
		LandingBurst count = CountFor(level, quality);

		Vector3 normal = frame != null ? frame.SurfaceUnder(pose.Origin.X, pose.Origin.Z, pose.Origin.Y).Frame.Normal : Vector3.UnitY;
		Vector3 side = OnSurface(pose.Right, normal, Vector3.UnitX);
		Vector3 shipVelocity = SurfaceVelocity(velocity, normal);
		Vector3 forward = shipVelocity.LengthSquared() > 1e-4f ? Vector3.Normalize(shipVelocity) : OnSurface(-pose.Back, normal, -Vector3.UnitZ);

		int sparkCount = 0, emberCount = 0;
		for (int i = 0; i < count.Sparks + count.Embers; i++)
		{
			bool ember = i >= count.Sparks;
			float x = Range(-_s.SparkWidthFraction, _s.SparkWidthFraction) * halfWidth;
			float z = Range(-_s.SparkAhead, back);
			float sign = x < 0f ? -1f : 1f;
			Vector3 position = pose.Point(new Vector3(x, bellyY - _s.SparkBellyDrop, z));
			float outward = ember ? Range(_s.EmberSideMin, _s.EmberSideMax) : Range(_s.SparkSideMin, _s.SparkSideMax);
			float up = ember ? Range(_s.EmberUpMin, _s.EmberUpMax) : Range(_s.SparkUpMin, _s.SparkUpMax);
			Vector3 v = side * (sign * outward + Range(-_s.SparkSideRandom, _s.SparkSideRandom))
				+ normal * up
				+ shipVelocity * _s.SparkInherit
				+ forward * Range(_s.SparkAlongMin, _s.SparkAlongMax);
			float life = ember ? Range(_s.EmberLifeMin, _s.EmberLifeMax) : Range(_s.SparkLifeMin, _s.SparkLifeMax);
			float hint = frame != null ? frame.SurfaceUnder(position.X, position.Z, position.Y).Frame.Distance : -position.Z;
			if (!sparks.Add(new Spark { Position = position, Velocity = v, Age = 0f, Life = life, Ember = ember, Hint = hint }))
				break;
			if (ember)
				emberCount++;
			else
				sparkCount++;
		}

		return new LandingBurst(sparkCount, emberCount);
	}

	// La velocidad en planta llevada a la superficie: misma planta, con la subida o bajada de la pendiente
	private static Vector3 SurfaceVelocity(Vector2 velocity, Vector3 normal)
	{
		float y = normal.Y > 1e-3f ? -(normal.X * velocity.X + normal.Z * velocity.Y) / normal.Y : 0f;
		return new Vector3(velocity.X, y, velocity.Y);
	}

	private static Vector3 OnSurface(Vector3 v, Vector3 normal, Vector3 fallback)
	{
		Vector3 p = v - normal * Vector3.Dot(v, normal);
		return p.LengthSquared() > 1e-6f ? Vector3.Normalize(p) : fallback;
	}

	private float Range(float min, float max) => min + (max - min) * _random.NextSingle();
}
