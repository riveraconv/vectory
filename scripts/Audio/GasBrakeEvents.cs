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
	// Golpe del petardeo: ruido de postquemador, no tono (decisión del usuario: con el seno de la spec sonaba a tambor).
	// Cuerpo de ruido grave saturado + chasquido agudo al empezar + chisporroteo mientras se apaga el cuerpo.
	public float PopDecay = 0.04f;       // s: caída del cuerpo
	public float PopBody = 1f;           // ruido grave en banda (centro: 2 × el tono del golpe)
	public float PopDrive = 2.5f;        // saturación del cuerpo
	public float PopCrack = 0.6f;        // chasquido agudo
	public float PopCrackDecay = 0.006f; // s
	public float PopCrackle = 0.003f;    // chisporroteo: probabilidad por muestra × cuerpo
	public float PopTone = 0f;           // el seno de la spec (0,8 = como antes)
	public float BlowDecay = 0.4f;       // s: caída del soplido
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
	public float PopPitchMin = 110f;     // Hz: pf = mín + rango·azar
	public float PopPitchRange = 150f;   // Hz
	public float BrakeRise = 0.12f;      // s: suavizado de la fuerza de frenada al subir
	public float BrakeFall = 0.25f;      // s: …y al bajar
	public float BeatBase = 12f;         // latido magnético: base + extra·u vueltas por s
	public float BeatSpeed = 10f;
}

// Un golpe del petardeo (3.2): fuerza a (0,5–1), tono pf (Hz) y boca de la nave (índice)
public readonly record struct LiftPop(float Strength, float Pitch, int Nozzle);

// Entradas de cada frame (3.1)
public struct GasBrakeInput
{
	public bool Gas;           // acelerar o boost activo
	public bool Brake;
	public float SpeedRatio;   // s: velocidad / punta base, sin limitar
	public int Nozzles;        // bocas de la nave (VECTOR, BLADE y HAMMER: 2)
}

// Eventos de soltar gas y frenar de una nave (spec docs/sonido-2-gas-freno.md, 3): lo único que decide cuándo hay golpe
// o soplido. Lo leen a la vez el sintetizador y la bola de fuego del petardeo (spec docs/sonido-2b-petardeo-bola-fuego.md). Se actualiza cada frame; con dt 0 (pausa) no
// cambia nada. Como mucho un golpe por frame (la probabilidad está limitada a 1). Lógica pura, sin basura.
public sealed class GasBrakeEvents
{
	private bool _previousGas;

	public float LiftWindow { get; private set; }   // liftWin
	public float BrakeStrength { get; private set; } // brS
	public float BeatPhase { get; private set; }     // mgT, en vueltas (0–1)

	// Lo que sale en este frame
	public bool HasPop { get; private set; }
	public LiftPop Pop { get; private set; }
	public bool HasBlow { get; private set; }
	public float BlowSpeed { get; private set; }     // bu = u al soltar

	public void Update(float dt, in GasBrakeInput input, GasBrakeSettings settings, SynthRandom rng)
	{
		HasPop = false;
		HasBlow = false;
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
			{
				HasBlow = true;
				BlowSpeed = u;
			}
		}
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
				float pf = settings.PopPitchMin + settings.PopPitchRange * (float)rng.Next();
				int nozzle = Math.Min(input.Nozzles - 1, (int)(rng.Next() * input.Nozzles));
				Pop = new LiftPop(a, pf, nozzle);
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
		_previousGas = false;
	}
}
