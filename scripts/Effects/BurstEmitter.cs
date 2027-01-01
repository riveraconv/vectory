using System;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;

namespace Vectory.Effects;

// Lo que recibe el casco al tocar el suelo (4.4), en los muelles de RideMotion: m/s y rad/s
public readonly record struct BurstTouch(float Height, float Pitch, float Roll);

// Una partícula de explosión, ya sorteada
public struct BurstGrain
{
	public float X, Z, Height;    // m: a la derecha y hacia el morro desde el centro de la nave, y sobre la pista
	public float Out, Up;         // m/s: hacia la derecha y hacia arriba
	public float Inherit, Drag, Gravity, Life;
	public float Start, End, Opacity, Stretch;
}

// Las explosiones (spec docs/naves-10-rastro.md, 4.2 a 4.5) y el agua o el polvo de los aterrizajes (5) de todas las naves. Nubes, gotas y marcas salen en las capas del
// rastro y las chispas, en las de los choques. Lo que nace durante unas décimas sale paso a paso, donde está la nave en cada
// uno: la cortina queda a lo largo de su camino. Lógica pura.
public sealed class BurstEmitter
{
	private const float RankShare = 0.07f;        // como WakePool: lo que se reserva de las chispas por cada puesto

	private const float DropTime = 0.13f, SheetTime = 0.12f, SprayTime = 0.16f;        // s: agua
	private const float DustTime = 0.14f, GrainTime = 0.12f;                           // s: polvo
	private const int Rings = 2;
	private const float RingGap = 0.05f, RingLife = 0.9f, RingOpacity = 0.6f;          // s

	private const float TouchHeight = 6.2f, TouchPitch = 0.22f, TouchRoll = 0.5f;
	private const float ScrapeDelay = 0.07f, ScrapeTime = 0.15f, ScrapeTimeGain = 0.12f;   // s
	private const float SparkRate = 1050f, EmberShare = 0.07f;
	private const float SparkDrag = 0.6f, SparkGravity = 17f, SparkBounce = 0.42f;
	private const float BellyHalf = 1.9f;                                              // m: tope de semiancho de la panza
	private const float ScratchSide = 0.32f, ScratchHalf = 0.035f, ScratchLife = 1.5f;
	private const float FlashFade = 0.07f;                                             // s

	private sealed class State
	{
		public Random Random;
		public bool HasDistance;
		public float Distance;        // m, en el paso anterior
		public float Wait;            // s hasta que pueda saltar otra
		public int Bursts;
		public bool Unheard;          // ha saltado una y aún no se ha pedido su sonido
		public BurstKind HeardKind;
		public float HeardK;

		// La nube, el agua y los granos que quedan por salir
		public bool Throwing, Water;
		public float K, Scale, Age;
		public float GainLeft, GainRight;

		// El roce
		public bool Scraping, HasScratch;
		public float ScrapeK, ScrapeAge, Sparks;
		public Vector3 ScratchLeft, ScratchRight;
		public float ScratchTime, ScratchMeters;
	}

	private readonly WakeEmitter _wake;
	private readonly State[] _ships;

	public BurstEmitter(WakeEmitter wake, BurstZones zones, int ships, int seed, BurstSettings settings)
	{
		_wake = wake ?? throw new ArgumentNullException(nameof(wake));
		Zones = zones ?? throw new ArgumentNullException(nameof(zones));
		Settings = settings ?? BurstSettings.Default;
		_ships = new State[ships];
		for (int i = 0; i < ships; i++)
			_ships[i] = new State { Random = new Random(seed + i * 104729) };
	}

	public BurstZones Zones { get; }
	public BurstSettings Settings { get; }

	// Luz de las chispas de tu nave: fuerza (0, apagada) y sitio
	public float Flash { get; private set; }
	public Vector3 FlashAt { get; private set; }

	// Explosiones de una nave en esta carrera
	public int CountOf(int ship) => _ships[ship].Bursts;

	// La explosión de esta nave que aún no ha sonado, con su fuerza. Los aterrizajes no cuentan: ya tienen su sonido
	public bool TryTakeSound(int ship, out BurstKind kind, out float k)
	{
		State s = _ships[ship];
		kind = s.HeardKind;
		k = s.HeardK;
		bool any = s.Unheard;
		s.Unheard = false;
		return any;
	}

	// Al empezar un paso, antes de las naves
	public void Begin(float dt)
	{
		if (dt <= 0f)
			return;
		Flash *= MathF.Exp(-dt / FlashFade);
		if (Flash < 0.002f)
			Flash = 0f;
	}

	public void Forget(int ship)
	{
		State s = _ships[ship];
		s.HasDistance = s.Throwing = s.Scraping = s.HasScratch = s.Unheard = false;
		s.Wait = 0f;
	}

	// Un paso de una nave, después del suyo en WakeEmitter. true si toca el suelo: touch, lo que recibe su casco
	public bool Step(int index, in WakeShip ship, float dt, SparkField sparks, out BurstTouch touch)
	{
		touch = default;
		if (dt <= 0f)
			return false;
		State s = _ships[index];
		s.Wait -= dt;
		float from = s.Distance;
		bool had = s.HasDistance;
		s.Distance = ship.Frame.Distance;
		s.HasDistance = true;
		if (!_wake.TryBody(index, out WakeBody body))
		{
			s.Throwing = s.Scraping = s.HasScratch = false;
			return false;
		}
		bool touched = false;
		if (had && CanBurst(s, ship))
		{
			float moved = ship.Frame.Distance - from;
			moved -= Zones.Lap * MathF.Round(moved / Zones.Lap);
			for (int i = 0; i < Zones.Count && !touched && s.Wait <= 0f; i++)
				if (Zones.Crosses(i, from, moved, body.FromLateral, body.ToLateral, ship.HalfWidth * Settings.ShipMargin)
					&& s.Random.NextSingle() < Settings.Chance)
					touched = Burst(index, ship, Settings.Kind(_wake.Surface, s.Random.NextSingle()), out touch);
		}
		if (s.Throwing)
			Throw(s, ship, body, dt);
		if (s.Scraping)
			Scrape(index, s, ship, body, dt, sparks);
		return touched;
	}

	private bool CanBurst(State s, in WakeShip ship) =>
		s.Wait <= 0f && ship.BurstAmount > 0f && ship.Altitude <= _wake.Settings.GroundHeight && ship.Velocity.Length() * 3.6f >= Settings.MinKmh;

	// Empieza una explosión. true si la nave toca el suelo
	public bool Burst(int index, in WakeShip ship, BurstKind kind, out BurstTouch touch)
	{
		touch = default;
		State s = _ships[index];
		float k = Settings.Strength(ship.Velocity.Length() * 3.6f);
		s.Bursts++;
		s.Unheard = true;
		s.HeardKind = kind;
		s.HeardK = k;
		s.Wait = kind == BurstKind.Water ? Settings.WaterWait : Settings.DryWait;
		if (kind != BurstKind.Sparks)
			StartThrow(s, k, kind == BurstKind.DustAndSparks ? 0.6f : 1f);
		if (kind is not (BurstKind.Sparks or BurstKind.DustAndSparks))
			return false;
		s.Scraping = true;
		s.HasScratch = false;
		s.ScrapeK = k;
		s.ScrapeAge = -ScrapeDelay;
		s.Sparks = 0f;
		touch = new BurstTouch(-TouchHeight * MathF.Min(1.15f, 0.6f + 0.5f * k) * Settings.Touch,
			(s.Random.NextSingle() < 0.5f ? -1f : 1f) * TouchPitch * Settings.Touch, Range(s.Random, -TouchRoll, TouchRoll) * Settings.Touch);
		return true;
	}

	// Una nave aterriza (5): agua o polvo, sin toque y sin contar como explosión. Las chispas son las de LandingEmitter. Mientras
	// dura no salta ninguna zona. Se llama antes del Step de ese paso
	public void Land(int index, in WakeShip ship, LandingLevel level)
	{
		if (level == LandingLevel.None || ship.BurstAmount <= 0f)
			return;
		State s = _ships[index];
		s.Wait = _wake.Surface.Water ? Settings.WaterWait : Settings.DryWait;
		StartThrow(s, level == LandingLevel.Strong ? Settings.LandingStrong : Settings.LandingMedium, 1f);
	}

	// --- Agua y polvo ---

	// dust: parte del polvo que sale; el agua va con lo mojada que esté la pista
	private void StartThrow(State s, float k, float dust)
	{
		s.Throwing = true;
		s.Water = _wake.Surface.Water;
		s.K = k;
		s.Age = 0f;
		s.Scale = s.Water ? 0.6f + 0.4f * _wake.Surface.Wet : dust;
		// Un lado salta más que el otro
		s.GainLeft = Range(s.Random, 0.7f, 1.25f);
		s.GainRight = Range(s.Random, 0.7f, 1.25f);
	}

	private enum Layer
	{
		Drop,    // gotas
		Sheet,   // la lámina que hace la cortina
		Spray,   // nube de agua
		Dust,
		Grain
	}

	private void Throw(State s, in WakeShip ship, in WakeBody body, float dt)
	{
		float age = s.Age, next = age + dt;
		float amount = s.K * s.Scale * Settings.Amount * ship.BurstAmount;
		s.Age = next;
		for (int side = -1; side <= 1; side += 2)
		{
			if (s.Water)
			{
				Emit(s, Layer.Drop, 210f * amount, DropTime, age, dt, side, ship, body);
				Emit(s, Layer.Sheet, 46f * amount, SheetTime, age, dt, side, ship, body);
				Emit(s, Layer.Spray, 26f * amount, SprayTime, age, dt, side, ship, body);
				for (int i = 0; i < Rings; i++)
					if (i * RingGap >= age && i * RingGap < next)
						Ring(s, ship, body, side);
			}
			else
			{
				Emit(s, Layer.Dust, 52f * amount, DustTime, age, dt, side, ship, body);
				Emit(s, Layer.Grain, 105f * amount, GrainTime, age, dt, side, ship, body);
			}
		}
		if (next >= SprayTime)
			s.Throwing = false;
	}

	// Lo que toca en este paso de las count que salen a lo largo de time
	private void Emit(State s, Layer layer, float count, float time, float age, float dt, int side, in WakeShip ship, in WakeBody body)
	{
		int total = (int)MathF.Round(count);
		int from = (int)(total * MathF.Min(1f, age / time)), to = (int)(total * MathF.Min(1f, (age + dt) / time));
		WakePool pool = layer is Layer.Drop or Layer.Grain ? _wake.Drops : _wake.Clouds;
		for (int i = from; i < to; i++)
		{
			BurstGrain g = Grain(s, layer, side, ship);
			_wake.PutBurst(pool, s.Random, ship, body, g, dt);
		}
	}

	private BurstGrain Grain(State s, Layer layer, int side, in WakeShip ship)
	{
		Random r = s.Random;
		float k = s.K, gain = side < 0 ? s.GainLeft : s.GainRight;
		float reach = 0.6f + 0.4f * k, lift = 0.55f + 0.45f * k;                       // agua
		float swell = layer is Layer.Dust ? 0.65f + 0.45f * k : 0.7f + 0.4f * k;       // tamaño de las nubes
		float e = layer is Layer.Dust or Layer.Grain ? r.NextSingle() : Range(r, 0.45f, 1f);
		BurstGrain g = layer switch
		{
			Layer.Drop => new BurstGrain
			{
				X = Range(r, 0.2f, 0.75f), Z = Range(r, -2.5f, 3.4f), Height = 0.05f,
				Out = (3f + 13f * e * gain) * reach, Up = (3.5f + 11f * e * Range(r, 0.5f, 1f)) * lift,
				Inherit = Range(r, 0.72f, 1.02f), Drag = 0.45f, Gravity = 15f, Life = Range(r, 0.7f, 1.5f),
				Start = Range(r, 0.01f, 0.034f), End = 1.1f, Opacity = 0.85f, Stretch = 1f
			},
			Layer.Sheet => new BurstGrain
			{
				X = Range(r, 0.3f, 0.7f), Z = Range(r, -2f, 2.2f), Height = 0.1f,
				Out = (4f + 11f * e * gain) * reach, Up = (4f + 9f * e) * lift,
				Inherit = Range(r, 0.76f, 1f), Drag = 0.8f, Gravity = 14f, Life = Range(r, 0.55f, 1.05f),
				Start = Range(r, 0.18f, 0.34f), End = Range(r, 0.9f, 1.8f) * swell, Opacity = 0.6f * Settings.Opacity, Stretch = 2.4f
			},
			Layer.Spray => new BurstGrain
			{
				X = Range(r, 0.3f, 0.9f), Z = Range(r, -3f, 1f), Height = 0.2f,
				Out = Range(r, 2f, 8f), Up = Range(r, 2f, 6f),
				Inherit = Range(r, 0.55f, 0.95f), Drag = 1.7f, Gravity = 1.5f, Life = Range(r, 0.7f, 1.5f),
				Start = Range(r, 0.4f, 0.7f), End = Range(r, 1.9f, 3.4f) * swell, Opacity = 0.3f * Settings.Opacity, Stretch = 0.8f
			},
			Layer.Dust => new BurstGrain
			{
				X = Range(r, 0.05f, 0.8f), Z = Range(r, -2.5f, 2f), Height = 0.15f,
				Out = 1f + 7.5f * e, Up = Range(r, 1.2f, 2.4f + 7f * (1f - 0.6f * e)),
				Inherit = Range(r, 0.62f, 1f), Drag = 1.5f, Gravity = 1.2f, Life = Range(r, 0.9f, 2f),
				Start = Range(r, 0.35f, 0.6f), End = Range(r, 1.9f, 3.6f) * swell, Opacity = 0.46f * Settings.Opacity, Stretch = 0.8f
			},
			_ => new BurstGrain
			{
				X = Range(r, 0.05f, 0.8f), Z = Range(r, -2.5f, 2f), Height = 0.05f,
				Out = Range(r, 1f, 10f), Up = Range(r, 1.5f, 8.5f),
				Inherit = Range(r, 0.6f, 1f), Drag = 0.8f, Gravity = 14f, Life = Range(r, 0.5f, 1.2f),
				Start = Range(r, 0.01f, 0.03f), End = 0.7f, Opacity = 0.85f, Stretch = 1f
			}
		};
		g.X *= side * ship.HalfWidth;
		g.Out *= side;
		if (ship.Cockpit)
		{
			g.Z += Settings.CockpitAhead;
			g.Inherit += Settings.CockpitInherit;
		}
		return g;
	}

	// Una onda de charco: un anillo que se abre en la pista
	private void Ring(State s, in WakeShip ship, in WakeBody body, int side)
	{
		float radius = Range(s.Random, 2.2f, 3.6f) * (0.7f + 0.4f * s.K);
		float x = side * ship.HalfWidth * Range(s.Random, 0.2f, 0.6f);
		_wake.PutRing(ship, body, x, ship.Cockpit ? Settings.CockpitAhead : 0f, radius, RingOpacity * Settings.Opacity, RingLife);
	}

	// --- Chispas ---

	// Mientras la panza roza: chispas, dos arañazos al rojo y, en tu nave, la luz
	private void Scrape(int index, State s, in WakeShip ship, in WakeBody body, float dt, SparkField sparks)
	{
		float duration = ScrapeTime + ScrapeTimeGain * s.ScrapeK;
		s.ScrapeAge += dt;
		if (s.ScrapeAge < 0f)
			return;
		if (s.ScrapeAge > duration || ship.Altitude > _wake.Settings.GroundHeight)
		{
			s.Scraping = s.HasScratch = false;
			return;
		}
		float half = MathF.Min(ship.HalfWidth, BellyHalf);
		float fade = 1f - 0.5f * s.ScrapeAge / duration;
		s.Sparks += SparkRate * s.ScrapeK * fade * Settings.Amount * ship.BurstAmount * dt;
		while (s.Sparks >= 1f)
		{
			s.Sparks -= 1f;
			if (sparks != null && (ship.Rank == 0 || sparks.Count < sparks.Capacity * (1f - RankShare * ship.Rank)))
				sparks.Add(SparkOf(s.Random, body, half));
		}

		Vector3 left = _wake.OnTrack(body, -ScratchSide * half), right = _wake.OnTrack(body, ScratchSide * half);
		if (s.HasScratch)
		{
			_wake.PutScratch(ship, body, s.ScratchLeft, left, ScratchHalf, fade, s.ScratchTime, ScratchLife, s.ScratchMeters);
			_wake.PutScratch(ship, body, s.ScratchRight, right, ScratchHalf, fade, s.ScratchTime, ScratchLife, s.ScratchMeters);
			s.ScratchMeters = (s.ScratchMeters + body.Step) % 1000f;
		}
		s.HasScratch = true;
		s.ScratchLeft = left;
		s.ScratchRight = right;
		s.ScratchTime = _wake.Now;

		if (index != 0)
			return;
		Flash = MathF.Min(1.2f, s.ScrapeK) * Range(s.Random, 0.7f, 1.1f) * Settings.Light;
		FlashAt = body.To + body.Frame.Normal * 0.5f - body.Forward * 1.2f;
	}

	private static Spark SparkOf(Random r, in WakeBody body, float half)
	{
		float side = r.NextSingle() < 0.5f ? -1f : 1f;
		bool ember = r.NextSingle() < EmberShare;
		Vector3 at = Vector3.Lerp(body.From, body.To, r.NextSingle()) + body.Right * (side * Range(r, 0.12f, 0.5f) * half)
			+ body.Forward * Range(r, -2.4f, 1f) + body.Frame.Normal * 0.05f;
		Vector3 velocity = body.Velocity * Range(r, 0.4f, 0.9f)
			+ body.Right * (side * (ember ? Range(r, 1f, 3f) : Range(r, 0.5f, 9f)) + Range(r, -1.5f, 1.5f))
			+ body.Frame.Normal * (ember ? Range(r, 1f, 3f) : Range(r, 0.4f, 6.5f));
		return new Spark
		{
			Position = at, Velocity = velocity, Ember = ember, Hint = body.Frame.Distance,
			Life = ember ? Range(r, 0.9f, 1.5f) : Range(r, 0.22f, 0.75f),
			Gravity = SparkGravity, Drag = SparkDrag, Bounce = SparkBounce
		};
	}

	private static float Range(Random r, float a, float b) => a + (b - a) * r.NextSingle();
}
