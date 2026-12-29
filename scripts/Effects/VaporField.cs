using System;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;

namespace Vectory.Effects;

// Una nave en este frame, para su vapor. Pose: el casco dibujado, con su idle. Distance: metros a la cámara. Quality:
// PARTICLES (0 = no emite). Flame: intensidad de sus thrusters, para el tinte
public readonly record struct VaporShip(ShipPose Pose, Vector3 Velocity, SurfacePoint Surface, float Distance, float Quality, float Flame);

// Una bocanada, lista para dibujar. Height: altura del centro sobre la pista
public struct VaporSprite
{
	public Vector3 Position, Normal;
	public float Height, Radius, Rotation, Opacity, Tint;
	public int Ship, Tile;
}

// Vapor de las bocas de sustentación de todas las naves (spec docs/naves-7-idle.md, 5.4): sale de la ranura de cada boca,
// baja, pega en la pista y se abre. La nave 0 es la tuya. Cada bocanada guarda el plano de la pista bajo ella («abajo» y «a
// los lados» van respecto a él) y lo refresca al alejarse. Con el máximo lleno, una nueva sustituye a la más gastada de la
// nave más lejana que la suya; si no hay ninguna más lejos, no sale. Tu nave cuenta como la más cercana, así que siempre
// emite. Lógica pura, sin reservar memoria tras construirse.
public sealed class VaporField
{
	public const int MaxPuffs = 1200;
	public const int MaxMouths = 8;
	public const int Tiles = 4;   // nubes de la textura

	// Rivales: la mitad siempre, la mitad de eso de lejos y nada de muy lejos (m)
	public const float RivalShare = 0.5f;
	public const float HalfDistance = 60f;
	public const float MaxDistance = 150f;

	// Nacer
	private const float BackSpeed = 1.6f;   // m/s, el de fondo; el del soplo va en la ficha
	private const float BackRadius = 0.12f, PuffRadius = 0.13f;
	private const float BackLife = 1.5f, PuffLife = 1.7f;
	private const float BackOpacity = 0.20f, PuffOpacity = 0.60f;
	private const float SpeedMin = 0.75f, SpeedMax = 1.15f;
	private const float RadiusMin = 0.7f, RadiusMax = 1.3f;
	private const float LifeMin = 0.6f, LifeMax = 1.3f;
	private const float SideSpeed = 0.55f;      // ± m/s
	private const float Inherit = 0.9f;         // de la velocidad de la nave
	private const float BirthSpread = 0.3f;     // m por debajo de la boca, para que no salgan en capas
	private const float FailedSpeed = 0.6f;     // velocidad del soplo de una boca que no empuja nada
	private const float MaxEmitTime = 0.1f;     // s: tras un parón no sale todo de golpe

	// Moverse
	public const float HitHeight = 0.32f;       // m: aquí pega en la pista
	public const float MinHeight = 0.12f;
	private const float SpreadBase = 0.62f, SpreadMin = 0.5f, SpreadMax = 1.3f;   // 0,31–0,81 de lo que caía
	private const float BounceMin = 0.12f, BounceMax = 0.47f;
	private const float RiseSpeed = 0.22f;
	private const float RiseRate = 1.2f;        // 1/s
	private const float FallDrag = 0.9f, GroundDrag = 2.3f;   // 1/s
	private const float Spin = 0.5f;            // rad/s

	// Verse
	private const float FallGrowth = 2.2f, GroundGrowth = 5.2f;   // 3,2 y 6,2 veces al final
	private const float GrowthPower = 0.6f;
	private const float GrowthTime = 0.2f;      // s en pasar de un crecimiento al otro al pegar
	private const float FadeInRate = 14f;
	private const float TintStrength = 0.8f;
	private const float TintFalloff = 2.2f;
	private const float FlameReach = 0.6f;      // m: la llama alumbra a lo largo, no solo en la boca

	// Plano de la pista: se refresca cada metro que avanza, como mucho estas por paso (más si el paso es largo)
	private const float RefreshDistance = 1f;
	private const int RefreshPerStep = 96;

	private struct Puff
	{
		public Vector3 Position, Velocity;
		public Vector3 Normal;    // plano de la pista: Normal · p = Level
		public float Level;
		public float S;           // m sobre el eje, y dónde se miró el plano
		public Vector3 Anchor;
		public float Age, Life, Size, Opacity, Rotation, Spin;
		public float Growth;      // 0 cayendo, 1 a ras de suelo
		public byte Ship, Mouth, Tile;
		public bool Landed;
	}

	private readonly Puff[] _puffs = new Puff[MaxPuffs];
	private readonly Random _random;
	private readonly TrackFrame _frame;
	private readonly int[] _alive;
	private readonly float[] _distance;
	private readonly float[] _accumulator;
	private readonly Vector3[] _down;
	private readonly Vector3[] _mouth;
	private readonly float[] _power;
	private int _cursor;

	// frame: null, la pista es el plano de debajo de la nave al salir
	public VaporField(int ships, Random random, TrackFrame frame = null)
	{
		_random = random ?? throw new ArgumentNullException(nameof(random));
		_frame = frame;
		_alive = new int[ships];
		_distance = new float[ships];
		_down = new Vector3[ships];
		_accumulator = new float[ships * MaxMouths];
		_mouth = new Vector3[ships * MaxMouths];
		_power = new float[ships * MaxMouths];
	}

	public int Count { get; private set; }
	public int Alive(int ship) => _alive[ship];

	// Parte de las bocanadas que emite una nave
	public static float Share(int ship, float distance)
	{
		if (ship == 0)
			return 1f;
		if (!(distance <= MaxDistance))
			return 0f;
		return distance > HalfDistance ? RivalShare * 0.5f : RivalShare;
	}

	// Lo que sale de una nave en este frame, después de su LiftState.Update. También deja dónde están sus bocas y su llama,
	// para el tinte
	public void Emit(int ship, LiftState lift, IdleProfile profile, in VaporShip source, float dt)
	{
		_distance[ship] = ship == 0 ? -1f : source.Distance;
		_down[ship] = -source.Pose.Up;
		int first = ship * MaxMouths;
		int count = Math.Min(lift.Count, MaxMouths);
		float amount = lift.Fx * source.Quality * Share(ship, source.Distance) * Math.Clamp(dt, 0f, MaxEmitTime);
		for (int m = 0; m < MaxMouths; m++)
		{
			int k = first + m;
			if (m >= count)
			{
				_power[k] = 0f;
				_accumulator[k] = 0f;
				continue;
			}
			LiftNozzle n = lift[m];
			_mouth[k] = source.Pose.Point(n.Position);
			_power[k] = n.Power * source.Flame;
			float acc = _accumulator[k] + amount * (n.Puffing ? profile.PuffRate * n.Output : profile.VaporRate);
			for (; acc >= 1f; acc -= 1f)
			{
				int slot = Place(ship);
				if (slot >= 0)
					Spawn(ref _puffs[slot], ship, m, n, profile, source);
			}
			_accumulator[k] = acc;
		}
	}

	// Con dt 0 (pausa) no cambia nada
	public void Update(float dt)
	{
		if (!(dt > 0f))
			return;
		float fall = MathF.Exp(-FallDrag * dt), ground = MathF.Exp(-GroundDrag * dt);
		float rise = 1f - MathF.Exp(-RiseRate * dt);
		for (int i = 0; i < Count; i++)
		{
			ref Puff p = ref _puffs[i];
			p.Age += dt;
			if (p.Age >= p.Life)
			{
				Remove(i--);
				continue;
			}
			// Con números sueltos: son cientos por frame, y en Debug cada operación con Vector3 es una llamada
			float nx = p.Normal.X, ny = p.Normal.Y, nz = p.Normal.Z;
			float vx = p.Velocity.X, vy = p.Velocity.Y, vz = p.Velocity.Z;
			float vertical = vx * nx + vy * ny + vz * nz;
			float drag = p.Landed ? ground : fall;
			float along = vertical;
			if (p.Landed)
			{
				along += (RiseSpeed - along) * rise;
				if (p.Growth < 1f)
					p.Growth = MathF.Min(1f, p.Growth + dt / GrowthTime);
			}
			along -= vertical * drag;   // lo de los lados se frena; lo de la normal, no
			vx = vx * drag + nx * along;
			vy = vy * drag + ny * along;
			vz = vz * drag + nz * along;
			p.Velocity.X = vx; p.Velocity.Y = vy; p.Velocity.Z = vz;
			float x = p.Position.X + vx * dt, y = p.Position.Y + vy * dt, z = p.Position.Z + vz * dt;
			p.Position.X = x; p.Position.Y = y; p.Position.Z = z;
			p.Rotation += p.Spin * dt;
			float height = x * nx + y * ny + z * nz - p.Level;
			if (!p.Landed && height < HitHeight)
				Land(ref p);
			if (height < MinHeight)
				KeepAbove(ref p);
		}
		RefreshPlanes(dt);
	}

	// Recolocación o casco nuevo: fuera las de esa nave
	public void Clear(int ship)
	{
		for (int i = Count - 1; i >= 0; i--)
		{
			if (_puffs[i].Ship == ship)
				Remove(i);
		}
		Array.Clear(_accumulator, ship * MaxMouths, MaxMouths);
	}

	// Todo lo que hace falta para dibujar una, de una vez
	public void Read(int i, ref VaporSprite sprite)
	{
		ref readonly Puff p = ref _puffs[i];
		sprite.Position = p.Position;
		sprite.Normal = p.Normal;
		sprite.Height = p.Position.X * p.Normal.X + p.Position.Y * p.Normal.Y + p.Position.Z * p.Normal.Z - p.Level;
		sprite.Rotation = p.Rotation;
		float u = Aged(p);
		sprite.Radius = RadiusOf(p, u);
		sprite.Opacity = OpacityOf(p, u);
		sprite.Tint = TintOf(p);
		sprite.Ship = p.Ship;
		sprite.Tile = p.Tile;
	}

	// Al cuadrado, para ordenarlas
	public float DistanceSquared(int i, float x, float y, float z)
	{
		ref readonly Puff p = ref _puffs[i];
		float dx = p.Position.X - x, dy = p.Position.Y - y, dz = p.Position.Z - z;
		return dx * dx + dy * dy + dz * dz;
	}

	public int ShipOf(int i) => _puffs[i].Ship;
	public int TileOf(int i) => _puffs[i].Tile;
	public Vector3 Position(int i) => _puffs[i].Position;
	public Vector3 Velocity(int i) => _puffs[i].Velocity;
	public Vector3 Normal(int i) => _puffs[i].Normal;
	public float Height(int i) => HeightOf(_puffs[i]);   // m sobre la pista
	public float Rotation(int i) => _puffs[i].Rotation;
	public bool Landed(int i) => _puffs[i].Landed;

	public float Radius(int i) => RadiusOf(_puffs[i], Aged(_puffs[i]));
	public float Opacity(int i) => OpacityOf(_puffs[i], Aged(_puffs[i]));
	// Cuánto la tiñe la llama de su boca, tal como están las dos en este frame
	public float Tint(int i) => TintOf(_puffs[i]);

	private static float RadiusOf(in Puff p, float u) =>
		p.Size * (1f + (FallGrowth + (GroundGrowth - FallGrowth) * p.Growth) * MathF.Pow(u, GrowthPower));

	private static float OpacityOf(in Puff p, float u)
	{
		float left = 1f - u;
		return p.Opacity * MathF.Min(1f, u * FadeInRate) * left * MathF.Sqrt(left);
	}

	private float TintOf(in Puff p)
	{
		int k = p.Ship * MaxMouths + p.Mouth;
		float power = _power[k];
		if (power <= 0f)
			return 0f;
		ref readonly Vector3 mouth = ref _mouth[k];
		ref readonly Vector3 down = ref _down[p.Ship];
		float x = p.Position.X - mouth.X, y = p.Position.Y - mouth.Y, z = p.Position.Z - mouth.Z;
		float along = MathF.Min(FlameReach, MathF.Max(0f, x * down.X + y * down.Y + z * down.Z));
		x -= down.X * along;
		y -= down.Y * along;
		z -= down.Z * along;
		return TintStrength * power / (1f + TintFalloff * (x * x + y * y + z * z));
	}

	// Un hueco para una bocanada nueva de esa nave, o −1
	private int Place(int ship)
	{
		if (Count < MaxPuffs)
		{
			_alive[ship]++;
			return Count++;
		}
		int victim = -1;
		float farthest = _distance[ship];
		for (int s = 0; s < _alive.Length; s++)
		{
			if (_alive[s] > 0 && _distance[s] > farthest)
			{
				victim = s;
				farthest = _distance[s];
			}
		}
		if (victim < 0)
		{
			if (ship != 0)
				return -1;
			victim = 0;   // todo lleno con las tuyas: se recicla la más gastada
		}
		int oldest = -1;
		float most = -1f;
		for (int i = 0; i < Count; i++)
		{
			if (_puffs[i].Ship != victim)
				continue;
			float u = Aged(_puffs[i]);
			if (u > most)
			{
				most = u;
				oldest = i;
			}
		}
		_alive[victim]--;
		_alive[ship]++;
		return oldest;
	}

	private void Spawn(ref Puff p, int ship, int mouth, LiftNozzle n, IdleProfile profile, in VaporShip source)
	{
		bool puffing = n.Puffing;
		ShipPose pose = source.Pose;
		(float sin, float cos) = MathF.SinCos(Range(0f, MathF.Tau));
		Vector3 local = n.Position + new Vector3(cos * n.SlotRadius, -BirthSpread * _random.NextSingle(), sin * n.SlotRadius);
		float speed = puffing ? profile.PuffSpeed * (FailedSpeed + (1f - FailedSpeed) * n.Output) : BackSpeed;
		FramePoint frame = source.Surface.Frame;

		p.Position = pose.Point(local);
		p.Velocity = source.Velocity * Inherit - pose.Up * (speed * Range(SpeedMin, SpeedMax))
			+ pose.Right * Range(-SideSpeed, SideSpeed) + pose.Back * Range(-SideSpeed, SideSpeed);
		p.Normal = frame.Normal;
		p.Level = Vector3.Dot(frame.Normal, frame.Position);
		p.S = frame.Distance;
		// El plano es el de debajo de la nave, a un par de metros de sus bocas: en el primer paso se mira el suyo
		p.Anchor = frame.PointAt(source.Surface.Lateral, 0f);
		p.Age = 0f;
		p.Life = (puffing ? PuffLife * MathF.Sqrt(profile.VaporSize) : BackLife) * Range(LifeMin, LifeMax);
		p.Size = (puffing ? PuffRadius : BackRadius) * profile.VaporSize * Range(RadiusMin, RadiusMax);
		p.Opacity = puffing ? PuffOpacity : BackOpacity;
		p.Rotation = Range(0f, MathF.Tau);
		p.Spin = _random.NextSingle() < 0.5f ? -Spin : Spin;
		p.Growth = 0f;
		p.Ship = (byte)ship;
		p.Mouth = (byte)mouth;
		p.Tile = (byte)Math.Min(Tiles - 1, (int)(_random.NextSingle() * Tiles));
		p.Landed = false;
		KeepAbove(ref p);
	}

	// Pega en la pista: lo que caía sale hacia un lado cualquiera
	private void Land(ref Puff p)
	{
		p.Landed = true;
		float vertical = Vector3.Dot(p.Velocity, p.Normal);
		float speed = MathF.Abs(vertical) * SpreadBase * Range(SpreadMin, SpreadMax);
		(float sin, float cos) = MathF.SinCos(Range(0f, MathF.Tau));
		// Dos ejes sobre la pista (nunca está vertical: Normal × Z no es 0)
		Vector3 a = Vector3.Normalize(Vector3.Cross(p.Normal, Vector3.UnitZ));
		Vector3 b = Vector3.Cross(p.Normal, a);
		p.Velocity += (a * cos + b * sin) * speed + p.Normal * (Range(BounceMin, BounceMax) - vertical);
	}

	private static void KeepAbove(ref Puff p)
	{
		float height = HeightOf(p);
		if (height < MinHeight)
			p.Position += p.Normal * (MinHeight - height);
	}

	// El plano de las que se han alejado de donde se miró, por turnos. Desde la s que ya tienen: sin buscar en todo el eje
	private void RefreshPlanes(float dt)
	{
		if (_frame == null || Count == 0)
			return;
		int left = (int)(RefreshPerStep * Math.Clamp(dt * 60f, 1f, 10f));
		if (_cursor >= Count)
			_cursor = 0;
		for (int step = 0; step < Count && left > 0; step++)
		{
			ref Puff p = ref _puffs[_cursor];
			float dx = p.Position.X - p.Anchor.X, dy = p.Position.Y - p.Anchor.Y, dz = p.Position.Z - p.Anchor.Z;
			if (dx * dx + dy * dy + dz * dz > RefreshDistance * RefreshDistance)
			{
				Refresh(ref p);
				left--;
			}
			if (++_cursor >= Count)
				_cursor = 0;
		}
	}

	private void Refresh(ref Puff p)
	{
		FramePoint f = _frame.At(p.S);
		f = _frame.At(p.S + Vector3.Dot(p.Position - f.Position, f.PlanTangent));
		float height = HeightOf(p);
		float vertical = Vector3.Dot(p.Velocity, p.Normal);
		p.Normal = f.Normal;
		p.Level = Vector3.Dot(f.Normal, f.Position);
		p.S = f.Distance;
		p.Anchor = p.Position;
		// La que ya va a ras de suelo sigue la pista en las crestas; la que cae, a lo suyo
		if (p.Landed)
		{
			p.Position += p.Normal * (height - HeightOf(p));
			p.Velocity += p.Normal * (vertical - Vector3.Dot(p.Velocity, p.Normal));
		}
		KeepAbove(ref p);
	}

	private void Remove(int i)
	{
		_alive[_puffs[i].Ship]--;
		_puffs[i] = _puffs[--Count];
	}

	private static float HeightOf(in Puff p) => Vector3.Dot(p.Position, p.Normal) - p.Level;

	private static float Aged(in Puff p) => Math.Clamp(p.Age / p.Life, 0f, 1f);

	private float Range(float min, float max) => min + (max - min) * _random.NextSingle();
}
