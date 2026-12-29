using System;

namespace Vectory.Ship;

// Lo que se nota dentro de la cabina del movimiento en marcha (spec docs/naves-8-movimiento.md, 4.2): una parte del cabeceo y
// del avance del casco, con topes para que no maree. La altura y el lateral van directos (BodyShare). Lógica pura.
public sealed class CockpitRide
{
	public const float BodyShare = 0.35f;                          // de la altura y el lateral del casco
	public const float MaxPitch = 3f * MathF.PI / 180f;            // rad
	public const float MaxBack = 0.12f;                            // m
	private const float PitchShare = 0.64f, BackShare = 0.32f;
	private const float PitchTime = 0.07f, BackTime = 0.05f;       // s

	// La cámara de la cabina 3D acompaña solo en parte: el resto se ve como movimiento del mundo
	private const float CabinPitch = 0.45f, CabinBack = 0.35f;
	private const float CabinDrop = 0.35f;                         // m por radián

	public float Pitch { get; private set; }   // rad, positivo hacia arriba
	public float Back { get; private set; }    // m

	public void Reset() => Pitch = Back = 0f;

	// amount: COCKPIT SHAKE × RideAmount
	public void Update(in RidePose pose, float amount, float dt)
	{
		if (dt <= 0f)
			return;
		float pitch = Math.Clamp(pose.Pitch * PitchShare, -MaxPitch, MaxPitch) * amount;
		float back = Math.Clamp(pose.Back * BackShare, -MaxBack, MaxBack) * amount;
		Pitch += (pitch - Pitch) * (1f - MathF.Exp(-dt / PitchTime));
		Back += (back - Back) * (1f - MathF.Exp(-dt / BackTime));
	}

	// La pose de la cámara de la cabina 3D con lo suyo sumado
	public CockpitCameraPose Apply(in CockpitCameraPose pose) => new(
		pose.Position with { Y = pose.Position.Y - CabinDrop * Pitch, Z = pose.Position.Z + CabinBack * Back },
		pose.Rotation with { X = pose.Rotation.X + CabinPitch * Pitch });
}
