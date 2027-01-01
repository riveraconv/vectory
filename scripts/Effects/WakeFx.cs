using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Effects;

// Rastro en pista (spec docs/naves-10-rastro.md): lo que cada nave levanta del suelo, agua o polvo. Todo este archivo es
// lógica pura. Las partículas no guardan estado: al nacer se escriben una vez en un búfer con su velocidad y su hora, y el
// shader (WakeShaders) calcula dónde están.

// Qué levanta el suelo de esta carrera (2): Wet, el mojado de 0 a 1; con más de 0 sale agua y con 0, polvo
public readonly record struct WakeSurface(float Wet)
{
	public const float CompositeWet = 0.55f;   // composite sin lluvia: tiene charcos

	public bool Water => Wet > 0f;

	public static WakeSurface For(FloorStyle floor, bool rain) =>
		new(rain ? 1f : floor == FloorStyle.WetComposite ? CompositeWet : 0f);
}

// De un mínimo a un máximo al azar
public readonly record struct WakeRange(float Min, float Max)
{
	public float At(float t) => Min + (Max - Min) * t;
}

// Una capa de partículas (tablas 3.2 y 3.3), ya resuelta para una intensidad
public struct WakeLayer
{
	public float Rate;           // por segundo
	public WakeRange Side;       // × semiancho de la nave, a cada lado
	public WakeRange Along;      // m, positivo hacia el morro
	public float Height;         // m sobre la superficie al nacer
	public WakeRange Out;        // m/s hacia fuera
	public WakeRange Up;         // m/s
	public WakeRange Inherit;    // parte de la velocidad de la nave
	public float Drag, Gravity;  // 1/s y m/s²
	public WakeRange Life;       // s
	public WakeRange StartSize;  // m: radio de la nube, medio grueso del trazo
	public WakeRange EndSize;    // m: radio al morir; en gotas y granos, tope del trazo
	public float Opacity, Stretch;
}

// Todos los valores del rastro (3), los de la spec. Los del Inspector (grupo «Rastro» del Player) son los de arriba
public sealed class WakeSettings
{
	public float Amount = 1f;         // cantidad de nube, gotas y granos
	public float Opacity = 1f;        // opacidad de la nube
	public float CloudSplit = 2f;     // nubes × esto con la opacidad ÷ esto: la misma cantidad, mejor repartida. Solo el polvo (3.3)
	public float MarkOpacity = 1f;

	// Cuánto (3.1)
	public float StartKmh = 100f, RangeKmh = 296f, MaxRatio = 1.35f, Power = 1.25f;
	public float BoostGain = 0.35f, DriftGain = 0.2f;
	public float BoostTau = 0.2f, GroundTau = 0.05f;
	public float GroundHeight = 0.15f;   // m sobre su altura normal: desde ahí, en el aire
	public float MinIntensity = 0.004f;

	// Rivales y PARTICLES (7)
	public float HalfDistance = 150f, MaxDistance = 300f;

	public float BarrierMargin = 0.5f;   // m a los que se queda de la barrera
	public float MaxJump = 25f;          // m en un paso: la han recolocado

	// Marca en la pista (3.4)
	public float MarkStep = 1.6f, MarkBehind = 1.6f;
	public float WaterMarkWidth = 0.8f, DustMarkWidth = 0.95f;   // medio ancho, × semiancho de la nave
	public float WaterMarkLife = 0.75f, DustMarkLife = 1.3f;
	public float WaterMarkOpacity = 0.19f, DustMarkOpacity = 0.085f;

	public static WakeSettings Default => new();

	// Qué parte del rastro sale a esa velocidad: 0 a 100 km/h, 1 a 396
	public float SpeedAmount(float kmh) => MathF.Pow(Math.Clamp((kmh - StartKmh) / RangeKmh, 0f, MaxRatio), Power);

	// PARTICLES (0,25 / 0,5 / 1) baja menos el rastro que el resto de efectos: 50 / 75 / 100 %
	public static float Quality(float particles) => particles <= 0.25f ? 0.5f : particles <= 0.5f ? 0.75f : 1f;

	// Lo que levanta un rival según lo lejos que está de la cámara
	public float DistanceFactor(float distance) => distance > MaxDistance ? 0f : distance > HalfDistance ? 0.5f : 1f;

	public WakeLayer Cloud(in WakeSurface surface, float intensity)
	{
		float i = MathF.Min(1f, intensity), w = surface.Wet;
		if (surface.Water)
			return new WakeLayer
			{
				Rate = (12.5f + 52.5f * intensity) * (0.5f + 0.5f * w),
				Side = new(0.3f, 0.8f), Along = new(-3.4f, 0.6f), Height = 0.12f,
				Out = new(1.2f, 3f + 5f * i), Up = new(0.5f, 1.2f + 3.4f * i), Inherit = new(0.16f, 0.55f),
				Drag = 2.4f, Gravity = 1.6f,
				Life = new(0.5f * (0.8f + 0.3f * i), 1.1f * (0.8f + 0.3f * i)),
				StartSize = new(0.2f, 0.34f), EndSize = new(0.75f + 0.5f * i, 1.7f * (0.75f + 0.5f * i)),
				Opacity = (0.16f + 0.26f * i) * (0.55f + 0.45f * w), Stretch = 1.3f
			};
		return new WakeLayer
		{
			Rate = 11f + 42.5f * intensity,
			Side = new(0.25f, 0.85f), Along = new(-3.6f, 0.4f), Height = 0.1f,
			Out = new(0.6f, 1.6f + 3f * i), Up = new(0.3f, 0.7f + 2f * i), Inherit = new(0.14f, 0.48f),
			Drag = 1.9f, Gravity = 0f,
			Life = new(0.8f, 1.7f),
			StartSize = new(0.26f, 0.45f), EndSize = new(1.3f * (0.75f + 0.45f * i), 2.4f * (0.75f + 0.45f * i)),
			Opacity = 0.32f + 0.12f * i, Stretch = 0.7f
		};
	}

	// Gotas o granos
	public WakeLayer Drops(in WakeSurface surface, float intensity)
	{
		float i = MathF.Min(1f, intensity);
		if (surface.Water)
			return new WakeLayer
			{
				Rate = 201f * intensity * surface.Wet,
				Side = new(0.3f, 0.95f), Along = new(-3.4f, 1.4f), Height = 0.04f,
				Out = new(0.8f, 3f + 6.5f * i), Up = new(1f, 2.4f + 5f * i), Inherit = new(0.2f, 0.75f),
				Drag = 0.7f, Gravity = 14f, Life = new(0.35f, 0.9f),
				StartSize = new(0.008f, 0.022f), EndSize = new(1.1f, 1.1f), Opacity = 0.75f, Stretch = 1f
			};
		return new WakeLayer
		{
			Rate = 73.5f * intensity,
			Side = new(0.2f, 0.95f), Along = new(-3.4f, 1f), Height = 0.04f,
			Out = new(0.5f, 2f + 4f * i), Up = new(0.5f, 1.4f + 2.6f * i), Inherit = new(0.15f, 0.6f),
			Drag = 1f, Gravity = 12f, Life = new(0.35f, 0.8f),
			StartSize = new(0.008f, 0.018f), EndSize = new(0.7f, 0.7f), Opacity = 0.7f, Stretch = 1f
		};
	}
}

// Las partículas vivas de una capa, en el búfer de su MultiMesh. Cada hueco se libra al acabar su vida. Con sitio de sobra
// emiten todas las naves; según se llena, dejan de emitir las más lejanas, y la tuya (puesto 0) siempre encuentra hueco.
public sealed class WakePool
{
	public const int Stride = 20;        // transformación (12), color (4) e INSTANCE_CUSTOM (4)
	private const float LongAgo = -1000f;
	private const float RankShare = 0.07f;   // parte del sitio que se reserva por cada puesto

	private readonly float[] _until;
	private readonly int[] _free;
	private int _freeCount;

	public WakePool(int capacity)
	{
		Capacity = capacity;
		Buffer = new float[capacity * Stride];
		_until = new float[capacity];
		_free = new int[capacity];
		Clear();
	}

	public int Capacity { get; }
	public float[] Buffer { get; }
	public bool Dirty { get; set; }   // hay algo sin subir
	public int Alive => Capacity - _freeCount;

	public void Clear()
	{
		Array.Clear(Buffer);
		for (int i = 0; i < Capacity; i++)
			_until[i] = LongAgo;
		Dirty = true;
		Begin(0f);
	}

	// Al empezar cada paso: los huecos libres, los primeros del búfer arriba del todo
	public void Begin(float now)
	{
		_freeCount = 0;
		for (int i = Capacity - 1; i >= 0; i--)
			if (_until[i] <= now)
				_free[_freeCount++] = i;
	}

	// Primer número de un hueco en el búfer, o -1 si a esa nave no le toca. rank: 0 tu nave, 1 el rival más cercano...
	public int Take(int rank, float until)
	{
		int slot;
		if (_freeCount > 0 && (rank == 0 || Alive < Capacity * (1f - RankShare * rank)))
			slot = _free[--_freeCount];
		else if (rank == 0)
			slot = Oldest();
		else
			return -1;
		_until[slot] = until;
		Dirty = true;
		return slot * Stride;
	}

	private int Oldest()
	{
		int best = 0;
		for (int i = 1; i < Capacity; i++)
			if (_until[i] < _until[best])
				best = i;
		return best;
	}
}

// Una nave en un paso de física
public struct WakeShip
{
	public FramePoint Frame;        // la pista bajo la nave...
	public float Lateral;           // ...y su sitio a lo ancho
	public Vector2 Forward;         // rumbo en planta, unitario
	public Vector2 Velocity;        // m/s, en planta
	public float Altitude;          // m sobre su altura normal
	public float HalfWidth;
	public bool Boosting, Drifting;
	public float Amount;            // PARTICLES × distancia; 0, nada
	public int Rank;                // 0 tu nave; las demás, por distancia a la cámara
	public float LightLeft, LightRight;   // luz del sitio a cada lado (WakeLight.Pack)
	public float BurstAmount;       // como Amount, para las explosiones
	public bool Cockpit;            // tu nave, vista desde su cabina
}

// Por dónde ha pasado una nave en un paso, sobre la superficie de la pista
public struct WakeBody
{
	public Vector3 From, To, Forward, Right, Velocity;
	public float FromLateral, ToLateral;
	public float Turn, Lean;        // de lado sobre la pista: con la nave girada, su lado no es el de la pista
	public float Step;              // m
	public FramePoint Frame;        // donde acaba
}

// Qué es una marca en la pista, para el shader
public enum WakeMarkKind
{
	Wake,      // la del rastro: espuma o velo de polvo
	Scratch,   // arañazo al rojo
	Ring       // onda de charco
}

// Luz del sitio donde nace una partícula, en un solo número para el shader: cuánto es naranja la barrera de ese lado y
// cuánta luz de poste le llega, las dos de 0 a 1
public static class WakeLight
{
	private const float OrangeSteps = 63f;

	public static float Pack(float orange, float post) =>
		MathF.Floor(Math.Clamp(orange, 0f, 1f) * OrangeSteps) + Math.Clamp(post, 0f, 1f) * 0.99f;

	public static (float Orange, float Post) Unpack(float packed) =>
		(MathF.Floor(packed) / OrangeSteps, (packed - MathF.Floor(packed)) / 0.99f);
}

// Lo que nace en cada paso (3), de todas las naves. Lo que sale en un paso se reparte entre la posición anterior y la
// actual de la nave, con su edad corregida: a 396 km/h son casi 2 m y, sin eso, saldría a golpes.
public sealed class WakeEmitter
{
	public const int MaxClouds = 1500, MaxDrops = 4000, MaxMarks = 1200;   // límites (7)

	private sealed class State
	{
		public Random Random;
		public bool HasLast;
		public Vector3 Base;        // punto de la superficie bajo la nave en el paso anterior
		public float Lateral;
		public float Boost, Ground = 1f, Drift;
		public float Clouds, Drops;   // lo que falta para la siguiente
		public bool HasMark;
		public Vector3 MarkEnd;
		public Vector3 MarkBase;
		public float MarkTime, MarkMeters, MarkLateral;
		public float Intensity;
		public WakeBody Body;         // el del último paso, si HasBody
		public bool HasBody;
	}

	private const float CornerReach = 6f;   // m de la barrera desde los que se mira si el camino corta una curva

	private readonly State[] _ships;
	private readonly TrackFrame _frame;
	private readonly TrackVisualSurface _visual;
	private readonly float _limit;   // m del eje de los que no pasa nada

	public WakeEmitter(int ships, int seed, WakeSurface surface, TrackFrame frame, TrackVisualSurface visual, float barrierOffset,
		WakeSettings settings)
	{
		Surface = surface;
		Settings = settings ?? WakeSettings.Default;
		_frame = frame ?? throw new ArgumentNullException(nameof(frame));
		_visual = visual ?? TrackVisualSurface.Empty;
		_limit = barrierOffset - Settings.BarrierMargin;
		_ships = new State[ships];
		for (int i = 0; i < ships; i++)
			_ships[i] = new State { Random = new Random(seed + i * 7919) };
	}

	public WakeSurface Surface { get; }
	public WakeSettings Settings { get; }
	public float Now { get; private set; }   // s de carrera
	public WakePool Clouds { get; } = new(MaxClouds);
	public WakePool Drops { get; } = new(MaxDrops);
	public WakePool Marks { get; } = new(MaxMarks);

	// I de la nave en su último paso (3.1)
	public float IntensityOf(int ship) => _ships[ship].Intensity;

	// Al empezar un paso, antes de las naves. Con dt 0 no cambia nada.
	public void Begin(float dt)
	{
		if (dt <= 0f)
			return;
		Now += dt;
		Clouds.Begin(Now);
		Drops.Begin(Now);
		Marks.Begin(Now);
	}

	// Todo borrado: RESTART o la nave recolocada
	public void Clear()
	{
		Clouds.Clear();
		Drops.Clear();
		Marks.Clear();
		for (int i = 0; i < _ships.Length; i++)
			Forget(i);
	}

	// La nave deja de levantar nada; lo que ya hay en el aire sigue
	public void Forget(int ship)
	{
		State s = _ships[ship];
		s.HasLast = false;
		s.HasBody = false;
		s.HasMark = false;
		s.Boost = s.Drift = s.Clouds = s.Drops = s.Intensity = 0f;
		s.Ground = 1f;
	}

	// Un paso de una nave. false si la han recolocado (ha saltado más de MaxJump)
	public bool Step(int index, in WakeShip ship, float dt)
	{
		if (dt <= 0f)
			return true;
		State s = _ships[index];
		WakeSettings k = Settings;
		s.Boost += ((ship.Boosting ? 1f : 0f) - s.Boost) * (1f - MathF.Exp(-dt / k.BoostTau));
		s.Drift += ((ship.Drifting ? 1f : 0f) - s.Drift) * (1f - MathF.Exp(-dt / k.BoostTau));
		s.Ground += ((ship.Altitude > k.GroundHeight ? 0f : 1f) - s.Ground) * (1f - MathF.Exp(-dt / k.GroundTau));

		FramePoint f = ship.Frame;
		Vector3 at = f.PointAt(ship.Lateral, 0f);
		Vector3 from = s.Base;
		float fromLateral = s.Lateral;
		bool had = s.HasLast;
		bool jumped = had && (at - from).LengthSquared() > k.MaxJump * k.MaxJump;
		s.Base = at;
		s.Lateral = ship.Lateral;
		s.HasLast = true;
		s.HasBody = had && !jumped;
		if (!s.HasBody)
		{
			s.HasMark = false;
			s.Intensity = 0f;
			return !jumped;
		}

		var body = new WakeBody
		{
			From = from, To = at, FromLateral = fromLateral, ToLateral = ship.Lateral,
			Forward = OnSurface(ship.Forward, f), Velocity = OnSurface(ship.Velocity, f), Frame = f,
			Step = (at - from).Length()
		};
		body.Right = Vector3.Normalize(Vector3.Cross(body.Forward, f.Normal));
		body.Turn = Vector3.Dot(body.Right, f.Right);
		body.Lean = Vector3.Dot(body.Forward, f.Right);
		s.Body = body;

		float speed = ship.Velocity.Length();
		float intensity = k.SpeedAmount(speed * 3.6f) * (1f + k.BoostGain * s.Boost) * s.Ground * (1f + k.DriftGain * s.Drift);
		s.Intensity = intensity;
		if (intensity < k.MinIntensity || ship.Amount <= 0f)
		{
			s.HasMark = false;
			return true;
		}

		float amount = ship.Amount * k.Amount;
		WakeLayer cloud = k.Cloud(Surface, intensity);
		float split = Surface.Water ? 1f : MathF.Max(0.01f, k.CloudSplit);
		cloud.Rate *= split;
		cloud.Opacity *= k.Opacity / split;
		s.Clouds = Emit(Clouds, s, cloud, s.Clouds, amount, ship, body, dt);
		s.Drops = Emit(Drops, s, k.Drops(Surface, intensity), s.Drops, amount, ship, body, dt);
		Mark(s, ship, body, intensity);
		return true;
	}

	// Por dónde ha pasado la nave en su último paso. false si no se sabe: recién colocada o fuera de la carrera
	public bool TryBody(int ship, out WakeBody body)
	{
		body = _ships[ship].Body;
		return _ships[ship].HasBody;
	}

	private float Emit(WakePool pool, State s, in WakeLayer layer, float pending, float amount, in WakeShip ship, in WakeBody body, float dt)
	{
		pending += layer.Rate * amount * dt;
		while (pending >= 1f)
		{
			pending -= 1f;
			Spawn(pool, s.Random, layer, ship, body, dt);
		}
		return pending;
	}

	private void Spawn(WakePool pool, Random random, in WakeLayer layer, in WakeShip ship, in WakeBody body, float dt)
	{
		float u = random.NextSingle();
		float side = random.NextSingle() < 0.5f ? -1f : 1f;
		float x = side * ship.HalfWidth * layer.Side.At(random.NextSingle());
		float z = layer.Along.At(random.NextSingle());
		float lateralSpeed = side * layer.Out.At(random.NextSingle());
		float up = layer.Up.At(random.NextSingle());
		float inherit = layer.Inherit.At(random.NextSingle());
		float life = layer.Life.At(random.NextSingle());
		float start = layer.StartSize.At(random.NextSingle());
		float end = layer.EndSize.At(random.NextSingle());
		float seed = random.NextSingle();
		float born = Now - (1f - u) * dt;

		Vector3 position = Place(body, u, x, z, out FramePoint here, out float lateral);

		// Dónde acaba: el freno del aire le deja recorrer su velocidad × travel. Se lleva a la superficie de allí y dentro de
		// la barrera, así que en curva y en peralte sigue la pista y no atraviesa nada
		float travel = (1f - MathF.Exp(-layer.Drag * life)) / layer.Drag;
		Vector3 path = (body.Velocity * inherit + body.Right * lateralSpeed) * travel;
		FramePoint there = _frame.At(here.Distance + Vector3.Dot(path, here.Tangent));
		there = _frame.At(there.Distance + Vector3.Dot(position + path - there.Position, there.Tangent));
		float endLateral = Math.Clamp(Vector3.Dot(position + path - there.Position, there.Right), -_limit, _limit);
		// Va en línea recta: por dentro de una curva cortaría la esquina. Lo que se salga a mitad o a un cuarto del camino, el
		// doble o el cuádruple al final
		if (MathF.Max(MathF.Abs(lateral), MathF.Abs(endLateral)) > _limit - CornerReach)
		{
			endLateral = StayInside(position, here, there, endLateral, 0.5f);
			endLateral = StayInside(position, here, there, endLateral, 0.25f);
		}
		Vector3 velocity = (there.PointAt(endLateral, 0f) - position) / travel;

		int o = pool.Take(ship.Rank, born + life);
		if (o < 0)
			return;
		Write(pool.Buffer, o, position, velocity, here.Normal, layer.Height, up, layer.Drag, layer.Gravity, layer.Opacity, life, start, end,
			born, seed, layer.Stretch, side < 0f ? ship.LightLeft : ship.LightRight);
	}

	// Dónde nace: a x y z m del centro de la nave, que en ese momento (u, de 0 a 1 en el paso) estaba entre From y To. Sobre la
	// superficie que se ve, pianos incluidos, y dentro de la barrera
	private Vector3 Place(in WakeBody body, float u, float x, float z, out FramePoint here, out float lateral)
	{
		FramePoint f = body.Frame;
		lateral = Math.Clamp(body.FromLateral + (body.ToLateral - body.FromLateral) * u + x * body.Turn + z * body.Lean, -_limit, _limit);
		Vector3 ground = body.From + (body.To - body.From) * u;
		float ahead = Vector3.Dot(body.Right * x + body.Forward * z, f.Tangent) - (1f - u) * body.Step;
		here = _frame.At(f.Distance + ahead);
		// El sitio exacto a lo largo: el del marco, corregido con lo que le falte
		Vector3 want = ground + body.Right * x + body.Forward * z;
		here = _frame.At(here.Distance + Vector3.Dot(want - here.Position, here.Tangent));
		return here.PointAt(lateral, _visual.Extra(here.Distance, lateral));
	}

	private static void Write(float[] b, int o, Vector3 position, Vector3 velocity, Vector3 n, float height, float up, float drag, float gravity,
		float opacity, float life, float start, float end, float born, float seed, float stretch, float light)
	{
		b[o] = velocity.X; b[o + 1] = n.X; b[o + 2] = up; b[o + 3] = position.X;
		b[o + 4] = velocity.Y; b[o + 5] = n.Z; b[o + 6] = drag; b[o + 7] = position.Y;
		b[o + 8] = velocity.Z; b[o + 9] = height; b[o + 10] = gravity; b[o + 11] = position.Z;
		b[o + 12] = opacity; b[o + 13] = life; b[o + 14] = start; b[o + 15] = end;
		b[o + 16] = born; b[o + 17] = seed; b[o + 18] = stretch; b[o + 19] = light;
	}

	// Una partícula de explosión (4). Se lleva casi toda la velocidad de la nave y llega a más de 100 m: no se guía por la pista
	// como el rastro, sale recta y se acaba al llegar a la barrera
	public void PutBurst(WakePool pool, Random random, in WakeShip ship, in WakeBody body, in BurstGrain g, float dt)
	{
		float u = random.NextSingle();
		float born = Now - (1f - u) * dt;
		Vector3 position = Place(body, u, g.X, g.Z, out FramePoint here, out float lateral);

		// Hasta que caiga, si cae antes de acabar su vida
		float life = g.Life;
		if (pool == Drops)
			life = MathF.Min(life, (g.Up + MathF.Sqrt(g.Up * g.Up + 2f * g.Gravity * g.Height)) / g.Gravity);
		// De lado, sin pasar en recto de la barrera
		float room = MathF.Max(0f, _limit - MathF.Sign(g.Out) * lateral) / Travel(g.Drag, life);
		Vector3 velocity = body.Velocity * g.Inherit + body.Right * Math.Clamp(g.Out, -room, room);
		// A mitad de camino, sobre la superficie: en una cuesta la sigue
		float half = Travel(g.Drag, life * 0.5f);
		Vector3 path = velocity * half;
		FramePoint there = _frame.At(here.Distance + Vector3.Dot(path, here.Tangent));
		there = _frame.At(there.Distance + Vector3.Dot(position + path - there.Position, there.Tangent));
		float lift = Vector3.Dot(position + path - there.Position, there.Normal);
		velocity -= there.Normal * (lift / half);

		// En una curva puede llegar a la barrera antes: ahí se acaba
		FramePoint f = here;
		float before = MathF.Abs(lateral);
		for (int i = 1; i <= WallSteps; i++)
		{
			Vector3 at = position + velocity * Travel(g.Drag, life * i / WallSteps);
			f = _frame.At(f.Distance + Vector3.Dot(at - f.Position, f.Tangent));
			float now = MathF.Abs(Vector3.Dot(at - f.Position, f.Right));
			if (now > _limit + 0.01f)
			{
				float part = now > before ? Math.Clamp((_limit - before) / (now - before), 0f, 1f) : 0f;
				life *= (i - 1 + part) / WallSteps;
				break;
			}
			before = now;
		}
		if (life < MinBurstLife)
			return;
		int o = pool.Take(ship.Rank, born + life);
		if (o >= 0)
			Write(pool.Buffer, o, position, velocity, here.Normal, g.Height, g.Up, g.Drag, g.Gravity, g.Opacity, life, g.Start, g.End, born,
				random.NextSingle(), g.Stretch, g.X < 0f ? ship.LightLeft : ship.LightRight);
	}

	private const int WallSteps = 6;
	private const float MinBurstLife = 0.05f;   // s

	// Lo que avanza en t segundos, por cada m/s, con el freno del aire
	private static float Travel(float drag, float t) => (1f - MathF.Exp(-drag * t)) / drag;

	// Un punto de la superficie bajo la nave, a x m de su centro
	public Vector3 OnTrack(in WakeBody body, float x) => Place(body, 1f, x, 0f, out _, out _);

	// Una onda de charco: un anillo que se abre hasta radius y se apaga
	public void PutRing(in WakeShip ship, in WakeBody body, float x, float z, float radius, float opacity, float life)
	{
		Place(body, 1f, x, z, out FramePoint f, out float lateral);
		Vector3 center = f.PointAt(lateral, _visual.MaxExtra(f.Distance, radius, lateral - radius, lateral + radius));
		PutMark(WakeMarkKind.Ring, ship, f.Normal, center - f.Tangent * radius, center + f.Tangent * radius, radius, opacity, life, Now, 0f,
			radius * 2f, lateral, lateral);
	}

	// Un trozo de arañazo al rojo
	public void PutScratch(in WakeShip ship, in WakeBody body, Vector3 from, Vector3 to, float half, float opacity, float born, float life,
		float metres)
	{
		float length = (to - from).Length();
		if (length > 0.01f)
			PutMark(WakeMarkKind.Scratch, ship, body.Frame.Normal, from, to, half, opacity, life, born, metres, length, 0f, 0f);
	}

	// Una marca de a a end, que nació en a a la hora born y en end, ahora. lateralA y lateralB: a lo ancho, para cortarla en el muro
	private void PutMark(WakeMarkKind kind, in WakeShip ship, Vector3 n, Vector3 a, Vector3 end, float half, float opacity, float life,
		float born, float metres, float length, float lateralA, float lateralB)
	{
		int o = Marks.Take(ship.Rank, Now + life);
		if (o < 0)
			return;
		float[] b = Marks.Buffer;
		b[o] = end.X; b[o + 1] = n.X; b[o + 2] = metres; b[o + 3] = a.X;
		b[o + 4] = end.Y; b[o + 5] = n.Z; b[o + 6] = length; b[o + 7] = a.Y;
		b[o + 8] = end.Z; b[o + 9] = half; b[o + 10] = (float)kind; b[o + 11] = a.Z;
		b[o + 12] = opacity; b[o + 13] = life;
		// Lo que le queda hasta el muro a cada lado: la cinta se ensancha en el shader y ahí se corta
		b[o + 14] = MathF.Max(0f, _limit + MathF.Min(lateralA, lateralB));
		b[o + 15] = MathF.Max(0f, _limit - MathF.Max(lateralA, lateralB));
		b[o + 16] = born; b[o + 17] = Now; b[o + 18] = 0f; b[o + 19] = MathF.Max(ship.LightLeft, ship.LightRight);
	}

	private float StayInside(Vector3 position, in FramePoint here, in FramePoint there, float endLateral, float part)
	{
		Vector3 path = there.PointAt(endLateral, 0f) - position;
		FramePoint f = _frame.At(here.Distance + part * Vector3.Dot(path, here.Tangent));
		float lateral = Vector3.Dot(position + path * part - f.Position, f.Right);
		return MathF.Abs(lateral) <= _limit ? endLateral : endLateral - (lateral - MathF.Sign(lateral) * _limit) / part;
	}

	// Un trozo de cinta cada MarkStep metros, que empieza por detrás del centro de la nave
	private void Mark(State s, in WakeShip ship, in WakeBody body, float intensity)
	{
		WakeSettings k = Settings;
		bool water = Surface.Water;
		float half = ship.HalfWidth * (water ? k.WaterMarkWidth : k.DustMarkWidth);
		if (!s.HasMark)
		{
			s.HasMark = true;
			s.MarkBase = body.To;
			s.MarkEnd = MarkPoint(ship, body, half, out s.MarkLateral);
			s.MarkTime = Now;
			return;
		}
		if ((body.To - s.MarkBase).LengthSquared() < k.MarkStep * k.MarkStep)
			return;
		Vector3 end = MarkPoint(ship, body, half, out float lateral);
		float length = (end - s.MarkEnd).Length();
		float life = water ? k.WaterMarkLife : k.DustMarkLife;
		float opacity = (water ? k.WaterMarkOpacity * (0.5f + 0.5f * Surface.Wet) : k.DustMarkOpacity) * MathF.Min(1f, 1.4f * intensity)
			* k.MarkOpacity;
		if (length > 0.01f && opacity > 0f)
			PutMark(WakeMarkKind.Wake, ship, body.Frame.Normal, s.MarkEnd, end, half, opacity, life, s.MarkTime, s.MarkMeters, length, lateral,
				s.MarkLateral);
		s.MarkMeters = (s.MarkMeters + length) % 4000f;
		s.MarkBase = body.To;
		s.MarkEnd = end;
		s.MarkLateral = lateral;
		s.MarkTime = Now;
	}

	// Detrás de la nave, a la altura de lo más alto que pisa la cinta: un piano no la atraviesa
	private Vector3 MarkPoint(in WakeShip ship, in WakeBody body, float half, out float lateral)
	{
		Vector3 behind = body.To - body.Forward * Settings.MarkBehind;
		FramePoint f = _frame.At(body.Frame.Distance + Vector3.Dot(behind - body.To, body.Frame.Tangent));
		lateral = Vector3.Dot(behind - f.Position, f.Right);
		return f.PointAt(lateral, _visual.MaxExtra(f.Distance, Settings.MarkStep, lateral - half, lateral + half));
	}

	// Un vector en planta, tumbado sobre la pista
	private static Vector3 OnSurface(Vector2 v, in FramePoint f)
	{
		float along = v.X * f.PlanTangent.X + v.Y * f.PlanTangent.Z;
		float side = v.X * f.PlanRight.X + v.Y * f.PlanRight.Z;
		return f.Tangent * along + f.Right * side;
	}
}

// Cuánta luz de los postes llega a cada punto de la vuelta, de 0 a 1: entera bajo su foco y nada a 25 m. Calculado al montar
public sealed class WakePostMap
{
	private const float Reach = 25f, Cell = 2f;   // m

	private readonly float[] _light;
	private readonly float _lap;

	public WakePostMap(IReadOnlyList<LightPostPoint> points, float lap)
	{
		_lap = lap;
		_light = new float[points == null || points.Count == 0 || lap <= 0f ? 0 : (int)MathF.Ceiling(lap / Cell)];
		for (int i = 0; i < _light.Length; i++)
			for (int k = 0; k < points.Count; k++)
			{
				float d = i * Cell - points[k].S;
				d = MathF.Abs(d - MathF.Round(d / lap) * lap);
				float w = Math.Clamp(1f - d / Reach, 0f, 1f);
				_light[i] = MathF.Max(_light[i], w * w * (3f - 2f * w));
			}
	}

	public float At(float s)
	{
		if (_light.Length == 0)
			return 0f;
		float at = (s % _lap + _lap) % _lap / Cell;
		int i = (int)at % _light.Length;
		return _light[i] + (_light[(i + 1) % _light.Length] - _light[i]) * (at - MathF.Floor(at));
	}
}
