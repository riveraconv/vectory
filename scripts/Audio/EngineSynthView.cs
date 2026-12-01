using Godot;

namespace Vectory.Audio;

// Sonido del motor de tu nave (spec docs/sonido-1b-motores-sinteticos.md, 6): un AudioStreamPlayer (no 3D) en el bus
// EnginePlayer, sin efectos, con un AudioStreamGenerator que rellena el EngineSynth a la frecuencia de mezcla del
// proyecto. Suena igual en las dos cámaras: la cabina la filtra el propio sintetizador.
//
// Sin reglas: el Player le pasa cada paso la velocidad relativa, el gas, el boost y la cámara (SetSource); la mezcla
// (capas y volúmenes del Inspector) llega de SynthMix y se copia cada frame. Aquí se empujan al generador todos los
// frames que quepan, en trozos fijos (sin basura por frame). Con el árbol en pausa no se procesa: el reproductor se
// pausa con él y el sintetizador no avanza; al volver, sigue donde estaba.
public partial class EngineSynthView : AudioStreamPlayer
{
	private static readonly StringName SnBus = "EnginePlayer";
	private const int Chunk = EngineSynth.BlockSize * 2;
	private const float BufferLength = 0.1f;   // s: el de serie (0,5 s) da demasiado retraso

	private readonly float[] _mono = new float[Chunk];
	private readonly Vector2[] _frames = new Vector2[Chunk];

	private EngineSynth _synth;
	private SynthMix _mix;
	private GasBrakeSettings _gasBrake;
	private FreeRevSettings _freeRev;
	private int _seed;
	private AudioStreamGeneratorPlayback _playback;

	// El sintetizador, para las pruebas (null hasta _Ready)
	public EngineSynth Synth => _synth;

	// Antes de entrar en el árbol
	public void Setup(SynthMix mix, int seed)
	{
		_mix = mix;
		_seed = seed;
	}

	public void SetSource(float speedRatio, bool accelerate, bool boost, bool cockpit)
	{
		if (_synth == null)
			return;
		_synth.SpeedRatio = speedRatio;
		_synth.Accelerate = accelerate;
		_synth.BoostActive = boost;
		_synth.Cockpit = cockpit;
	}

	// Ajustes de soltar gas y frenar (sonido-2, 8): el mismo objeto del Player, que lo rellena del Inspector
	public void SetGasBrake(GasBrakeSettings settings)
	{
		_gasBrake = settings;
		if (_synth != null)
			_synth.GasBrake = settings;
	}

	// Ajustes de revolucionar parado: el mismo objeto del Player, que lo rellena del Inspector
	public void SetFreeRev(FreeRevSettings settings)
	{
		_freeRev = settings;
		if (_synth != null)
			_synth.FreeRev = settings;
	}

	// Lo de este frame (sonido-2, 3.4): golpes, soplido, fuerza de frenada y latido magnético; entra en el sintetizador
	// antes de rellenar el búfer
	public void Feed(GasBrakeEvents events)
	{
		if (_synth == null)
			return;
		_synth.BrakeStrength = events.BrakeStrength;
		_synth.SetBeat(events.BeatPhase);
		if (events.HasPop)
			_synth.TriggerPop(events.Pop.Strength, events.Pop.Pitch);
		if (events.HasBlow)
			_synth.TriggerBlow(events.BlowSpeed);
	}

	// Recolocación: gas, boost, thruster y llamarada a 0 al momento
	public void ResetDrive()
	{
		_synth?.ResetDrive();
	}

	public override void _Ready()
	{
		Bus = SnBus;
		float rate = AudioServer.GetMixRate();
		_synth = new EngineSynth(rate, _seed);
		_mix ??= SynthMix.Default;
		_synth.ApplyMix(_mix);
		if (_gasBrake != null)
			_synth.GasBrake = _gasBrake;
		if (_freeRev != null)
			_synth.FreeRev = _freeRev;
		Stream =new AudioStreamGenerator { MixRate = rate, BufferLength = BufferLength };
	}

	public override void _Process(double delta)
	{
		// Arranca en el primer frame, no en _Ready: mientras se monta la escena el búfer se vaciaría sin rellenarse
		if (_playback == null)
		{
			Play();
			_playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
		}
		_synth.ApplyMix(_mix);
		Fill();
	}

	// Suelta ya la referencia al playback: si espera al recolector de .NET, al cerrar el juego queda como fuga
	public override void _ExitTree()
	{
		Stop();
		_playback?.Dispose();
		_playback = null;
	}

	// Rellena el búfer del generador con trozos enteros: lo que sobre (menos de un trozo) entra en el frame siguiente
	private void Fill()
	{
		if (_playback == null)
			return;
		int available = _playback.GetFramesAvailable();
		while (available >= Chunk)
		{
			_synth.Mix(_mono, Chunk);
			for (int i = 0; i < Chunk; i++)
				_frames[i] = new Vector2(_mono[i], _mono[i]);
			_playback.PushBuffer(_frames);
			available -= Chunk;
		}
	}
}
