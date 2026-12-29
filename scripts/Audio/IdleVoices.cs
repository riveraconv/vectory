using System;
using Vectory.Ship;

namespace Vectory.Audio;

// Volúmenes del sonido del idle (spec docs/naves-7-idle.md, 6.4; subgrupo «Idle» del Inspector): 1 = el de la maqueta; a 0
// no se calcula
public sealed class IdleSoundSettings
{
	public float Hum = 1f;     // zumbido de flotar
	public float Jet = 1f;     // thrusters, con su tirón
	public float Vapor = 1f;   // vapor: soplos y siseo de fondo
}

// Lo que el sonido necesita del idle de una nave en un frame: cuánto idle hay (K), cuánto sale de las bocas (Fx), la carga
// media de las bocas y, si acaba de soplar, con qué fuerza (0, nada)
public readonly record struct IdleSoundFrame(float K, float Fx, float Load, float Puff)
{
	// Fuerza de cada soplo, la de la maqueta
	public const float LoosePuff = 0.45f;
	public const float CorrectionPuff = 0.9f;
	public const float LiftPuff = 1f;
	public const float DropPuff = 0.8f;

	// Después de motion.Update y lift.Update. Las bocas que soplan a la vez dan un solo soplo
	public static IdleSoundFrame From(IdleMotion motion, LiftState lift)
	{
		float puff = 0f;
		if (lift.AnyPuffStarted)
		{
			VaporStyle style = motion.Profile.VaporStyle;
			puff = style == VaporStyle.Lift && motion.Lift ? LiftPuff
				: style == VaporStyle.Correction && motion.Correction != 0 ? CorrectionPuff
				: motion.Drop ? DropPuff
				: LoosePuff;
		}
		return new IdleSoundFrame(motion.K, lift.Count > 0 ? lift.Fx : 0f, lift.MeanLoad, puff);
	}
}

// El sonido del idle de una nave (spec docs/naves-7-idle.md, 6.1): zumbido de flotar, thrusters y vapor, una instancia por
// nave. Set deja lo de este frame (y dispara el soplo); Mix lo calcula, mono, en bloques de 128. En marcha, apagado del todo,
// no calcula nada. Sin basura. Lógica pura.
public sealed class IdleVoices
{
	private readonly double _sr;
	private readonly int _seed;
	private HoverHum _hum;
	private LiftJet _jet;
	private VaporPuff _vapor;
	private IdleSoundFrame _frame;
	private bool _vaporOn = true;

	public IdleVoices(double sampleRate, int seed, IdleProfile profile)
	{
		_sr = sampleRate;
		_seed = seed;
		SetProfile(profile);
	}

	public HoverHum Hum => _hum;
	public LiftJet Jet => _jet;
	public VaporPuff Vapor => _vapor;
	public bool Active => _hum.Active || _jet.Active || _vapor.Active;

	// Otra nave (F10): sus voces, en reposo
	public void SetProfile(IdleProfile profile)
	{
		profile ??= IdleProfile.Default;
		_hum = new HoverHum(_sr, profile.HumHz, profile.Sound);
		_jet = new LiftJet(_sr, _seed * 7919 + 1, profile.Sound);
		_vapor = new VaporPuff(_sr, _seed * 7919 + 2, profile.Sound);
		_frame = default;
	}

	// Recolocación o lejos: calla ya; lo continuo vuelve a entrar suave
	public void Reset()
	{
		_hum.Reset();
		_jet.Reset();
		_vapor.Reset();
	}

	// Una vez por frame. vapor: si suena el suyo, soplos y siseo (los rivales, solo los más cercanos)
	public void Set(in IdleSoundFrame frame, bool vapor = true)
	{
		_frame = frame;
		_vaporOn = vapor;
		if (frame.Puff <= 0f)
			return;
		_jet.Tug(frame.Puff * frame.Fx);
		if (vapor)
			_vapor.Puff(frame.Puff * frame.Fx);
	}

	// Escribe output[offset..offset+frames), o ceros callado; devuelve si ha sonado algo. fac: Doppler (1 en tu nave);
	// level: × todo (los rivales, a la mitad)
	public bool Mix(float[] output, int offset, int frames, IdleSoundSettings s, double fac = 1, double level = 1)
	{
		Array.Clear(output, offset, frames);
		double load = Math.Clamp((double)_frame.Load, 0, 1.3);
		bool any = false;
		for (int done = 0; done < frames;)
		{
			int n = Math.Min(EngineSynth.BlockSize, frames - done);
			any |= _hum.Add(output, offset + done, n, _frame.K, load, fac, s.Hum * level);
			any |= _jet.Add(output, offset + done, n, _frame.Fx, load, fac, s.Jet * level);
			any |= _vapor.Add(output, offset + done, n, _vaporOn ? _frame.Fx : 0, fac, s.Vapor * level);
			done += n;
		}
		return any;
	}
}
