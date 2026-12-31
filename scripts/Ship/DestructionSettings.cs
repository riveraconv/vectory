namespace Vectory.Ship;

// Valores de la destrucción de tu nave (spec docs/naves-13-destruccion.md, 2, 5 y 8), los mismos para todas las naves. Metros,
// segundos y radianes. Margin y la espera del aviso salen del Inspector de Main; Tumble, del Player (grupos «Destrucción»)
public struct DestructionSettings
{
	public const float DefaultMargin = 1f;
	public const float DefaultNoticeDelay = 1.2f;   // s desde que se para la chatarra hasta el aviso
	public const float DefaultTumble = 1f;
	public const float DefaultCameraKick = 1f;

	public float Margin;            // s en nivel 3 antes de que un golpe fuerte destruya la nave
	public float Tumble;            // vueltas y salto del golpe: 1 = los de la spec

	// Arranque (5.1). Lo que va de… a… crece con la velocidad de choque, de HardFrom a HardFull
	public float HardFrom;          // m/s
	public float HardFull;
	public float Jump;              // m/s hacia arriba…
	public float JumpHard;          // …y lo que se suma con el choque más fuerte
	public float WreckJump;         // ídem si el golpe era un siniestro
	public float FrontFrom;         // desde esta parte de frente, el golpe es de frente
	public float FrontBack;         // m/s hacia atrás
	public float FrontPitch;        // rad/s de morro
	public float TurnShare;         // parte del giro del golpe que queda
	public float Roll;              // rad/s hacia el lado contrario al golpe…
	public float RollHard;
	public float WreckRoll;
	public float SidePitch;         // …y de morro
	public float SidePitchHard;

	// Sólido rígido (5.2)
	public float Gravity;           // m/s²
	public float PitchInertia;      // m²
	public float YawInertia;
	public float RollInertia;
	public float Bounce;            // parte de la velocidad contra el suelo o el muro que devuelve…
	public float BounceFrom;        // …desde esta (m/s)
	public float FloorFriction;
	public float WallFriction;
	public float Drag;              // m/s² que pierde tocando el suelo
	public float Righting;          // rad/s² del par que la endereza…
	public float RightingFastShare; // …y la parte que queda a RightingFast m/s o más; entera a RightingSlow o menos
	public float RightingSlow;
	public float RightingFast;
	public float SpinDamping;       // 1/s, en el suelo…
	public float SlowSpinDamping;   // …y por debajo de SlowSpeed (m/s)
	public float SlowSpeed;
	public float AirSpinDamping;    // 1/s, en el aire
	public float MaxSpin;           // rad/s
	public float MaxRise;           // m/s hacia arriba…
	public float MaxRiseFrom;       // …desde este momento (s)
	public float RestSpeed;         // m/s…
	public float RestSpin;          // …y rad/s por debajo de los que se está parando…
	public float RestTime;          // …y s seguidos para darla por parada
	public float ForcedStop;        // s de caída desde los que se frena a la fuerza

	public static DestructionSettings Default => new()
	{
		Margin = DefaultMargin,
		Tumble = DefaultTumble,
		HardFrom = 90f / 3.6f,
		HardFull = 180f / 3.6f,
		Jump = 4.2f,
		JumpHard = 2.2f,
		WreckJump = 8.6f,
		FrontFrom = 0.5f,
		FrontBack = 7f,
		FrontPitch = 4.2f,
		TurnShare = 0.75f,
		Roll = 3.4f,
		RollHard = 1f,
		WreckRoll = 5.2f,
		SidePitch = 0.9f,
		SidePitchHard = 0.8f,
		Gravity = 14f,
		PitchInertia = 3.6f,
		YawInertia = 6.2f,
		RollInertia = 2.6f,
		Bounce = 0.22f,
		BounceFrom = 2.5f,
		FloorFriction = 0.6f,
		WallFriction = 0.3f,
		Drag = 11f,
		Righting = 15f,
		RightingFastShare = 0.2f,
		RightingSlow = 10f,
		RightingFast = 50f,
		SpinDamping = 0.9f,
		SlowSpinDamping = 3.2f,
		SlowSpeed = 9f,
		AirSpinDamping = 0.12f,
		MaxSpin = 10f,
		MaxRise = 7.5f,
		MaxRiseFrom = 0.3f,
		RestSpeed = 0.7f,
		RestSpin = 0.6f,
		RestTime = 0.5f,
		ForcedStop = 9f
	};
}
