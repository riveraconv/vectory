using Godot;

namespace Vectory.Audio;

// Sonido del motor de tu nave (spec docs/sonido-3-motores-naves.md; generador de docs/sonido-1b-motores-sinteticos.md,
// 6): un AudioStreamPlayer (no 3D) en el bus EnginePlayer, sin efectos, con un AudioStreamGenerator que rellena el
// EngineSynth a la frecuencia de mezcla del proyecto. La cabina la tiene en cuenta el propio sintetizador.
//
// Sin reglas: el Player le pasa cada paso la velocidad relativa, la punta, el gas, el boost y la cámara (SetSource); la
// receta del Inspector es el mismo objeto que rellena el Player. Aquí se empujan al generador todos los frames que
// quepan, en trozos fijos (sin basura por frame). Con el árbol en pausa no se procesa: el reproductor se pausa con él y
// el sintetizador no avanza; al volver, sigue donde estaba.
public partial class EngineSynthView : AudioStreamPlayer
{
	private static readonly StringName SnBus = "EnginePlayer";
	private const int Chunk = EngineSynth.BlockSize * 2;
	private const float BufferLength = 0.1f;   // s: el de serie (0,5 s) da demasiado retraso

	private readonly float[] _mono = new float[Chunk];
	private readonly Vector2[] _frames = new Vector2[Chunk];

	private EngineSynth _synth;
	private EngineRecipe _recipe;
	private ShipCore _core;
	private GasBrakeSettings _gasBrake;
	private int _seed;
	private AudioStreamGeneratorPlayback _playback;

	// El sintetizador, para las pruebas (null hasta _Ready)
	public EngineSynth Synth => _synth;

	// Antes de entrar en el árbol: la receta del Inspector y el núcleo de la nave
	public void Setup(EngineRecipe recipe, ShipCore core, int seed)
	{
		_recipe = recipe;
		_core = core;
		_seed = seed;
	}

	public void SetSource(float speedRatio, float topKmh, bool accelerate, bool boost, bool cockpit)
	{
		if (_synth == null)
			return;
		_synth.SpeedRatio = speedRatio;
		_synth.TopKmh = topKmh;
		_synth.Accelerate = accelerate;
		_synth.BoostActive = boost;
		_synth.Cockpit = cockpit;
	}

	// Otro núcleo (F10, panel de ajuste: otra nave en plena carrera)
	public void SetCore(ShipCore core)
	{
		_core = core;
		_synth?.SetCore(core);
	}

	// Ajustes de soltar gas y frenar (sonido-2, 8): el mismo objeto del Player, que lo rellena del Inspector
	public void SetGasBrake(GasBrakeSettings settings)
	{
		_gasBrake = settings;
		if (_synth != null)
			_synth.GasBrake = settings;
	}

	// Lo de este frame (sonido-2, 3.4; sonido-3, 6 y 7): golpes, soplido, válvula, golpe al retomar con su corte y su pop,
	// fuerza de frenada y latido magnético; entra en el sintetizador antes de rellenar el búfer. Con quietLift (el piloto de
	// depuración, F7, que suelta y pisa sin parar) no suenan los petardeos al soltar ni la válvula
	public void Feed(GasBrakeEvents events, GasKick kick, bool quietLift = false)
	{
		if (_synth == null)
			return;
		_synth.BrakeStrength = events.BrakeStrength;
		_synth.SetBeat(events.BeatPhase);
		if (events.HasPop && !quietLift)
			_synth.TriggerPop(events.Pop.Strength);
		if (events.HasBlow)
			_synth.TriggerBlow(events.BlowSpeed);
		if (events.HasValve && !quietLift)
			_synth.TriggerValve(events.BlowSpeed);
		if (kick.HasStart)
			_synth.StartKick(kick.StartIsBoost);
		if (kick.HasCut)
			_synth.CutKick();
		if (kick.HasPop)
			_synth.TriggerKickPop();
	}

	// Recolocación: gas, boost, bajón y frenada a 0 al momento
	public void ResetDrive()
	{
		_synth?.ResetDrive();
	}

	public override void _Ready()
	{
		Bus = SnBus;
		float rate = AudioServer.GetMixRate();
		_synth = new EngineSynth(rate, _seed, _core);
		if (_recipe != null)
			_synth.Recipe = _recipe;
		if (_gasBrake != null)
			_synth.GasBrake = _gasBrake;
		Stream = new AudioStreamGenerator { MixRate = rate, BufferLength = BufferLength };
	}

	public override void _Process(double delta)
	{
		// Arranca en el primer frame, no en _Ready: mientras se monta la escena el búfer se vaciaría sin rellenarse
		if (_playback == null)
		{
			Play();
			_playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
		}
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
