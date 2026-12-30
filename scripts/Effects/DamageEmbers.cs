using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Ship;

namespace Vectory.Effects;

// Ajustes de las brasas del nivel 2 (spec docs/efectos-4-humo-danos.md, 6); las del 3 son de SevereDamageFx.
// Velocidades en m/s, tiempos en s. Lógica pura: datos.
public sealed class DamageEmberSettings
{
	public float MediumRate = 3f;        // por segundo, en Smoke
	public float Lift = 0.1f;            // m sobre el foco al nacer
	public float LagFraction = 0.1f, LagMax = 9f;           // retraso: mín(9; 10 % de la velocidad)
	public float LagScaleMin = 0.6f, LagScaleMax = 1.4f;
	public float SideSpeed = 1.5f;       // ± a los lados
	public float UpMin = 1f, UpMax = 3f;
	public float Gravity = 2f;
	public float Sway = 2f, SwayFrequency = 5f;             // m/s² de vaivén lateral
	public float LifeMin = 0.5f, LifeMax = 1.0f;
	public float StreakTime = 0.04f;     // s de trazo
	public Vector3 Color = new(1f, 0.55f, 0.14f);
	public float FlickerFrequency = 40f;
	public int MaxEmbers = 400;
}

// Una brasa del humo de daños: posición, velocidad, edad, vida, fase del vaivén y del parpadeo, y su nave
public struct DamageEmber
{
	public int ShipId;
	public Vector3 Position;
	public Vector3 Velocity;
	public Vector3 SideAxis;
	public float Age;
	public float Life;
	public float Phase;
}

// Brasas del humo de daños de las naves en nivel 2 (6): un acumulador por nave, nacen en Smoke, gravedad suave y vaivén
// lateral; no rebotan ni chocan. Con el máximo lleno, las nuevas no salen. Lógica pura.
public sealed class DamageEmbers
{
	private readonly DamageEmberSettings _s;
	private readonly Random _random;
	private readonly List<DamageEmber> _embers;
	private readonly Dictionary<int, float> _accumulators = new();

	public DamageEmbers(DamageSmokeSettings settings, Random random)
	{
		_s = settings?.Embers ?? throw new ArgumentNullException(nameof(settings));
		_random = random ?? throw new ArgumentNullException(nameof(random));
		_embers = new List<DamageEmber>(Math.Max(0, _s.MaxEmbers));   // sin crecer en plena carrera
	}

	public int Count => _embers.Count;
	public DamageEmber this[int index] => _embers[index];

	public int Emit(int shipId, int level, in DamageSmokeFoci foci, in ShipPose pose, Vector3 velocity, float quality, float dt)
	{
		if (level != DamageSmoke.Level)
		{
			_accumulators.Remove(shipId);
			return 0;
		}
		if (dt <= 0f)
			return 0;
		_accumulators.TryGetValue(shipId, out float acc);
		acc += _s.MediumRate * quality * dt;
		var plan = new Vector3(velocity.X, 0f, velocity.Z);
		Vector3 back = plan.LengthSquared() > 0.01f ? -Vector3.Normalize(plan) : Vector3.UnitZ;
		var side = new Vector3(-back.Z, 0f, back.X);
		float lag = MathF.Min(_s.LagMax, _s.LagFraction * velocity.Length());
		int added = 0;
		while (acc >= 1f)
		{
			acc -= 1f;
			if (_embers.Count >= _s.MaxEmbers)
				continue;
			_embers.Add(new DamageEmber
			{
				ShipId = shipId,
				Position = pose.Point(foci.Smoke) + Vector3.UnitY * _s.Lift,
				Velocity = velocity + back * (lag * Range(_s.LagScaleMin, _s.LagScaleMax))
					+ side * Range(-_s.SideSpeed, _s.SideSpeed) + Vector3.UnitY * Range(_s.UpMin, _s.UpMax),
				SideAxis = side,
				Age = 0f,
				Life = Range(_s.LifeMin, _s.LifeMax),
				Phase = Range(0f, MathF.Tau)
			});
			added++;
		}
		_accumulators[shipId] = acc;
		return added;
	}

	// Con dt 0 (pausa) no cambia nada
	public void Update(float dt)
	{
		if (dt <= 0f)
			return;
		for (int i = _embers.Count - 1; i >= 0; i--)
		{
			DamageEmber e = _embers[i];
			e.Age += dt;
			if (e.Age >= e.Life)
			{
				int last = _embers.Count - 1;
				_embers[i] = _embers[last];
				_embers.RemoveAt(last);
				continue;
			}
			e.Velocity += (-Vector3.UnitY * _s.Gravity + e.SideAxis * (_s.Sway * MathF.Sin(_s.SwayFrequency * e.Age + e.Phase))) * dt;
			e.Position += e.Velocity * dt;
			_embers[i] = e;
		}
	}

	public void Clear()
	{
		_embers.Clear();
		_accumulators.Clear();
	}

	// Brillo de la cabeza del trazo: naranja × (1 − u) × parpadeo
	public Vector3 ColorOf(in DamageEmber e)
	{
		float u = Math.Clamp(e.Age / e.Life, 0f, 1f);
		return _s.Color * ((1f - u) * (0.7f + 0.3f * MathF.Sin(_s.FlickerFrequency * e.Age + e.Phase)));
	}

	// Cola del trazo: hacia atrás de la velocidad relativa a reference (tu nave), StreakTime segundos
	public Vector3 Tail(in DamageEmber e, Vector3 reference) => -(e.Velocity - reference) * _s.StreakTime;

	private float Range(float min, float max) => min + (max - min) * _random.NextSingle();
}
