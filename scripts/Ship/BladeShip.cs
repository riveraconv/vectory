using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Ship;

// BLADE (ship_02): más punta, a cambio de giro y agarre (equilibrio en docs/naves-6-equilibrio.md). Lógica pura.
// Casco: 3D militar ASALTO, de designs/casco-3d-blade.html (spec docs/cascos-3d-2-blade.md); el wireframe Interceptor_E
// de designs/naves-geometria.js lo siguen usando el fantasma y el menú. Cabina: 3D militar, de designs/cabina-3d-blade.html (la BURBUJA 2D
// de designs/cabinas-hoja-martillo-def.js se quitó en la etapa 3 de docs/cabinas-3d-2-blade.md; el diseño sigue allí).
public static class BladeShip
{
	private const float ChaseFactor = 1.22f;   // 8,8 m de largo frente a los 7,2 de Vector

	// Cabina 3D (spec docs/cabinas-3d-2-blade.md, 4.5): FOV 70 y la vista 0,10 rad (5,7°) hacia abajo, como en el
	// prototipo. Ojo en coordenadas del casco, dentro de su cúpula, donde la punta del morro de la copia del casco cae donde
	// caía el morro de la cabina (spec docs/cabinas-3d-4-morros.md, 3.3): a 2,37 m de la pista. Antes, (0; 0,42; −1,2).
	private const float EyeY = 0.37f;
	private const float EyeZ = -0.45f;
	private const float CockpitFov = 70f;
	private const float EyePitchRadians = -0.10f;

	private static readonly ShipMultipliers Multipliers = new()
	{
		MaxSpeed = 1.04f,
		Acceleration = 0.94f,
		TurnRate = 0.90f,
		LateralGrip = 0.90f,
		BrakeDeceleration = 1.02f
	};

	private const float AccelCurve = 2f;   // exponente de AccelerationCurve: no es un multiplicador

	public static readonly ShipDefinition Definition = new(
		ShipCatalog.Ship02,
		Multipliers.Apply(VectorTuning.Values) with { AccelCurve = AccelCurve },
		VectorShip.Definition.Visual with
		{
			BuildHull = BuildHull,
			// Casco 3D ASALTO; su panorama es el de su cabina (mismo buildEnv)
			Hull3D = new ShipHull3DProfile(
				"res://assets/ships/hull_blade.glb",
				"res://assets/ships/hull_blade.manifest.json",
				"res://assets/cockpits/cockpit_blade_env.png",
				HullStyle.Military)
			{
				DestroyedModelPath = "res://assets/ships/hull_blade_wreck.glb",
				DestroyedManifestPath = "res://assets/ships/hull_blade_wreck.manifest.json"
			},
			Cockpit3D = new Cockpit3DProfile(
				"res://assets/cockpits/cockpit_blade.glb",
				"res://assets/cockpits/cockpit_blade.manifest.json",
				"res://assets/cockpits/cockpit_blade_env.png",
				Cockpit3DStyle.Military),
			Cockpit = new CockpitFraming(new Vector3(0f, EyeY, EyeZ), CockpitFov, EyePitchRadians * 180f / MathF.PI),
			ChaseFactor = ChaseFactor,
			Chase = VectorShip.Definition.Visual.Chase.Scaled(ChaseFactor),
			// El semiancho del casco 3D (halfWidth del manifiesto, al centímetro): las puntas traseras en flecha con su
			// bisel. El wireframe, que siguen usando el fantasma y el menú, llega a 1,6.
			CollisionHalfWidth = 1.61f,
			CollisionShape = HullShapes.Blade,
			// Final de las puntas traseras; borde: el filo del fuselaje (≈ 70 % en z 0,2, y ≈ 0,01) hasta el final de las
			// puntas; foco cerca de su final
			DriftContact = new DriftContactShape(3.6f, 0.2f, 0.7f, 3.6f, 1f, 0.01f, 3.4f, 0.99f),
			// Caja total del manifiesto del casco 3D sin la sonda, al centímetro
			CollisionFront = 5.2f,
			CollisionBack = 3.61f,
			// Lo más bajo de la caja del manifiesto del casco 3D
			BellyY = -0.234f,
			// Smoke sobre la góndola derecha; Smoke2 en la izquierda; Smoke3 sobre el ala derecha, al 70 % del semiancho, en
			// su mitad trasera, 5 cm sobre la piel
			SmokeFoci = new DamageSmokeFoci(new(0.6f, 0.35f, 2.4f), new(-0.6f, 0.35f, 2.4f), new(1.1f, 0.19f, 2f),
				new(0.13f, 0.13f, 0.05f)),
			// Bocas Exhaust_L/R; boca 0,80 × 0,28 y largo × 0,85 respecto a la de VECTOR (spec docs/cascos-3d-2-blade.md, 4.2)
			Thrusters = new ThrusterShape(new(0.60f, 0.08f, 3.30f), 0.67f, 0.35f, 0.85f, new RetroJetShape(0.42f, 0.15f, ThrusterColors.Retro), ThrusterColors.Standard),
			// Estela: Trail_R (Puntas traseras en flecha)
			TrailTip = new(1.6f, 0f, 3.6f),
			// Casi quieta, con microcorrecciones (spec docs/naves-7-idle.md, 3). Llama #7DFFB0, núcleo #EFFFF4
			Idle = new IdleProfile
			{
				Sway = IdleSway.Still,
				Corrections = true,
				LoadGain = 14f,
				VaporStyle = VaporStyle.Correction,
				VaporSize = 0.75f,
				Flame = new IdleFlameColors(new(0.490f, 1f, 0.690f), new(0.937f, 1f, 0.957f)),
				HumHz = 147f,
				Sound = new IdleSound
				{
					HumHarmonics = new[] { 1f, 0.2f, 0.35f, 0.05f, 0.12f },
					JetWeight = 0.85f,
					PuffHz = 3000f,
					PuffLevel = 1.5f,
					PuffTime = 0.2f
				}
			},
			// Seca y precisa en marcha: se clava en el ángulo (spec docs/naves-8-movimiento.md, 3.1)
			Ride = new RideProfile
			{
				BankScale = 0.92f, BankOmega = 15f, BankDamping = 0.74f,
				PitchOmega = 13f, PitchDamping = 0.75f, ThrottlePitch = 3.2f, BrakePitch = 5.2f,
				YawIn = 5f, SlideOut = 0.16f,
				Life = 0.5f, Suspension = 0.7f, BoostKick = 0.85f, Whip = 0.6f
			},
			Extremes = HullExtremes.Blade,
			RolledExtremes = HullExtremes.BladeRolled,
			NoseDistance = 5.2f,
			PhysicsBoxSize = new Vector3(3.2f, 0.62f, 8.8f),
			PhysicsBoxCenter = new Vector3(0f, 0.17f, -0.8f)
		},
		Multipliers);

	// Cuña plana y baja en forma de flecha, con dos toberas pequeñas
	private static IReadOnlyList<ShipLine> BuildHull()
	{
		var hull = new ShipHullBuilder();

		hull.Loft(new LoftSection[]
		{
			new(-3.0f, 0.45f, 0.16f, -0.08f, 0.03f),
			new(-1.0f, 0.9f, 0.26f, -0.12f, 0.04f),
			new(1.2f, 1.35f, 0.3f, -0.14f, 0.04f),
			new(2.8f, 1.55f, 0.28f, -0.14f, 0.04f)
		}, nose: new Vector3(0f, 0.02f, -5.2f));

		// Cubierta de la cabina
		hull.Loft(new LoftSection[]
		{
			new(-1.8f, 0.2f, 0.3f, 0.18f, 0.22f),
			new(-0.4f, 0.32f, 0.48f, 0.24f, 0.26f),
			new(0.8f, 0.26f, 0.4f, 0.28f, 0.28f)
		}, nose: new Vector3(0f, 0.18f, -2.6f), tail: new Vector3(0f, 0.29f, 1.6f));

		// Puntas traseras en flecha
		hull.Mirror(k => hull.Poly(
			new Vector3(k * 1.55f, 0.04f, 2.8f),
			new Vector3(k * 1.6f, 0f, 3.6f),
			new Vector3(k * 1.1f, 0.04f, 2.8f)));

		hull.Mirror(k => hull.Nozzle(k * 0.6f, 0.08f, 2.2f, 2.9f, 0.2f));

		return hull.Lines;
	}
}
