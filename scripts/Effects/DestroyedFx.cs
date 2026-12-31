using System;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;

namespace Vectory.Effects;

// Efectos de una nave destruida (spec docs/naves-13-destruccion.md, 7; boomS y deadStep de designs/naves-destruccion.html).
// Metros, m/s y segundos; las cantidades, con PARTICLES en HIGH. El fuego y el humo de la chatarra están en SevereDamageSettings
public sealed class DestroyedFxSettings
{
	// Al romperse
	public int BreakSparks = 520;
	public float BreakSpeed = 17f, BreakUp = 0.3f;
	public int BreakPuffs = 20;
	public float BreakLight = 3.2f;
	public float BreakSpread = 1.5f, BreakSpreadUp = 0.6f;         // ±m
	public float BreakInherit = 0.72f, BreakSide = 4f, BreakRiseMin = 1f, BreakRiseMax = 4f;
	public float BreakRadiusMin = 0.6f, BreakRadiusMax = 1.2f;
	public float BreakLifeMin = 1f, BreakLifeMax = 2f;
	// Una de cada dos nace alumbrada por el fuego. Los colores, de Palette
	public SmokeStyle Smoke = new() { DampHorizontal = 0.75f, DampVertical = 0.4f, Opacity = 0.5f, FadeIn = 0.1f, HasColor = true };
	public SmokeStyle HotSmoke = new() { DampHorizontal = 0.75f, DampVertical = 0.4f, Opacity = 0.5f, FadeIn = 0.1f, HasColor = true, HotTime = 0.42f };

	// Cada golpe de la caída: de… a…, según su fuerza
	public int HitSparks = 60, HitSparksHard = 380;
	public float HitSpeed = 6f, HitSpeedHard = 16f;
	public float HitLight = 0.5f, HitLightHard = 1.8f;
	public int HitPuffs = 5, HitPuffsHard = 14;
	public float HitInherit = 0.6f;
	public float WallHitUp = 0.4f;                                  // contra el muro, algo hacia arriba
	public float DustSpread = 1f, DustLift = 0.2f;
	public float DustInherit = 0.4f, DustSide = 2.5f, DustRiseMin = 0.5f, DustRiseMax = 2.1f;
	public float DustRadiusMin = 0.5f, DustRadiusMax = 1f, DustLifeMin = 1.3f, DustLifeMax = 2.3f;
	public SmokeStyle Dust = new() { DampHorizontal = 0.75f, DampVertical = 0.4f, Opacity = 0.34f, FadeIn = 0.1f, HasColor = true };

	// Arrastre
	public float DragFrom = 1.5f;                                   // m/s
	public float DragSparks = 60f, DragSparksSpeed = 17f, DragSparksMax = 1100f;   // por segundo: base, por cada m/s, y tope
	public float DragPower = 2.4f, DragPowerSpeed = 0.055f;
	public float DragInherit = 0.64f;
	public float DragLight = 0.09f;

	public float GrowthOf = 2f;                                     // las bocanadas crecen esto × su radio al acabar
	public float SparkLifeMin = 0.25f, SparkLifeMax = 0.8f;
	// Luz: junto al muro, la parte de CrashLights.WallShare, para no quemar la barrera; entera desde LightFull m
	public float LightNear = 3f, LightFull = 9f, BreakWallShare = 0.2f;

	// Un rival (17.5): a más de HalfDistance de la cámara suelta la mitad y a más de FarDistance, solo humo. Y no llena el sitio de
	// los topes comunes: ese hueco queda para tu nave
	public float HalfDistance = 80f, FarDistance = 200f;
	public float SpareSparks = 0.3f, SparePuffs = 0.25f;            // de cada tope

	public static DestroyedFxSettings Default => new();
}

// Lo que suelta una nave al romperse, en cada golpe de la caída y al arrastrarse. Sale de lo que anota DestroyedBody en sus pasos
// fijos, así que no depende de los fps. Se mete en las chispas, destellos, humo y luces de los choques. Una por nave. Lógica pura.
public sealed class DestroyedFx
{
	private readonly DestroyedFxSettings _s;
	private readonly Random _random;
	private float _sparks;        // acumulador del arrastre
	private bool _broken;
	private float _quality, _sparkQuality;   // de este paso: PARTICLES, por la distancia si es un rival
	private bool _far, _own;
	private int _spareSparks, _sparePuffs;

	public DestroyedFx(DestroyedFxSettings settings, Random random)
	{
		_s = settings ?? throw new ArgumentNullException(nameof(settings));
		_random = random ?? throw new ArgumentNullException(nameof(random));
	}

	public DestroyedFxSettings Settings => _s;

	// Luz del arrastre de este paso, en unidades de CrashLights: la lleva el fuego de la chatarra
	public float DragLight { get; private set; }

	// Chispas soltadas desde el principio, entren o no
	public int SparksOut { get; private set; }
	public int PuffsOut { get; private set; }

	// Un paso de física de la nave destruida, después de DestroyedBody.Step. La primera vez, además, se rompe. lightAmount:
	// CrashLight del Inspector. own: tu nave; eyeDistance, m a la cámara, solo cuenta en un rival
	public void Step(DestroyedBody body, float barrierOffset, CollisionFx fx, CrashLights lights, float lightAmount, bool own = true,
		float eyeDistance = 0f)
	{
		DragLight = 0f;
		if (body == null || !body.Active)
			return;
		_far = !own && eyeDistance > _s.FarDistance;
		_quality = own || eyeDistance <= _s.HalfDistance ? fx.Quality : fx.Quality * 0.5f;
		_sparkQuality = _far ? 0f : _quality;
		_own = own;
		_spareSparks = own ? 0 : (int)(_s.SpareSparks * fx.Sparks.Capacity);
		_sparePuffs = own ? 0 : (int)(_s.SparePuffs * fx.Smoke.Capacity);
		if (!_broken)
		{
			_broken = true;
			Break(body, barrierOffset, fx, lights, lightAmount);
		}
		for (int i = 0; i < body.HitCount; i++)
			Hit(body, body.Hit(i), barrierOffset, fx, lights, lightAmount);
		for (int i = 0; i < body.ContactCount; i++)
			Drag(body.Contact(i), fx);
	}

	public static int DragRate(float speed, DestroyedFxSettings s) =>
		speed > s.DragFrom ? (int)MathF.Min(s.DragSparksMax, s.DragSparks + s.DragSparksSpeed * speed) : 0;

	private void Break(DestroyedBody body, float barrierOffset, CollisionFx fx, CrashLights lights, float lightAmount)
	{
		Vector3 at = body.Position, up = body.Ground.Normal, v = body.Velocity;
		var e = new CrashEvent(CrashKind.Ships, ImpactLevel.Strong, Contact.GrazeKind.None, true, 0, at, body.Ground.Right, up,
			-body.Ground.Along, v * 0.8f, body.Ground.Distance, false, true);
		if (!_far)
		{
			fx.Flashes.Add(e, ImpactLevel.Strong, 1f, true);
			lights.Add(at + up * CrashLights.Distance, _s.BreakLight * lightAmount * BreakShare(body, at, barrierOffset), _own);
		}
		Sparks(at, up * _s.BreakUp, v * 0.64f, SparkEmitter.Scaled(_s.BreakSparks, _sparkQuality), _s.BreakSpeed, body.Ground.Distance, fx.Sparks);
		int puffs = SparkEmitter.Scaled(_s.BreakPuffs, _quality);
		for (int i = 0; i < puffs; i++)
		{
			float radius = Range(_s.BreakRadiusMin, _s.BreakRadiusMax);
			Puff(fx.Smoke, new SmokePuff
			{
				Position = at + new Vector3(Either(_s.BreakSpread), Either(_s.BreakSpreadUp), Either(_s.BreakSpread)),
				Velocity = new Vector3(v.X * _s.BreakInherit + Either(_s.BreakSide), Range(_s.BreakRiseMin, _s.BreakRiseMax),
					v.Z * _s.BreakInherit + Either(_s.BreakSide)),
				Life = Range(_s.BreakLifeMin, _s.BreakLifeMax),
				StartRadius = radius,
				EndRadius = radius * (1f + _s.GrowthOf),
				Style = i % 2 == 0 ? _s.Smoke : _s.HotSmoke
			});
		}
	}

	private void Hit(DestroyedBody body, in DestroyedHit hit, float barrierOffset, CollisionFx fx, CrashLights lights, float lightAmount)
	{
		float a = hit.Strength;
		Vector3 up = body.Ground.Normal, normal = hit.Wall ? hit.Normal + up * _s.WallHitUp : hit.Normal;
		Vector3 at = hit.Point + hit.Normal * 0.08f;
		int count = (int)MathF.Round(_s.HitSparks + (_s.HitSparksHard - _s.HitSparks) * a);
		Sparks(at, normal, hit.Velocity * _s.HitInherit, SparkEmitter.Scaled(count, _sparkQuality), _s.HitSpeed + (_s.HitSpeedHard - _s.HitSpeed) * a,
			hit.Distance, fx.Sparks);
		if (!_far)
			lights.Add(at + hit.Normal * CrashLights.Distance,
				(_s.HitLight + (_s.HitLightHard - _s.HitLight) * a) * lightAmount * (hit.Wall ? CrashLights.WallShare : WallShare(body, at, barrierOffset)), _own);
		int puffs = SparkEmitter.Scaled((int)MathF.Round(_s.HitPuffs + (_s.HitPuffsHard - _s.HitPuffs) * a), _quality);
		for (int i = 0; i < puffs; i++)
		{
			float radius = Range(_s.DustRadiusMin, _s.DustRadiusMax);
			Puff(fx.Smoke, new SmokePuff
			{
				Position = at + new Vector3(Either(_s.DustSpread), _s.DustLift, Either(_s.DustSpread)),
				Velocity = new Vector3(hit.Velocity.X * _s.DustInherit + Either(_s.DustSide), Range(_s.DustRiseMin, _s.DustRiseMax),
					hit.Velocity.Z * _s.DustInherit + Either(_s.DustSide)),
				Life = Range(_s.DustLifeMin, _s.DustLifeMax),
				StartRadius = radius,
				EndRadius = radius * (1f + _s.GrowthOf),
				Style = _s.Dust
			});
		}
	}

	// Lo de un paso fijo de la caída
	private void Drag(in DestroyedContact c, CollisionFx fx)
	{
		if (!c.Touching || _far)
			return;
		float speed = c.Velocity.Length();
		int rate = DragRate(speed, _s);
		if (rate <= 0)
			return;
		DragLight = _s.DragLight;
		_sparks += rate * _sparkQuality * DestroyedBody.StepTime;
		int count = (int)_sparks;
		_sparks -= count;
		Sparks(c.Point + c.Normal * 0.05f, c.Normal, c.Velocity * _s.DragInherit, count, _s.DragPower + _s.DragPowerSpeed * speed, c.Distance, fx.Sparks);
	}

	private float WallShare(DestroyedBody body, Vector3 at, float barrierOffset) =>
		CrashLights.WallShare + (1f - CrashLights.WallShare) * Away(body, at, barrierOffset);

	// Junto al muro, el golpe que la ha roto ya lleva su luz: las dos enteras quemarían la barrera
	private float BreakShare(DestroyedBody body, Vector3 at, float barrierOffset) =>
		_s.BreakWallShare + (1f - _s.BreakWallShare) * Away(body, at, barrierOffset);

	// 0 junto a la barrera, 1 lejos de ella
	private float Away(DestroyedBody body, Vector3 at, float barrierOffset) => RideMotion.SmoothStep(_s.LightNear, _s.LightFull,
		barrierOffset - MathF.Abs(body.Ground.Lateral + Vector3.Dot(at - body.Ground.Origin, body.Ground.Right)));

	// Un abanico hacia normal, con power de velocidad típica (sparks de la maqueta)
	private void Sparks(Vector3 at, Vector3 normal, Vector3 velocity, int count, float power, float distance, SparkField field)
	{
		SparksOut += count;
		for (int i = 0; i < count && field.Count < field.Capacity - _spareSparks; i++)
			field.Add(new Spark
			{
				Position = at + new Vector3(Either(0.1f), Either(0.15f), Either(0.1f)),
				Velocity = velocity + normal * (power * Range(0.3f, 1.3f)) + new Vector3(Either(0.65f), Range(0f, 0.9f), Either(0.65f)) * power,
				Life = Range(_s.SparkLifeMin, _s.SparkLifeMax),
				Hint = distance
			});
	}

	private void Puff(CrashSmoke smoke, in SmokePuff puff)
	{
		PuffsOut++;
		if (smoke.Count < smoke.Capacity - _sparePuffs)
			smoke.Add(puff);
	}

	private float Either(float size) => Range(-size, size);

	private float Range(float min, float max) => min + (max - min) * _random.NextSingle();
}
