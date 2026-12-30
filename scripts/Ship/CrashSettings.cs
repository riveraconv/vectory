using System;

namespace Vectory.Ship;

// Valores de los choques (spec docs/naves-12-choques.md, 3, 4 y 8), los mismos para todas las naves. Velocidades en m/s,
// ángulos en radianes y fracciones de 0 a 1. SpinAmount, Weight y WallBounce salen del Inspector del Player (grupo «Choques»)
public struct CrashSettings
{
	public const float DefaultSpinAmount = 1f;
	public const float DefaultWeight = 1f;
	public const float DefaultWallBounce = 0.35f;

	public float SpinAmount;        // giro que deja un golpe: 1 = entero, 0 = sin él
	public float WallBounce;        // parte de los rebotes de MediumRestitution y StrongRestitution que queda contra el muro

	// Giro (3.1 y 3.3)
	public float Inertia;           // m²
	public float MediumCap;         // rad/s: tope de un medio…
	public float StrongCap;         // …y de un fuerte, a CapFromSpeed de choque…
	public float StrongCapFull;     // …y a CapFullSpeed
	public float CapFromSpeed;
	public float CapFullSpeed;
	public float Carry;             // parte del giro que ya llevaba que queda al recibir otro golpe
	public float Damping;           // 1/s: el giro se frena así…
	public float CounterDamping;    // …y así girando en contra

	// Rozamiento del golpe: solo cuenta para el giro (3.2)
	public float WallFriction;      // parte del impulso, contra el muro
	public float ShipFriction;      // entre naves, parte de la velocidad relativa por la tangente…
	public float ShipFrictionCap;   // …con este tope, en parte del impulso

	// Agarre lateral que queda (3.3)
	public float MediumGrip;
	public float StrongGrip;
	public float GripTime;          // s de 0 a 1
	public float ReverseThrottle;   // m/s² que pierde lo que va hacia atrás respecto al morro, con gas…
	public float ReverseCoast;      // …y sin él

	// Contra el muro (4.1)
	public float MediumLoss;        // fracción de velocidad que pierde un medio de lado
	public float StrongLoss;        // ídem un fuerte
	public float StraightenTime;    // s: constante de tiempo del enderezado al empezar un roce
	public float LooseGrip;         // con menos agarre que esto, la nave raspa…
	public float ScrapeLoss;        // …y pierde esto por segundo, dé donde dé el casco

	public static CrashSettings Default => new()
	{
		SpinAmount = DefaultSpinAmount,
		WallBounce = DefaultWallBounce,
		Inertia = 5.5f,
		MediumCap = 3.1f,
		StrongCap = 6.8f,
		StrongCapFull = 9.2f,
		CapFromSpeed = 90f / 3.6f,
		CapFullSpeed = 180f / 3.6f,
		Carry = 0.3f,
		Damping = 4.5f,
		CounterDamping = 8.5f,
		WallFriction = 0.22f,
		ShipFriction = 0.5f,
		ShipFrictionCap = 0.18f,
		MediumGrip = 0.3f,
		StrongGrip = 0.12f,
		GripTime = 1.1f,
		ReverseThrottle = 42f,
		ReverseCoast = 16f,
		MediumLoss = 0.12f,
		StrongLoss = 0.3f,
		StraightenTime = 0.1f,
		LooseGrip = 0.5f,
		ScrapeLoss = 30f / 3.6f
	};
}
