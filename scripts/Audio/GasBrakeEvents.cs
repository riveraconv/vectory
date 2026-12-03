using System;

namespace Vectory.Audio;

// Qué pasa al soltar el gas (spec docs/sonido-2-gas-freno.md, 3.1): petardeo, soplido, los dos o nada. Bits: 1 = petardeo, 2 = soplido.
public enum LiftSound
{
	None = 0,
	Pops = 1,
	Blow = 2,
	Both = 3
}

// Qué suena al frenar (3.1): aire, magnético, los dos o nada. Bits: 1 = aire, 2 = magnético.
public enum BrakeSound
{
	None = 0,
	Air = 1,
	Magnetic = 2,
	Both = 3
}

// Ajustes de soltar gas y frenar (8): los del Inspector (bloque «Sintetizador» del Player). Los usan los eventos y el
// sintetizador. Datos puros, siempre el mismo objeto.
public sealed class GasBrakeSettings
{
	public LiftSound Lift = LiftSound.Both;
	public BrakeSound Brake = BrakeSound.Both;

	// Sintetizador (4)
	public bool RevDip = true;           // bajón de vueltas al soltar
	public float RevDipAmount = 0.06f;   // la frecuencia de los motores × (1 − esto · unl · u)
	public float LiftVolume = 1f;        // lv: petardeo y soplido (1 = 100 %)
	// El golpe del petardeo es el «pujj» de docs/sonido-3-motores-naves.md, 6.1 (PujjVoices), también en el pop del golpe al
	// retomar. Como en la maqueta (sonido-4, decisión del usuario: volúmenes de la maqueta y luego ajustar; antes, × 2,5 y × 0,6)
	public float PopVolume = 1f;         // × de amp
	public float PopPitch = 1f;          // × de las frecuencias del «puj» (inicio y final) y del «jj»
	public float BlowDecay = 0.4f;       // s: caída del soplido
	public float BlowGain = 0.4f;        // × del soplido (sonido-3, 6.2)
	public bool Valve = true;            // válvula de descarga al soltar (sonido-3, 6.3)
	public float ValveVolume = 1f;       // ov (1 = 100 %)
	public float BlowBandBase = 500f;    // Hz: banda del soplido, base + rango · bw
	public float BlowBandRange = 1800f;  // Hz
	public float BrakeVolume = 1f;       // bv: aire y magnético (1 = 100 %)
	public float AirGain = 0.7f;         // aerofreno: 0,7 · brS · u · bv (5.1)
	public float MagneticGain = 0.25f;   // voz magnética: 0,25 · brS · bv · (0,3 + 0,7·u) (5.2)

	// Eventos (3)
	public float LiftMinSpeed = 0.35f;   // s mínima para que soltar petardee o sople
	public float PopWindow = 0.6f;       // s: τ de la ventana del petardeo
	public float PopRate = 14f;          // golpes por s × ventana × (0,4 + 0,6·u)
	public float PopStrengthMin = 0.5f;  // a = mín + (1 − mín)·azar
	public float BrakeRise = 0.12f;      // s: suavizado de la fuerza de frenada al subir
	public float BrakeFall = 0.25f;      // s: …y al bajar
	public float BeatBase = 12f;         // latido magnético: base + extra·u vueltas por s
	public float BeatSpeed = 10f;

	// Golpe al retomar el gas (sonido-3, 7 y 11)
	public bool Kick = true;
	public float KickVolume = 1f;        // kv: el de la maqueta (sonido-4, decisión del usuario; antes 3)
	public float KickLow = 0.5f;         // tono del golpe respecto al núcleo
	public float KickRev = 0.55f;        // subida de tono del golpe
	public float KickDuration = 1.4f;    // s: d
	public float KickBoo = 7f;           // Hz: ritmo del boo-boo al empezar
	public float KickAccel = 7f;         // × del ritmo del boo-boo al llegar al pico
	public float KickFade = 0.6f;        // s: difuminado final
	public float KickGasThreshold = 0.05f;  // g por debajo del cual pisar da golpe…
	public float KickStopSpeed = 5f;        // …o km/h por debajo de los que cuenta como parado
	public float KickBoostMinSpeed = 60f;   // km/h: golpe del boost por encima de esto
	public float KickBoostDuration = 1.5f;  // × de la duración con el boost
	public float KickBoostPitch = 1.5f;     // × del tono con el boost
	// Golpe de sonido-4 (3): más fuerte (pico 5·kv, antes 3), desde el 40 % (antes 25 %), con subida de tono al final, eco
	// agudo y el núcleo 2 apartado mientras suena. KickPeak y KickFrom no van al Inspector: si suena fuerte, se baja kv
	public float KickPeak = 5f;             // pico: KickPeak · kv
	public float KickFrom = 0.4f;           // arranca en esta fracción del pico
	public float KickEnd = 0.2f;            // al final, el tono va a la nota del núcleo × (1 + esto)
	public float KickEcho = 0.5f;           // eco agudo: envío 0,9 · esto
	public float KickDuck = 1f;             // el núcleo 2 baja a 1 − esto mientras suena el golpe
}

// Un golpe del petardeo (3.2): fuerza a (0,5–1) y boca de la nave (índice). Sin el tono pf: el «pujj» de sonido-3 no lo usa
public readonly record struct LiftPop(float Strength, int Nozzle);

// Entradas de cada frame (3.1)
public struct GasBrakeInput
{
	public bool Gas;           // acelerar o boost activo
	public bool Brake;
	public float SpeedRatio;   // s: velocidad / punta base, sin limitar
	public int Nozzles;        // bocas de la nave (VECTOR, BLADE y HAMMER: 2)
	public bool Boost;         // boost activo (golpe al retomar, sonido-3, 7.1)
	public float SpeedKmh;     // velocidad de la nave, km/h (golpe al retomar)
}

// Eventos de soltar gas y frenar de una nave (spec docs/sonido-2-gas-freno.md, 3): lo único que decide cuándo hay golpe
// o soplido. Lo leen a la vez el sintetizador y la bola de fuego del petardeo (spec docs/sonido-2b-petardeo-bola-fuego.md). Se actualiza cada frame; con dt 0 (pausa) no
// cambia nada. Como mucho un golpe por frame (la probabilidad está limitada a 1). Lógica pura, sin basura.
public sealed class GasBrakeEvents
{
	private const float TsikLiftSpeed = 0.2f, TsikBrakeSpeed = 0.1f;   // s por encima de los que salta el tsik (sonido-4, 4.5)

	private bool _previousGas, _previousBrake;

	public float LiftWindow { get; private set; }   // liftWin
	public float BrakeStrength { get; private set; } // brS
	public float BeatPhase { get; private set; }     // mgT, en vueltas (0–1)

	// Lo que sale en este frame
	public bool HasPop { get; private set; }
	public LiftPop Pop { get; private set; }
	public bool HasBlow { get; private set; }
	public bool HasValve { get; private set; }     // válvula de descarga (sonido-3, 6.3): salta con el soplido
	public float BlowSpeed { get; private set; }     // bu = u al soltar (también la de la válvula)
	// Tsik de BLADE (sonido-4, 4.5): al soltar con s > 0,2 y al empezar a frenar con s > 0,1; qué nave lo tiene lo decide el
	// sintetizador
	public bool HasTsikLift { get; private set; }
	public bool HasTsikBrake { get; private set; }
	public float TsikSpeed { get; private set; }     // u al saltar

	public void Update(float dt, in GasBrakeInput input, GasBrakeSettings settings, SynthRandom rng)
	{
		HasPop = false;
		HasBlow = false;
		HasValve = false;
		HasTsikLift = false;
		HasTsikBrake = false;
		if (dt <= 0f)
			return;

		float s = input.SpeedRatio, u = Math.Clamp(s, 0f, 1f);
		bool pops = ((int)settings.Lift & 1) != 0, blow = ((int)settings.Lift & 2) != 0;

		// Soltar (3.2)
		if (_previousGas && !input.Gas && s > settings.LiftMinSpeed)
		{
			if (pops)
				LiftWindow = 1f;
			if (blow)
				HasBlow = true;
			if (settings.Valve)
				HasValve = true;
			BlowSpeed = u;
		}
		HasTsikLift = _previousGas && !input.Gas && s > TsikLiftSpeed;
		HasTsikBrake = input.Brake && !_previousBrake && s > TsikBrakeSpeed;
		_previousBrake = input.Brake;
		TsikSpeed = u;
		if (input.Gas)
			LiftWindow = 0f;
		_previousGas = input.Gas;
		LiftWindow *= MathF.Exp(-dt / settings.PopWindow);
		if (LiftWindow > 0.01f && pops && input.Nozzles > 0)
		{
			float chance = MathF.Min(1f, settings.PopRate * LiftWindow * (0.4f + 0.6f * u) * dt);
			if (rng.Next() < chance)
			{
				float a = settings.PopStrengthMin + (1f - settings.PopStrengthMin) * (float)rng.Next();
				int nozzle = Math.Min(input.Nozzles - 1, (int)(rng.Next() * input.Nozzles));
				Pop = new LiftPop(a, nozzle);
				HasPop = true;
			}
		}

		// Frenar (3.3)
		float bt = input.Brake && s > 0.02f ? 1f : 0f;
		float tau = bt > BrakeStrength ? settings.BrakeRise : settings.BrakeFall;
		BrakeStrength += (bt - BrakeStrength) * (1f - MathF.Exp(-dt / tau));
		float beat = BeatPhase + (settings.BeatBase + settings.BeatSpeed * u) * dt;
		BeatPhase = beat - MathF.Floor(beat);
	}

	// Recolocación (7): ventana del petardeo y frenada a 0 al momento, sin soplido ni golpe pendientes. Gas anterior
	// a falso: tras recolocar, soltar no petardea hasta haber vuelto a pisar.
	public void Reset()
	{
		LiftWindow = 0f;
		BrakeStrength = 0f;
		HasPop = false;
		HasBlow = false;
		HasValve = false;
		HasTsikLift = false;
		HasTsikBrake = false;
		_previousGas = false;
		_previousBrake = false;
	}
}
