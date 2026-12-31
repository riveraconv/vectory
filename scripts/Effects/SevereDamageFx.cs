using System;
using System.Numerics;
using Vectory.Ship;

namespace Vectory.Effects;

// Una nave en nivel 3 en un paso de física. Own: la tuya; ShowFire: se dibujan sus llamas (en cabina, las tuyas no); Pose: la
// nave que se ve; Velocity: en el mundo; Normal: la de la pista; EyeDistance: a la cámara; AxisDistance: sobre el eje (el
// suelo de sus chispas). Scrap: si está destruida, los focos de su casco roto, y Age, los segundos que lleva así
public readonly record struct SevereShip(int Id, bool Own, bool ShowFire, ShipPose Pose, DamageSmokeFoci Foci, Vector3 Velocity,
	Vector3 Normal, float EyeDistance, float AxisDistance, Vector3[] Scrap = null, float Age = 0f);

// Una lámina de fuego: su base, su eje hacia arriba, su ancho y su alto, su brillo y el tiempo y la semilla de su ruido
public readonly record struct SevereFlame(Vector3 Base, Vector3 Axis, float Width, float Height, float Intensity, float Time, float Seed);

// Una bocanada: Velocity, la heredada de la nave, que se frena con Drag; Rise, lo que sube aparte. TrackDistance, TrackUp y
// Height: la pista que tiene debajo (dónde, su normal y la altura sobre ella), para fundirse con el suelo
public struct SeverePuff
{
	public int Slot;
	public Vector3 Position;
	public Vector3 Velocity;
	public float Rise;
	public float TrackDistance;
	public Vector3 TrackUp;
	public float Height;
	public float NextLocate;   // edad de la próxima consulta
	public float Drag;
	public float Age;
	public float Life;
	public float StartRadius;
	public float MaxOpacity;
	public float Gray;
	public float Rotation;
	public float Spin;
	public float Phase;
}

// Una brasa: su sitio sale de dónde nació, su velocidad y su edad
public struct SevereEmber
{
	public Vector3 Origin;
	public Vector3 Velocity;
	public float Age;
	public float Life;
	public float Phase;
}

// Daño 3 de todas las naves (spec docs/naves-13-destruccion.md, 3): llamas, humo, brasas y chispazos de las que están en
// nivel 3, y lo que alumbra su fuego. Step, cada paso de física de cada nave que arde; Update, cada frame. Los movimientos van
// con su solución exacta: dan lo mismo a cualquier fps. Todo con sitio reservado al crearlo: con el máximo lleno, lo nuevo no
// sale, salvo el humo de una nave más importante (la tuya y, después, la más cercana a la cámara), que quita el de otra. Lógica pura: dibujan SevereDamageView y, el humo, CollisionEffects (en orden con el del nivel 2).
public sealed class SevereDamageFx
{
	public const int Level = 3;
	public const int MaxShips = 16;
	private const float ShipPhase = 1.37f;   // s de desfase entre naves
	private const float SheetSeed = 7.3f;
	private const float LocateTime = 0.08f;  // s entre consultas de la pista bajo cada bocanada

	private sealed class Fire
	{
		public bool Burning;
		public SevereShip Ship;
		public float Smoke, Embers;   // acumuladores: el número no depende de los fps
		public float NextSpark;
		public float Flash;           // luz del último chispazo, en unidades de CrashLights
	}

	private readonly SevereDamageSettings _s;
	private readonly Random _random;
	private readonly Fire[] _fires = new Fire[MaxShips];
	private readonly SeverePuff[] _puffs;
	private readonly SevereEmber[] _embers;
	private readonly int _maxSheets, _scrapSheets;
	private float _time;

	public SevereDamageFx(SevereDamageSettings settings, int maxPuffs, Random random)
	{
		_s = settings ?? throw new ArgumentNullException(nameof(settings));
		_random = random ?? throw new ArgumentNullException(nameof(random));
		_puffs = new SeverePuff[Math.Max(0, maxPuffs)];
		_embers = new SevereEmber[Math.Max(0, _s.MaxEmbers)];
		for (int i = 0; i < MaxShips; i++)
			_fires[i] = new Fire();
		for (int f = 0; f < _s.SheetsPerFocus.Length; f++)
			_maxSheets += _s.SheetsPerFocus[f];
		for (int f = 0; f < _s.ScrapSheets.Length; f++)
			_scrapSheets += _s.ScrapSheets[f];
	}

	public SevereDamageSettings Settings => _s;
	public bool Night { get; set; } = true;
	public ICrashGround Ground { get; set; }          // la pista bajo el humo; sin ella, no se funde con el suelo
	public int Ships { get; private set; }            // plazas ocupadas; cada nave conserva la suya
	public int SheetsPerShip => _maxSheets;
	public int MostSheets => Math.Max(_maxSheets, _scrapSheets);   // con la chatarra
	public int PuffCount { get; private set; }
	public int EmberCount { get; private set; }
	public ref readonly SeverePuff Puff(int i) => ref _puffs[i];
	public ref readonly SevereEmber Ember(int i) => ref _embers[i];

	public bool Burning(int slot) => _fires[slot].Burning;
	public ref readonly SevereShip Ship(int slot) => ref _fires[slot].Ship;
	public float Flash(int slot) => _fires[slot].Flash;

	// La plaza de una nave, o −1 si no ha ardido nunca
	public int SlotOf(int shipId)
	{
		for (int i = 0; i < Ships; i++)
			if (_fires[i].Ship.Id == shipId)
				return i;
		return -1;
	}

	// Una nave que no está en nivel 3: se apaga; lo que ya ha soltado sigue
	public void PutOut(int shipId)
	{
		int slot = SlotOf(shipId);
		if (slot >= 0)
			_fires[slot].Burning = false;
	}

	// Un paso de dt segundos de una nave en nivel 3. quality: PARTICLES; otherPuffs: las bocanadas de fuera de aquí que cuentan
	// para el mismo máximo; sparks: donde van sus chispas (null, sin ellas)
	public void Step(in SevereShip ship, float quality, int otherPuffs, SparkField sparks, float dt)
	{
		int slot = SlotOf(ship.Id);
		if (slot < 0)
		{
			if (Ships >= MaxShips)
				return;
			slot = Ships++;
		}
		Fire fire = _fires[slot];
		if (!fire.Burning)
		{
			fire.Burning = true;
			fire.Smoke = fire.Embers = 0f;
			fire.NextSpark = Range(_s.SparkPauseMin, _s.SparkPauseMax);
		}
		fire.Ship = ship;
		if (dt <= 0f)
			return;

		float share = quality * (ship.EyeDistance > _s.HalfDistance ? 0.5f : 1f);
		float speed = ship.Velocity.Length();
		if (ship.Scrap != null)
		{
			StepScrap(slot, ship, share, speed, otherPuffs, dt);
			return;
		}
		fire.Smoke += (speed > _s.MovingSpeed ? _s.MovingRate : _s.StillRate) * _s.Smoke * share * dt;
		for (; fire.Smoke >= 1f; fire.Smoke -= 1f)
			if (PuffPlace(slot, otherPuffs) is int at and >= 0)
				_puffs[at] = NewPuff(slot, ship, speed);

		if (ship.EyeDistance > _s.SmokeOnlyDistance || _s.Fire <= 0f)
			return;
		fire.Embers += _s.EmberRate * _s.Fire * share * dt;
		for (; fire.Embers >= 1f; fire.Embers -= 1f)
			if (EmberCount < _embers.Length)
				_embers[EmberCount++] = NewEmber(ship);

		fire.NextSpark -= dt;
		if (fire.NextSpark > 0f)
			return;
		fire.NextSpark += Range(_s.SparkPauseMin, _s.SparkPauseMax);
		fire.Flash = _s.SparkLight * CrashLights.Medium;
		if (sparks != null)
			EmitSparks(ship, SparkEmitter.Scaled(_random.Next(_s.SparksMin, _s.SparksMax + 1), share), sparks);
	}

	// La chatarra: su humo y sus brasas, sin chispazos
	private void StepScrap(int slot, in SevereShip ship, float share, float speed, int otherPuffs, float dt)
	{
		if (ship.EyeDistance > _s.ScrapHidden)
			return;
		Fire fire = _fires[slot];
		float grow = GrowOf(ship);
		fire.Smoke += (speed > _s.MovingSpeed ? _s.ScrapMovingRate : _s.ScrapStillRate) * _s.ScrapSmoke * grow * share * dt;
		for (; fire.Smoke >= 1f; fire.Smoke -= 1f)
			if (PuffPlace(slot, otherPuffs) is int at and >= 0)
				_puffs[at] = NewScrapPuff(slot, ship, speed);
		if (ship.EyeDistance > _s.SmokeOnlyDistance)
			return;
		fire.Embers += _s.ScrapEmberRate * _s.ScrapFire * grow * share * dt;
		for (; fire.Embers >= 1f; fire.Embers -= 1f)
			if (EmberCount < _embers.Length)
				_embers[EmberCount++] = NewEmber(ship);
	}

	// Dónde va una bocanada nueva de una nave: un sitio libre o, sin ellos, el de la más vieja de la nave menos importante, si lo es
	// menos que ella. Solo si una de las dos es chatarra: entre naves en nivel 3, sin sitio no sale. −1: no sale
	private int PuffPlace(int slot, int otherPuffs)
	{
		if (PuffCount < _puffs.Length && PuffCount + otherPuffs < _puffs.Length)
			return PuffCount++;
		int worst = slot;
		for (int i = 0; i < PuffCount; i++)
			if (_puffs[i].Slot != worst && (_fires[slot].Ship.Scrap != null || _fires[_puffs[i].Slot].Ship.Scrap != null)
				&& Before(worst, _puffs[i].Slot))
				worst = _puffs[i].Slot;
		if (worst == slot)
			return -1;
		int oldest = -1;
		for (int i = 0; i < PuffCount; i++)
			if (_puffs[i].Slot == worst && (oldest < 0 || _puffs[i].Age / _puffs[i].Life > _puffs[oldest].Age / _puffs[oldest].Life))
				oldest = i;
		return oldest;
	}

	// La nave de la plaza a va antes que la de la b: la tuya primero y, si no, la más cercana a la cámara
	private bool Before(int a, int b)
	{
		ref readonly SevereShip x = ref _fires[a].Ship, y = ref _fires[b].Ship;
		return x.Own != y.Own ? x.Own : x.EyeDistance < y.EyeDistance;
	}

	// Lo que ha crecido el fuego de la chatarra: de la mitad a 1 en unos 2 s
	public float GrowOf(in SevereShip ship) => Math.Clamp(_s.ScrapGrowFrom + _s.ScrapGrowRate * ship.Age, 0f, 1f);

	// Una luz corta más en una nave que arde (el arrastre de la chatarra), en unidades de CrashLights
	public void Lit(int shipId, float strength)
	{
		int slot = SlotOf(shipId);
		if (slot >= 0)
			_fires[slot].Flash = MathF.Max(_fires[slot].Flash, strength);
	}

	// Con dt 0 (pausa) no cambia nada
	public void Update(float dt)
	{
		if (!(dt > 0f))
			return;
		_time += dt;
		float flashKeep = MathF.Exp(-dt / CrashLights.FadeTime);
		for (int i = 0; i < Ships; i++)
			_fires[i].Flash = _fires[i].Flash > 0.02f ? _fires[i].Flash * flashKeep : 0f;

		float riseKeep = MathF.Exp(-_s.RiseRate * dt), risen = (1f - riseKeep) / _s.RiseRate;
		for (int i = PuffCount - 1; i >= 0; i--)
		{
			ref SeverePuff p = ref _puffs[i];
			float before = p.Age;
			Vector3 from = p.Position;
			p.Age += dt;
			if (p.Age >= p.Life)
			{
				p = _puffs[--PuffCount];
				continue;
			}
			float keep = MathF.Exp(-p.Drag * dt);
			p.Position += p.Velocity * ((1f - keep) / p.Drag);
			p.Velocity *= keep;
			p.Position.Y += _s.RiseTo * dt + (p.Rise - _s.RiseTo) * risen;
			p.Rise = _s.RiseTo + (p.Rise - _s.RiseTo) * riseKeep;
			float fx = _s.SwirlXFrequency, fz = _s.SwirlZFrequency, phaseZ = p.Phase * 1.7f;
			p.Position.X += _s.SwirlX / fx * (MathF.Cos(fx * before + p.Phase) - MathF.Cos(fx * p.Age + p.Phase));
			p.Position.Z += _s.SwirlZ / fz * (MathF.Sin(fz * p.Age + phaseZ) - MathF.Sin(fz * before + phaseZ));
			// Entre consultas, la altura sobre el último plano: consultar todas en cada frame es caro
			if (p.Age >= p.NextLocate)
				Locate(ref p);
			else
				p.Height += Vector3.Dot(p.Position - from, p.TrackUp);
		}
		for (int i = EmberCount - 1; i >= 0; i--)
		{
			_embers[i].Age += dt;
			if (_embers[i].Age >= _embers[i].Life)
				_embers[i] = _embers[--EmberCount];
		}
	}

	// ---------------------------------------------------------------
	// Humo y brasas: cómo se ve cada uno
	// ---------------------------------------------------------------

	public float Radius(in SeverePuff p) => p.StartRadius * (1f + _s.Growth * MathF.Pow(Math.Clamp(p.Age / p.Life, 0f, 1f), _s.GrowthPower));

	public float Opacity(in SeverePuff p) =>
		p.MaxOpacity * MathF.Min(1f, p.Age / _s.FadeIn) * MathF.Pow(1f - Math.Clamp(p.Age / p.Life, 0f, 1f), _s.FadePower);

	// Peso del naranja: se va en TintTime
	public float TintOf(in SeverePuff p)
	{
		float left = 1f - p.Age / _s.TintTime;
		return left > 0f ? _s.Tint * MathF.Min(_s.Fire, _s.TintFireMax) * MathF.Pow(left, _s.TintPower) : 0f;
	}

	// Cuánto se aparta de la pista el humo de una nave (0–1): solo el de la tuya y desde fuera, y más cuanto más corre
	public float ClearOf(int slot)
	{
		ref readonly SevereShip ship = ref _fires[slot].Ship;
		return ship.Own && ship.ShowFire ? MathF.Min(1f, ship.Velocity.Length() / _s.ClearSpeed) : 0f;
	}

	public static float RotationOf(in SeverePuff p) => p.Rotation + p.Spin * p.Age;

	public Vector3 PositionOf(in SevereEmber e)
	{
		float t = e.Age, fx = _s.EmberSwayXFrequency, fz = _s.EmberSwayZFrequency, px = e.Phase, pz = 2f * e.Phase;
		// Vaivén de aceleración seno en X y coseno en Z, integrado dos veces
		float x = _s.EmberSway * (t * MathF.Cos(px) / fx - (MathF.Sin(fx * t + px) - MathF.Sin(px)) / (fx * fx));
		float z = _s.EmberSway * (-t * MathF.Sin(pz) / fz + (MathF.Cos(pz) - MathF.Cos(fz * t + pz)) / (fz * fz));
		return e.Origin + e.Velocity * t + new Vector3(x, 0f, z);
	}

	public float BrightnessOf(in SevereEmber e) =>
		_s.EmberBrightness * (1f - Math.Clamp(e.Age / e.Life, 0f, 1f)) * (0.7f + 0.3f * MathF.Sin(_s.EmberFlickerFrequency * e.Age + e.Phase));

	// ---------------------------------------------------------------
	// Fuego de la nave de una plaza
	// ---------------------------------------------------------------

	// Hacia dónde apuntan las llamas: de pie con la nave parada y, cuanto más corre, más tumbadas contra la velocidad, hasta
	// casi horizontales. Solo cuenta la velocidad a lo largo de la pista: así el tope vale también al saltar
	public Vector3 FlameAxis(Vector3 normal, Vector3 velocity)
	{
		Vector3 along = velocity - normal * Vector3.Dot(velocity, normal);
		float speed = along.Length();
		if (speed < 1e-3f)
			return normal;
		float lean = _s.LeanMax * MathF.PI / 180f * (1f - MathF.Exp(-speed / _s.LeanSpeed));
		return normal * MathF.Cos(lean) - along * (MathF.Sin(lean) / speed);
	}

	// Las láminas de la nave en into (SheetsPerShip); devuelve cuántas
	public int Flames(int slot, Span<SevereFlame> into)
	{
		Fire fire = _fires[slot];
		if (!fire.Burning || FireOf(slot) <= 0f)
			return 0;
		ref readonly SevereShip ship = ref fire.Ship;
		bool scrap = ship.Scrap != null;
		if (scrap && ship.EyeDistance >= _s.ScrapHidden)
			return 0;
		float amount = FireOf(slot), size = scrap ? _s.ScrapSize + _s.ScrapSizeGrow * GrowOf(ship) : _s.FlameSize;
		int[] perFocus = scrap ? _s.ScrapSheets : _s.SheetsPerFocus;
		float[] focusSize = scrap ? _s.ScrapFocusSize : _s.FocusSize;
		ShipPose pose = ship.Pose;
		float t = TimeOf(slot), scale = MathF.Sqrt(amount);
		float fast = MathF.Min(1f, ship.Velocity.Length() / _s.FullSpeed);
		float shorten = 1f - _s.FlameShorten * fast, narrow = 1f - _s.FlameNarrow * fast;
		float intensity = (Night ? _s.NightIntensity : _s.DayIntensity) * MathF.Min(1f, amount * _s.FireHeadroom);
		intensity *= SeenOf(ship);
		Vector3 axis = FlameAxis(ship.Normal, ship.Velocity);
		Vector3 lift = ship.Normal * (_s.LeanLift * (1f - Vector3.Dot(axis, ship.Normal)));
		int k = 0;
		int foci = scrap ? Math.Min(perFocus.Length, ship.Scrap.Length) : perFocus.Length;
		for (int f = 0; f < foci; f++)
		{
			Vector3 at = (scrap ? pose.Point(ship.Scrap[f]) : pose.Point(FocusOf(ship.Foci, f) - Vector3.UnitY * SkinGapOf(ship.Foci, f))) + lift;
			int sheets = !scrap && f == 0 && ship.Foci.SingleFlame ? 1 : perFocus[f];
			for (int j = 0; j < sheets && k < into.Length; j++)
			{
				float z = size * focusSize[f] * (j == 0 ? 1f : _s.SecondSheetSize);
				float height = 1f - _s.FlameFlicker + _s.FlameFlicker * MathF.Sin(t * (9f + 3f * j) + 2f * f + j);
				Vector3 from = j == 0 ? at : at + (pose.Right * _s.SecondSheetSide + pose.Back * _s.SecondSheetBack) * z;
				into[k] = new SevereFlame(from, axis, _s.FlameWidth * z * narrow * scale, _s.FlameHeight * z * height * shorten * scale, intensity,
					t * (1f + 0.12f * j), SheetSeed * (slot * _maxSheets + k));
				k++;
			}
		}
		return k;
	}

	public Vector3 FireCenter(int slot)
	{
		ref readonly SevereShip ship = ref _fires[slot].Ship;
		if (ship.Scrap != null)
		{
			Vector3 sum = Vector3.Zero;
			for (int i = 0; i < ship.Scrap.Length; i++)
				sum += ship.Scrap[i];
			return ship.Pose.Point(sum / Math.Max(1, ship.Scrap.Length));
		}
		return ship.Pose.Point((ship.Foci.Smoke + ship.Foci.Smoke2 + ship.Foci.Smoke3) / 3f);
	}

	// Parpadeo de la luz: 0,78 ± 0,22
	public float Flicker(int slot)
	{
		float t = TimeOf(slot);
		return 0.78f + 0.13f * MathF.Sin(23f * t) + 0.09f * MathF.Sin(37f * t + 1f);
	}

	public Vector3 LightPosition(int slot) => FireCenter(slot) + _fires[slot].Ship.Normal * _s.LightLift;
	public float LightStrength(int slot) => _fires[slot].Burning ? Flicker(slot) * FireOf(slot) * GrowthAt(slot) * SeenOf(_fires[slot].Ship) * (Night ? 1f : _s.DayLight) : 0f;

	// Fire del Inspector, el de la nave o el de la chatarra, y lo que ha crecido (1 en la nave entera)
	private float FireOf(int slot) => _fires[slot].Ship.Scrap != null ? _s.ScrapFire : _s.Fire;
	private float GrowthAt(int slot) => _fires[slot].Ship.Scrap != null ? GrowOf(_fires[slot].Ship) : 1f;

	// La chatarra de un rival se va apagando de lejos; la nave entera, 1
	private float SeenOf(in SevereShip ship) => ship.Scrap == null ? 1f
		: Math.Clamp((_s.ScrapHidden - ship.EyeDistance) / (_s.ScrapHidden - _s.ScrapFade), 0f, 1f);

	// Lo que el fuego ilumina su humo, y desde dónde
	public float GlowStrength(int slot) => _fires[slot].Burning
		? (_fires[slot].Ship.Scrap != null ? _s.ScrapGlow : _s.Glow) * FireOf(slot) * GrowthAt(slot) * Flicker(slot) : 0f;
	public Vector3 GlowPosition(int slot) => FireCenter(slot) + _fires[slot].Ship.Normal * _s.GlowLift;

	// Aire caliente: el plano i sobre el fuego y cuánto desplaza a esa distancia de la cámara
	public Vector3 HeatPosition(int slot, int i)
	{
		ref readonly SevereShip ship = ref _fires[slot].Ship;
		return FireCenter(slot) + FlameAxis(ship.Normal, ship.Velocity) * (_s.HeatLift + _s.HeatStep * i);
	}

	public float HeatAt(int slot, float distance) =>
		_fires[slot].Burning && FireOf(slot) > 0f ? _s.HeatStrength * GrowthAt(slot) * Flicker(slot) / MathF.Max(_s.HeatNear, distance) : 0f;

	public float TimeOf(int slot) => _time + slot * ShipPhase;

	// Cuántos rivales que arden hay más cerca de la cámara que el de esta plaza
	public int NearerRivals(int slot)
	{
		float mine = _fires[slot].Ship.EyeDistance;
		int nearer = 0;
		for (int i = 0; i < Ships; i++)
		{
			Fire o = _fires[i];
			if (i != slot && o.Burning && !o.Ship.Own && (o.Ship.EyeDistance < mine || (o.Ship.EyeDistance == mine && i < slot)))
				nearer++;
		}
		return nearer;
	}

	// ---------------------------------------------------------------

	private static Vector3 FocusOf(in DamageSmokeFoci foci, int f) => f == 0 ? foci.Smoke : f == 1 ? foci.Smoke2 : foci.Smoke3;
	private static float SkinGapOf(in DamageSmokeFoci foci, int f) => f == 0 ? foci.SkinGaps.X : f == 1 ? foci.SkinGaps.Y : foci.SkinGaps.Z;
	private Vector3 AnyFocus(in SevereShip ship) => ship.Pose.Point(ship.Scrap != null ? ship.Scrap[_random.Next(ship.Scrap.Length)]
		: FocusOf(ship.Foci, _random.Next(3)));

	// La velocidad de la nave a lo largo de la pista (con su pendiente) y la de alejarse de ella o caer
	private static Vector3 Along(in SevereShip ship, out float away)
	{
		away = Vector3.Dot(ship.Velocity, ship.Normal);
		return ship.Velocity - ship.Normal * away;
	}

	private void Locate(ref SeverePuff p)
	{
		if (Ground == null)
			return;
		GroundPoint g = Ground.Locate(p.Position, p.TrackDistance);
		p.TrackDistance = g.Distance;
		p.TrackUp = g.Up;
		p.Height = g.Height;
		p.NextLocate = p.Age + LocateTime;
	}

	private SeverePuff NewPuff(int slot, in SevereShip ship, float speed)
	{
		bool moving = speed > _s.MovingSpeed;
		Vector3 along = Along(ship, out float away);
		float alongSpeed = along.Length();
		float lag = Math.Clamp(_s.LagFraction * alongSpeed, _s.LagMin, _s.LagMax);
		float radius = _s.PuffRadius + (moving ? _s.PuffRadiusSpeed * MathF.Min(1f, speed / _s.FullSpeed) : 0f);
		var puff = new SeverePuff
		{
			Slot = slot,
			Position = AnyFocus(ship) + new Vector3(Range(-_s.PuffJitter, _s.PuffJitter), _s.PuffLift, Range(-_s.PuffJitter, _s.PuffJitter)),
			// Casi parada, el retraso no la manda hacia atrás: suelta una parte. Del salto o la caída hereda poco, y al caer nunca
			// más de lo que sube sola: no se hunde en la pista
			Velocity = along * (1f - lag / MathF.Max(alongSpeed, _s.LagMax)) + ship.Normal * MathF.Max(_s.NormalShare * away, -_s.RiseTo)
				+ new Vector3(Range(-_s.PuffSideSpeed, _s.PuffSideSpeed), 0f, Range(-_s.PuffSideSpeed, _s.PuffSideSpeed)),
			Rise = Range(_s.RiseMin, _s.RiseMax),
			TrackDistance = ship.AxisDistance,
			TrackUp = ship.Normal,
			Height = float.MaxValue,
			Drag = _s.StillDrag + (_s.FastDrag - _s.StillDrag) * MathF.Min(1f, speed / _s.FastDragSpeed),
			Life = moving ? Range(_s.MovingLifeMin, _s.MovingLifeMax) : Range(_s.StillLifeMin, _s.StillLifeMax),
			StartRadius = radius * Range(_s.PuffRadiusMin, _s.PuffRadiusMax),
			MaxOpacity = moving ? _s.MovingOpacity : _s.StillOpacity,
			Gray = _s.Gray * Range(_s.GrayMin, _s.GrayMax),
			Rotation = Range(0f, MathF.Tau),
			Spin = _random.Next(2) == 0 ? _s.PuffSpin : -_s.PuffSpin,
			Phase = Range(0f, MathF.Tau)
		};
		Locate(ref puff);
		return puff;
	}

	// El humo de la chatarra: suelta casi la mitad de su velocidad al nacer y dura siempre lo mismo
	private SeverePuff NewScrapPuff(int slot, in SevereShip ship, float speed)
	{
		SeverePuff puff = NewPuff(slot, ship, 0f);
		Vector3 along = Along(ship, out float away);
		puff.Velocity = along * _s.ScrapInherit + ship.Normal * MathF.Max(_s.NormalShare * away, -_s.RiseTo)
			+ new Vector3(Range(-_s.PuffSideSpeed, _s.PuffSideSpeed), 0f, Range(-_s.PuffSideSpeed, _s.PuffSideSpeed));
		puff.MaxOpacity = speed > _s.MovingSpeed ? _s.ScrapMovingOpacity : _s.ScrapStillOpacity;
		puff.Gray = _s.ScrapGray * Range(_s.GrayMin, _s.GrayMax);
		return puff;
	}

	// Del salto o la caída de la nave, nada
	private SevereEmber NewEmber(in SevereShip ship) => new()
	{
		Origin = AnyFocus(ship) + new Vector3(Range(-_s.EmberJitter, _s.EmberJitter), _s.EmberLift, Range(-_s.EmberJitter, _s.EmberJitter)),
		Velocity = Along(ship, out _) * _s.EmberInherit + new Vector3(Range(-_s.EmberSideSpeed, _s.EmberSideSpeed),
			Range(_s.EmberRiseMin, _s.EmberRiseMax), Range(-_s.EmberSideSpeed, _s.EmberSideSpeed)),
		Life = Range(_s.EmberLifeMin, _s.EmberLifeMax),
		Phase = Range(0f, MathF.Tau)
	};

	// Un chispazo: chispas de efectos-1 desde un foco, hacia arriba y a los lados, a SparkSpeed como mucho respecto a la nave
	private void EmitSparks(in SevereShip ship, int count, SparkField sparks)
	{
		Vector3 from = AnyFocus(ship);
		for (int i = 0; i < count; i++)
		{
			Vector3 away = ship.Normal * Range(0.2f, 1.2f) + new Vector3(Range(-0.8f, 0.8f), 0f, Range(-0.8f, 0.8f));
			sparks.Add(new Spark
			{
				Position = from + new Vector3(Range(-0.1f, 0.1f), Range(-0.1f, 0.1f), Range(-0.1f, 0.1f)),
				Velocity = ship.Velocity + Vector3.Normalize(away) * Range(0.2f * _s.SparkSpeed, _s.SparkSpeed),
				Life = Range(_s.SparkLifeMin, _s.SparkLifeMax),
				Hint = ship.AxisDistance
			});
		}
	}

	private float Range(float min, float max) => min + (max - min) * _random.NextSingle();
}

// Quién lleva las luces de fuego (spec docs/naves-13-destruccion.md, 3.3): la 0, tu nave; las demás, los rivales en nivel 3 más
// cercanos. Un rival solo pierde la suya si otro sin luz está bastante más cerca (así, dos a la par no se la turnan), y la luz
// se apaga antes de pasar al otro, sin salto. Lógica pura.
public sealed class SevereFireLights
{
	public const int Count = 3;
	private const float Closer = 0.85f;     // de su distancia: el margen para quitársela
	private const float FadeTime = 0.12f;   // s
	private const float Off = 0.02f;

	private readonly int[] _slot = new int[Count];
	private readonly float[] _level = new float[Count];

	public SevereFireLights()
	{
		Array.Fill(_slot, -1);
	}

	public int SlotOf(int light) => _slot[light];       // −1: libre
	public float LevelOf(int light) => _level[light];   // 0–1: lo encendida que va

	public void Update(SevereDamageFx fx, float dt)
	{
		if (!(dt > 0f))
			return;
		float blend = 1f - MathF.Exp(-dt / FadeTime);
		for (int i = 0; i < Count; i++)
		{
			if (_slot[i] < 0)
				continue;
			bool keep = Wanted(fx, _slot[i]) || (fx.Burning(_slot[i]) && !Beaten(fx, _slot[i]));
			_level[i] += ((keep ? 1f : 0f) - _level[i]) * blend;
			if (!keep && _level[i] < Off)
			{
				_slot[i] = -1;
				_level[i] = 0f;
			}
		}
		for (int s = 0; s < fx.Ships; s++)
		{
			if (!Wanted(fx, s) || Array.IndexOf(_slot, s) >= 0)
				continue;
			bool own = fx.Ship(s).Own;
			for (int i = own ? 0 : 1; i < (own ? 1 : Count); i++)
			{
				if (_slot[i] >= 0)
					continue;
				_slot[i] = s;
				break;
			}
		}
	}

	// Un rival sin luz, claramente más cerca que el de esta plaza
	private bool Beaten(SevereDamageFx fx, int slot)
	{
		float limit = Closer * fx.Ship(slot).EyeDistance;
		for (int s = 0; s < fx.Ships; s++)
			if (fx.Burning(s) && !fx.Ship(s).Own && fx.Ship(s).EyeDistance < limit && Array.IndexOf(_slot, s) < 0)
				return true;
		return false;
	}

	private static bool Wanted(SevereDamageFx fx, int slot) =>
		fx.Burning(slot) && (fx.Ship(slot).Own || fx.NearerRivals(slot) < Count - 1);
}
