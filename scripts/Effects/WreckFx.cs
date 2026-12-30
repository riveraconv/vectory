using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;

namespace Vectory.Effects;

// Humo y chispas de un siniestro después del golpe (spec docs/naves-12-choques.md, 10.1)
public sealed class WreckFxSettings
{
	// En el aire, bocanadas que se quedan atrás
	public float TrailRate = 45f;            // por segundo
	public float TrailSpread = 1f;           // ±m alrededor de la nave…
	public float TrailSpreadUp = 0.5f;       // …y en alto
	public float TrailInherit = 0.5f;        // de la velocidad de la nave
	public float TrailRise = 1f;             // m/s
	public float TrailLife = 1.6f;           // s
	public float TrailStartRadius = 0.5f;
	public float TrailEndRadius = 2.4f;
	public SmokeStyle Trail = new() { DampHorizontal = 1.2f, DampVertical = 0.4f, Opacity = 0.3f, FadeIn = 0.1f };

	// Al caer, chispas bajo la panza
	public float FallTime = 0.45f;           // s
	public float FallRate = 900f;            // por segundo al tocar; baja a 0 en FallTime
	public float FallInherit = 0.8f;
	public float FallSpeedMin = 1.5f, FallSpeedMax = 5f;    // m/s, a cualquier lado y hacia arriba
	public float FallLifeMin = 0.35f, FallLifeMax = 0.85f;  // s
	public float FallLength = 1.5f;          // ±m a lo largo; a lo ancho, el semiancho de la nave
	public float FallHeight = 0.05f;         // m sobre la pista
}

// Lo que suelta cada nave en siniestro, a su ritmo sea cual sea el paso. Se mete en las chispas y el humo de los choques, con
// PARTICLES (quality: 0,25 / 0,5 / 1). Lógica pura.
public sealed class WreckFx
{
	private sealed class Ship
	{
		public float Puffs, Sparks;   // lo que falta para la siguiente
		public float Fall;            // s de chispas que quedan de la última caída
	}

	private readonly WreckFxSettings _s;
	private readonly Random _random;
	private readonly Dictionary<int, Ship> _ships = new();

	public WreckFx(WreckFxSettings settings, Random random)
	{
		_s = settings ?? throw new ArgumentNullException(nameof(settings));
		_random = random ?? throw new ArgumentNullException(nameof(random));
	}

	public void Clear() => _ships.Clear();

	// Un paso de física de una nave, con siniestro o sin él. position: la suya; halfWidth: su semiancho
	public void Step(int id, ShipPhysics physics, Vector3 position, float halfWidth, float quality, float dt, SparkField sparks, CrashSmoke smoke)
	{
		bool active = physics.Spin.Wreck.Active;
		if (!_ships.TryGetValue(id, out Ship ship))
		{
			if (!active)
				return;
			_ships[id] = ship = new Ship();
		}
		if (!(dt > 0f))
			return;
		Vector2 plan = physics.Dynamics.Velocity;
		if (!active)
			ship.Puffs = 0f;
		else if (physics.Vertical.Airborne)
			Trail(ship, position, new Vector3(plan.X, 0f, plan.Y), quality, dt, smoke);
		if (physics.Vertical.Crashed)
			ship.Fall = _s.FallTime;
		if (ship.Fall > 0f)
			Fall(ship, physics, plan, halfWidth, quality, dt, sparks);
	}

	private void Trail(Ship ship, Vector3 position, Vector3 velocity, float quality, float dt, CrashSmoke smoke)
	{
		ship.Puffs += _s.TrailRate * quality * dt;
		while (ship.Puffs >= 1f)
		{
			ship.Puffs -= 1f;
			smoke.Add(new SmokePuff
			{
				Position = position + new Vector3(Either(_s.TrailSpread), Either(_s.TrailSpreadUp), Either(_s.TrailSpread)),
				Velocity = velocity * _s.TrailInherit + new Vector3(0f, _s.TrailRise, 0f),
				Life = _s.TrailLife,
				StartRadius = _s.TrailStartRadius,
				EndRadius = _s.TrailEndRadius * Range(0.8f, 1.2f),
				Style = _s.Trail
			});
		}
	}

	private void Fall(Ship ship, ShipPhysics physics, Vector2 plan, float halfWidth, float quality, float dt, SparkField sparks)
	{
		// La media de este paso: el total es el mismo a cualquier fps
		float after = MathF.Max(0f, ship.Fall - dt);
		ship.Sparks += _s.FallRate * quality * (ship.Fall * ship.Fall - after * after) / (2f * _s.FallTime);
		ship.Fall = after;
		FramePoint frame = physics.Surface.Frame;
		Vector3 ground = frame.PointAt(physics.Surface.Lateral, _s.FallHeight);
		Vector2 f = physics.Dynamics.Forward, r = physics.Dynamics.Right;
		Vector3 velocity = new Vector3(plan.X, ShipVertical.SurfaceVerticalSpeed(frame.Normal, plan), plan.Y) * _s.FallInherit;
		while (ship.Sparks >= 1f)
		{
			ship.Sparks -= 1f;
			Vector2 at = f * Either(_s.FallLength) + r * Either(halfWidth);
			Vector3 away = frame.Right * Either(1f) + frame.Tangent * Either(1f) + frame.Normal * Range(0.2f, 1f);
			sparks.Add(new Spark
			{
				Position = ground + new Vector3(at.X, ShipVertical.SurfaceVerticalSpeed(frame.Normal, at), at.Y),
				Velocity = velocity + Vector3.Normalize(away) * Range(_s.FallSpeedMin, _s.FallSpeedMax),
				Life = Range(_s.FallLifeMin, _s.FallLifeMax),
				Hint = frame.Distance
			});
		}
	}

	private float Either(float size) => Range(-size, size);

	private float Range(float min, float max) => min + (max - min) * _random.NextSingle();
}
