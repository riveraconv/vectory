using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Sintetizador del motor de tu nave (spec docs/sonido-3-motores-naves.md; maqueta designs/sonido-motores-naves.html):
// el núcleo «soplo» de la nave (4), con su tono casi fijo, su bamboleo antigravedad y su difuminado en punta, y las capas
// de encima (5, EngineLayers: rugido, empuje, aire, boost, turbina y propulsor). Al soltar el gas, bajón de vueltas,
// petardeo «pujj», soplido y válvula de descarga (6); al retomarlo, el golpe (7, KickVoice); al frenar, aerofreno y freno
// magnético (spec docs/sonido-2-gas-freno.md, 5). Al acabar el boost, su cola (spec docs/sonido-6-cola-boost.md, BoostTail,
// TriggerBoostTail). Al aterrizar, su búfer (spec docs/sonido-7-aterrizaje.md, LandingVoice, PlayLanding), y al chocar, el
// del golpe (spec docs/sonido-8-choques.md, una voz para la barrera y otra para naves, PlayHit) y el roce continuo
// (ScrapeVoice, Scraping), en la
// mezcla de fuera de la nave, que en cabina pasa por su filtro (CabinFilter). Encima, el núcleo 2 antigravedad (spec docs/sonido-4-nucleo2-firma.md,
// 2, AntiGravCore), que oscila y baja de vueltas al soltar y al frenar, y la firma de la nave (4, ShipSignature). Los golpes, el
// soplido, la válvula, el golpe, el tsik, la fuerza de frenada y el latido no los decide aquí: llegan de GasBrakeEvents y
// GasKick cada frame (TriggerPop, TriggerBlow, TriggerValve, StartKick, CutKick, TriggerKickPop, TriggerTsik,
// BrakeStrength, SetBeat). Sin filtros de cabina generales (8): en las capas, la cabina solo cambia lo
// que dice cada una (núcleo, empuje, aire y propulsor); lo de fuera de la nave (sonido-7: aterrizaje, petardeo, válvula, golpe,
// firma, cola, soplido, aerofreno y magnético) pasa en cabina por CabinFilter; el núcleo, las capas y el núcleo 2, no. Trabaja en bloques de 128 muestras: al empezar cada uno calcula suavizados, tono,
// filtros y ganancias, y dentro va muestra a muestra. Un canal (EngineSynthView usa dos), salida m·master sin saturar. No sabe nada de Godot: se
// prueba con un array. Sin basura por bloque.
public sealed class EngineSynth
{
	public const int BlockSize = 128;
	public const double TunnelTau = 0.04;      // s: suavizado de u (sonido-9, 3.2); también el de los rivales
	public const double TunnelSnap = 1e-4;
	private const double CoreFilterQ = 1.07;   // 0,6 dB de Web Audio

	private readonly double _sr;
	private readonly SynthRandom _rng;
	private readonly int _seed;
	private BlowCore _core;
	private readonly Biquad _coreLP = new();
	private readonly EngineLayers _layers;
	private bool _previousBoost;

	private readonly Biquad _bwBP = new(), _abrBP = new(), _abrLP = new();
	private readonly PujjVoices _pujj;
	private readonly ValveVoices _valves;
	private readonly KickVoice _kick;
	private readonly AntiGravCore _antiGrav;
	private readonly ShipSignature _signature;
	private readonly BoostTail _tail;
	private readonly LandingVoice _landing;
	private readonly LandingVoice _hitBarrier, _hitShips;   // golpes de choque (sonido-8): un búfer, como el aterrizaje
	private readonly ScrapeVoice _scrape;                   // roce continuo (sonido-8, 4), bloque a bloque
	private readonly float[] _scrapeBlock = new float[BlockSize];
	private readonly CabinFilter _cabin;
	private readonly LandingVoice _mouth;                   // golpe de aire en la boca de un túnel (sonido-9, 5)
	private readonly LowShelf _tunnelShelf;                 // graves del túnel (sonido-9, 4.1)
	private readonly CabinFilter _tunnelCabin;              // el eco del túnel oído desde cabina (sonido-9, 4.3)
	private double _tunnelU;

	private double _br, _fl;
	private double _amPh, _pmPh;
	private double _bwU, _rateTarget;
	private double _mgPh;

	// Entradas (3.2)
	public float SpeedRatio;   // velocidad / punta base, sin limitar por arriba
	public float TopKmh = (float)EngineRecipe.ReferenceTopKmh;   // VMAX: punta base de la nave, km/h
	public bool Accelerate;
	public bool BoostActive;
	public bool Cockpit;
	public float BrakeStrength;   // brS, de GasBrakeEvents (sonido-2, 3.3): aquí no se calcula
	public bool Brake;            // freno pisado, sin suavizar (sonido-4, 1.3)
	// Túnel (sonido-9): u de dentro (0…1, sin suavizar: aquí se suaviza con τ 0,04), el envío al efecto que escribe la
	// mezcla (lo de los graves × u × factor de cabina) y el eco que vuelve, en las mismas posiciones que la salida; null, nada
	public float TunnelInside;
	public float[] TunnelSend;
	public float[] TunnelReturn;
	// Soplido de muros (sonido-10, 5): el de este canal, ya repartido (lo escribe la vista en las mismas posiciones que la
	// salida) y si suena en este trozo; con WallActive a false no se toca nada (igual al bit que sin soplido)
	public float[] WallIn;
	public bool WallActive;
	// Cuánto idle hay (k de IdleMotion, 0–1; docs/naves-7-idle.md, 6.2): parado sin gas suena el núcleo, más fuerte, y no el
	// rugido. A 0 no cambia nada (igual al bit)
	public float IdleAmount;

	// Motor apagado para siempre (nave destruida; spec docs/naves-13-destruccion.md, 5.1): todo lo que es motor se va en
	// EngineOffTime; lo de fuera (golpes, roces, muros, fuego y túnel) sigue
	public bool EngineOff;
	public const double EngineOffTime = 0.25;   // s
	private double _engineLevel = 1;

	// Receta (capas y núcleo) y soltar gas y frenar (los del Inspector; el Player pasa siempre los mismos objetos)
	public EngineRecipe Recipe = new();
	public GasBrakeSettings GasBrake = new();

	// Suavizados y estado, para las pruebas
	public double Time { get; private set; }
	public double S { get; private set; }
	public double Throttle { get; private set; }       // g: τ 0,18 al subir y 0,5 al bajar
	public double Boost { get; private set; }          // b: τ 0,15 y 0,6
	public double Rate { get; private set; }           // factor de tono del núcleo, τ 0,09
	public double Unload { get; private set; }         // unl: tiende a 0 con gas y a 1 sin gas (bajón de vueltas)
	public double PitchDip { get; private set; } = 1;  // lo que multiplica el tono del núcleo
	public double HighFade { get; private set; } = 1;  // hiF: difuminado en punta del núcleo (el boost no lo quita)
	public double CoreCutoff { get; private set; }     // Hz, τ 0,05
	public double CoreGain { get; private set; }       // τ 0,03
	public double WobbleRateHz { get; private set; }   // wr, τ 0,3
	public double WobbleGain { get; private set; }     // prof, τ 0,2
	public double WobbleCents { get; private set; }    // amplitud del bamboleo de tono, τ 0,2
	public double BlowEnvelope { get; private set; }   // bw
	public double BlowGain { get; private set; }       // ganancia del soplido (sonido-3, 6.2: × 0,4)
	public double BeatPhase { get; private set; }      // mgT, en vueltas: lo fija la lógica al empezar cada frame
	public double AirBrakeGain { get; private set; }   // abrG
	public double MagneticGain { get; private set; }   // mgG

	// channel: 0 izquierdo, 1 derecho (sonido-4, estéreo como la maqueta: allí cada ruido es distinto en cada canal y los
	// osciladores, el chisporroteo del propulsor y los sorteos de cada golpe son los mismos). Dos sintetizadores con la misma
	// semilla y distinto canal hacen las mismas cuentas con otros ruidos; el canal 0 suena como el sintetizador mono de antes
	public EngineSynth(double sampleRate, int seed, ShipCore core = null, int channel = 0)
	{
		_sr = sampleRate;
		int noise = NoiseSeed(seed, channel);
		_rng = new SynthRandom(noise);
		_seed = noise;
		_core = new BlowCore(core ?? CoreCatalog.Vector, sampleRate, noise);
		_layers = new EngineLayers(sampleRate, seed, noise);
		_pujj = new PujjVoices(sampleRate, seed, noise);
		_valves = new ValveVoices(sampleRate, noise);
		_kick = new KickVoice(_core.Core, sampleRate, noise);
		_antiGrav = new AntiGravCore(_core.Core, sampleRate, noise);
		_signature = new ShipSignature(_core.Core, sampleRate, seed, noise);
		_tail = new BoostTail(sampleRate, seed, noise);
		_landing = new LandingVoice(sampleRate);
		_hitBarrier = new LandingVoice(sampleRate);
		_hitShips = new LandingVoice(sampleRate);
		_scrape = new ScrapeVoice(sampleRate);
		_cabin = new CabinFilter(sampleRate);
		_mouth = new LandingVoice(sampleRate);
		_tunnelShelf = new LowShelf(sampleRate);
		_tunnelCabin = new CabinFilter(sampleRate);
		_abrLP.Set(BiquadType.LowPass, 300, 0.7, 0, sampleRate);
		// En reposo desde el principio: sin barrido de tono ni de filtro al arrancar
		Rate = CoreMath.PitchRate(0, TopKmh, 0, 0, Recipe);
		_rateTarget = Rate;
		_antiGrav.Settle(Rate, Recipe);
		CoreCutoff = CoreMath.Cutoff(_core.Core, 0, 0, false, Recipe);
		WobbleRateHz = Recipe.WobbleFast;
	}

	// Semilla de los ruidos de un canal: la misma en el 0; otra en el 1
	public static int NoiseSeed(int seed, int channel) => channel == 0 ? seed : unchecked(seed * 1103515245 + 12345 * channel);

	public double SampleRate => _sr;
	public ShipCore Core => _core.Core;
	public EngineLayers Layers => _layers;   // las capas, para las pruebas
	public PujjVoices Pops => _pujj;
	public ValveVoices Valves => _valves;
	public KickVoice Kick => _kick;
	public AntiGravCore AntiGrav => _antiGrav;
	public ShipSignature Signature => _signature;
	public BoostTail Tail => _tail;
	public LandingVoice Landing => _landing;
	public LandingVoice HitBarrier => _hitBarrier;
	public LandingVoice HitShips => _hitShips;
	public ScrapeVoice Scrape => _scrape;
	public CabinFilter Cabin => _cabin;
	public LandingVoice Mouth => _mouth;
	public double TunnelU => _tunnelU;              // u suavizado
	public double TunnelBassDb => _tunnelShelf.GainDb;

	// Otro núcleo (F10, panel de ajuste): crea su voz una vez, no por bloque; la cola que suene se calla
	public void SetCore(ShipCore core)
	{
		if (core == null || core == _core.Core)
			return;
		_core = new BlowCore(core, _sr, _seed);
		_coreLP.Clear();
		_kick.SetCore(core);
		_antiGrav.SetCore(core);
		_signature.SetCore(core);
		_tail.Stop();
		_landing.Stop();
		_hitBarrier.Stop();
		_hitShips.Stop();
		_scrape.Silence();
		_mouth.Stop();
	}

	// Final del impulso del boost (sonido-6, 4): solo (o en la meta), la cola entera; cancelado frenando, la corta, si
	// TailShortOnCancel. Desde el objetivo de tono del núcleo de ahora (rateNow de la maqueta, como el golpe; la spec dice
	// Rate, el suavizado), que queda fijo durante la cola
	public void TriggerBoostTail(bool full)
	{
		EngineRecipe r = Recipe;
		if (!full && !r.TailShortOnCancel)
			return;
		_tail.Start(_core.Core, _rateTarget, 1, full, r);
	}

	// Aterrizaje (sonido-7 v2.0, 3.5 y 4): las primeras length muestras de buffer (LandingRenderer), × LandingVolume; si
	// suena otro, se funde en 5 ms y empieza este
	public void PlayLanding(float[] buffer, int length, double volume = 1)
	{
		_landing.Play(buffer, length, volume * Recipe.LandingVolume);
	}

	// Golpe de choque (sonido-8, 3 y 6): las primeras length muestras de buffer (CollisionRenderer), × CollisionVolume, en
	// la voz de su tipo, en la misma mezcla que el aterrizaje; si en esa voz suena otro, se funde en 5 ms y empieza este
	// wreck: acaba en siniestro (naves-12-choques, 10.2), más lento y más alto
	public void PlayHit(HitSoundKind kind, float[] buffer, int length, bool wreck = false)
	{
		(kind == HitSoundKind.Barrier ? _hitBarrier : _hitShips).Play(buffer, length,
			(wreck ? WreckSound.HitVolume : 1) * Recipe.CollisionVolume, wreck ? WreckSound.HitRate : 1);
	}

	// Golpe de aire en la boca de un túnel (sonido-9, 5): las primeras length muestras de buffer (MouthRenderer), ×
	// MouthVolume, con lo de fuera de la nave (por la cabina), antes de los graves y del envío; otro funde el anterior en 5 ms
	public void PlayMouth(float[] buffer, int length)
	{
		_mouth.Play(buffer, length, Recipe.MouthVolume);
	}

	// F10, RESTART, salir (sonido-9, 6): el golpe de boca se calla al momento
	public void StopMouth()
	{
		_mouth.Stop();
	}

	// Golpe sustituido o cortado (sonido-8, 5): fundido de 5 ms
	public void CutHit(HitSoundKind kind)
	{
		(kind == HitSoundKind.Barrier ? _hitBarrier : _hitShips).Cut();
	}

	// Roce continuo (sonido-8, 4 y 5.4): lo que decide CollisionSoundGate. Empieza con su semilla (los dos canales, la misma:
	// mono como la maqueta), cambia de tipo sin clic o se apaga sin cortar
	public void Scraping(ScrapeAction action, ScrapeSoundKind kind, int seed)
	{
		switch (action)
		{
			case ScrapeAction.Start:
				_scrape.Start(kind, seed);
				break;
			case ScrapeAction.SetType:
				_scrape.SetType(kind);
				break;
			case ScrapeAction.Stop:
				_scrape.Stop();
				break;
		}
	}

	// Un golpe del petardeo: «pujj» (sonido-3, 6.1) con amp = a · 0,7 · lv (× volumen y tono del petardeo); suena junto a
	// los que ya suenen
	public void TriggerPop(double strength)
	{
		GasBrakeSettings s = GasBrake;
		_pujj.Trigger(strength * 0.7 * s.LiftVolume * s.PopVolume, 1, s.PopPitch);
	}

	// La válvula de descarga de la nave (sonido-3, 6.3), con u = velocidad / punta al soltar
	public void TriggerValve(double speed)
	{
		_valves.Trigger(_core.Core.Valve, GasBrake.ValveVolume * (0.4 + 0.6 * Math.Clamp(speed, 0, 1)));
	}

	// Golpe al retomar el gas (sonido-3, 7.2), desde la nota y el filtro del núcleo de ahora; con el boost, largo y agudo
	public void StartKick(bool boost)
	{
		GasBrakeSettings s = GasBrake;
		_kick.Start(_rateTarget, CoreCutoff, boost ? s.KickBoostDuration : 1, boost ? s.KickBoostPitch : 1, s);
	}

	// Tsik de BLADE (sonido-4, 4.5): al soltar o al empezar a frenar, con u de ese momento; las demás naves no lo tienen
	public void TriggerTsik(double speed)
	{
		EngineRecipe r = Recipe;
		if (r.Layers[EngineLayer.Signature])
			_signature.TriggerTsik(speed, r.Volumes[EngineLayer.Signature] * r.SigEvents);
	}

	// Soltar el gas en mitad del golpe (7.3)
	public void CutKick()
	{
		_kick.Cut();
	}

	// El pop del pico del golpe (7.4): un «pujj» con amp = 0,7 · 1,6 · kv y brillo 1,3 (con el volumen y el tono del petardeo)
	public void TriggerKickPop()
	{
		GasBrakeSettings s = GasBrake;
		_pujj.Trigger(0.7 * 1.6 * s.KickVolume * s.PopVolume, 1.3, s.PopPitch);
	}

	// El soplido al soltar (sonido-2, 4.3), con bu = u en el momento de soltar
	public void TriggerBlow(double speed)
	{
		BlowEnvelope = 1;
		_bwU = speed;
	}

	// El latido magnético de la lógica (sonido-2, 5.2): al empezar cada frame, para que el sonido y el brillo vayan a la par;
	// dentro del frame lo sigue avanzando el sintetizador
	public void SetBeat(double phase)
	{
		BeatPhase = phase;
	}

	// Recolocación (10): g, b, unl y brS a 0 al momento; se cortan sin sonido el golpe, la válvula, el soplido, los
	// petardeos y el soplido del boost; el núcleo 2, sin bajada ni frenada, y sin tsik (sonido-4, 6); y la cola del boost
	// (sonido-6, 4), el aterrizaje (sonido-7, 4) y los golpes de choque (sonido-8, 7)
	public void ResetDrive()
	{
		_tail.Stop();
		_landing.Stop();
		_hitBarrier.Stop();
		_hitShips.Stop();
		_scrape.Silence();
		_mouth.Stop();
		Throttle = 0;
		Boost = 0;
		Unload = 0;
		_antiGrav.Reset();
		_signature.Reset();
		_pujj.Clear();
		_valves.Clear();
		_kick.Stop();
		BlowEnvelope = 0;
		_layers.Reset();
		BrakeStrength = 0;
	}

	// Rellena output[0..frames) en bloques de 128 (el último puede ser más corto). Con 0 frames no cambia nada (pausa).
	public void Mix(float[] output, int frames)
	{
		int offset = 0;
		while (offset < frames)
		{
			int n = Math.Min(BlockSize, frames - offset);
			ProcessBlock(output, offset, n);
			offset += n;
		}
	}

	private static double Follow(double x, double target, double tau, double dt) => SynthMath.Follow(x, target, tau, dt);

	// Compilado optimizado desde la primera llamada: sin tiered compilation no se recompila a media carrera (daba un pico)
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void ProcessBlock(float[] buf, int offset, int n)
	{
		double sr = _sr, dt = n / sr;
		EngineRecipe r = Recipe;
		GasBrakeSettings gb = GasBrake;

		Time += dt;
		S = Follow(S, SpeedRatio, 0.03, dt);
		double gas = Accelerate || BoostActive ? 1 : 0, bst = BoostActive ? 1 : 0;
		Throttle = Follow(Throttle, gas, gas > Throttle ? 0.18 : 0.5, dt);
		Boost = Follow(Boost, bst, bst > Boost ? 0.15 : 0.6, dt);
		double g = Throttle, b = Boost, top = Math.Max(1, (double)TopKmh);
		double u = Math.Min(1, Math.Max(0, S)), v = Math.Max(0, S) * top;
		bool cab = Cockpit;

		// Tono (4.1), con el bajón de vueltas (sonido-2, 4.1)
		Unload = Follow(Unload, gas > 0 ? 0 : 1, gas > 0 ? 0.08 : 0.25, dt);
		PitchDip = gb.RevDip ? CoreMath.RevDip(Unload, v, top, gb.RevDipAmount) : 1;
		_rateTarget = CoreMath.PitchRate(v, top, g, b, r) * PitchDip;
		Rate = Follow(Rate, _rateTarget, 0.09, dt);

		// Bamboleo antigravedad (4.5): el de tono, por bloque (va por debajo de 1,2 Hz); el de volumen, por muestra
		WobbleRateHz = Follow(WobbleRateHz, CoreMath.WobbleRate(v, top, r), 0.3, dt);
		double wd = CoreMath.WobbleDepth(v, top, r);
		WobbleGain = Follow(WobbleGain, CoreMath.WobbleGain(wd, r), 0.2, dt);
		WobbleCents = Follow(WobbleCents, CoreMath.WobbleCents(wd, r), 0.2, dt);
		_pmPh += 0.32 * WobbleRateHz * dt;
		if (_pmPh >= 1)
			_pmPh -= 1;
		double cents = WobbleCents * Math.Sin(SynthMath.Tau * _pmPh);

		// Cadena del núcleo (4.4): filtro, bamboleo de volumen y ganancia, rampa lineal dentro del bloque
		double coreVolume = r.Layers[EngineLayer.Core] ? r.Volumes[EngineLayer.Core] : 0;
		double idle = IdleAmount * (1 - g);
		if (idle > 0 && coreVolume > 0)
			coreVolume += (r.IdleCore - coreVolume) * idle;
		_layers.RumbleScale = 1 - idle;
		HighFade = CoreMath.HighFade(v, top, r.CoreFadeFrom, r.CoreFadeLevel);   // difuminado en punta del núcleo, como la maqueta
		double g0 = CoreGain;
		if (coreVolume > 0)
		{
			_core.SetRate(Rate, cents);
			CoreCutoff = Follow(CoreCutoff, CoreMath.Cutoff(_core.Core, g, b, cab, r), 0.05, dt);
			_coreLP.Set(BiquadType.LowPass, CoreCutoff, CoreFilterQ, 0, sr);
			CoreGain = Follow(CoreGain, coreVolume * CoreMath.Gain(HighFade, g, b, cab), 0.03, dt);
		}
		else
		{
			CoreGain = 0;
			g0 = 0;
		}
		double coreStep = (CoreGain - g0) / n, amInc = WobbleRateHz / sr, prof = WobbleGain;

		// Frenada (sonido-2, 5): brS llega de la lógica
		double brS = Math.Clamp(BrakeStrength, 0, 1), bv = gb.BrakeVolume;
		double mag = ((int)gb.Brake & 2) != 0 ? brS : 0;
		double abrG = ((int)gb.Brake & 1) != 0 ? gb.AirGain * brS * u * bv : 0;
		AirBrakeGain = abrG;
		if (abrG > 0.0005)
			_abrBP.Set(BiquadType.BandPass, 500 + 900 * u, 0.6, 0, sr);
		double mgF = 40 + 60 * u, mgW = gb.BeatBase + gb.BeatSpeed * u;
		double mgG = gb.MagneticGain * mag * bv * (0.3 + 0.7 * u);
		MagneticGain = mgG;
		double mgT = BeatPhase;
		double master = r.Master;

		// Capas (5): el soplido del boost salta al encenderlo
		if (BoostActive && !_previousBoost)
			_layers.TriggerWhoosh();
		_previousBoost = BoostActive;
		_layers.Block(n, v, top, g, b, cab, 1, r.Layers, r.Volumes);   // las capas no se difuminan (maqueta)

		// Núcleo 2 antigravedad (sonido-4, 2): sigue el objetivo de tono del núcleo, como la maqueta; sin HighFade
		// Mientras suena el golpe se aparta (sonido-4, 3.4): el golpe va antes para que su espera sea la de este bloque
		_kick.Block(n);
		double agVolume = r.Layers[EngineLayer.AntiGrav] ? r.Volumes[EngineLayer.AntiGrav] : 0;
		_antiGrav.Block(n, v, top, g, gas > 0, Brake, _rateTarget, cab, agVolume, r, _kick.Duck);

		// Firma de la nave (sonido-4, 4): sigue el objetivo de tono del núcleo, como el núcleo 2
		double sigVolume = r.Layers[EngineLayer.Signature] ? r.Volumes[EngineLayer.Signature] : 0;
		_signature.Block(n, v, top, g, _rateTarget, BrakeStrength, sigVolume, r);

		// Petardeo, válvula y golpe (sonido-3, 6 y 7) y soplido al soltar (sonido-2, 4.3, × 0,4)
		_pujj.Block(n);
		_valves.Block(n);
		_tail.Block(n);   // cola del boost (sonido-6), en la misma mezcla que las voces de un golpe
		// Lo de fuera de la nave (sonido-7, decisión del usuario): en cabina pasa por su filtro el aterrizaje, el petardeo, la
		// válvula, el golpe al retomar con su eco, la firma con tsik y quejido, la cola del boost, el soplido, el aerofreno y el
		// freno magnético. Fuera de cabina, ya asentado, el filtro no trabaja y la suma va en el orden de antes (igual al bit)
		// Golpes de choque y roce (sonido-8), con el aterrizaje; el roce, calculado para todo el bloque
		bool scraping = _scrape.Active;
		if (scraping)
		{
			_scrape.WallG = r.ScrapeG[0];
			_scrape.SideG = r.ScrapeG[1];
			_scrape.RearG = r.ScrapeG[2];
			_scrape.Mix(_scrapeBlock, 0, n);
		}
		double scrapeVolume = r.ScrapeVolume;
		bool hits = _hitBarrier.Active || _hitShips.Active || scraping;
		bool mouth = _mouth.Active;
		bool outside = _landing.Active || hits || mouth;
		float[] wallIn = WallActive ? WallIn : null;
		_cabin.Block(n, cab, r.CabinCutoff, r.CabinShelfDb);
		bool filtered = _cabin.Running;

		// Túnel (sonido-9, 3.2 y 4.1): u suavizado, graves de 7 dB · u sobre todo lo de la nave (a 0 dB, tal cual) y envío ×
		// u × factor de cabina (1 fuera, TunnelCabin dentro, siguiendo la vista como el filtro); el eco vuelve por su filtro
		// de cabina, después de los graves
		_tunnelU = Follow(_tunnelU, TunnelInside, TunnelTau, dt);
		if (TunnelInside <= 0 && _tunnelU < TunnelSnap)
			_tunnelU = 0;
		_tunnelShelf.Set(r.TunnelBassFreq, r.TunnelBass * _tunnelU);
		double sendGain = _tunnelU * (1 + (r.TunnelCabin - 1) * _cabin.Amount);
		float[] send = TunnelSend, ret = TunnelReturn;
		_tunnelCabin.Block(n, cab, r.CabinCutoff, r.CabinShelfDb);
		bool wetFiltered = _tunnelCabin.Running;
		double bw = BlowEnvelope;
		double bwG = 0.45 * (0.3 + 0.7 * _bwU) * gb.LiftVolume * gb.BlowGain;
		BlowGain = bwG;
		if (bw >= 0.001)
			_bwBP.Set(BiquadType.BandPass, gb.BlowBandBase + gb.BlowBandRange * bw, 1.4, 0, sr);

		double engineStep = EngineOff ? 1 / (EngineOffTime * sr) : 0;
		for (int i = 0; i < n; i++)
		{
			if (engineStep > 0)
				_engineLevel = Math.Max(0, _engineLevel - engineStep);
			double engine = _engineLevel * _engineLevel;   // encendido, 1: no cambia ni un bit
			double w = _rng.NextSigned();
			_br = (_br + 0.02 * w) / 1.02;
			double bn = _br * 3.5;
			_fl += (w - _fl) * 0.0015;

			double m = _layers.Sample(i);
			if (coreVolume > 0)
			{
				_amPh += amInc;
				if (_amPh >= 1)
					_amPh -= 1;
				double am = 1 + prof * Math.Sin(SynthMath.Tau * _amPh);
				m += _coreLP.Process(_core.Sample()) * am * (g0 + coreStep * (i + 1));
			}

			double pujj = _pujj.Sample(), valves = _valves.Sample(), kick = _kick.Sample(i), ag = _antiGrav.Sample(i);
			double sig = _signature.Sample(i), tail = _tail.Sample(), land = outside ? _landing.Sample() : 0;
			m *= engine;
			pujj *= engine;
			valves *= engine;
			kick *= engine;
			ag *= engine;
			sig *= engine;
			tail *= engine;
			if (mouth)
				land += _mouth.Sample();
			if (hits)
				land += _hitBarrier.Sample() + _hitShips.Sample() + (scraping ? _scrapeBlock[i] * scrapeVolume : 0);
			double ext = 0;   // lo de fuera que va detrás (soplido, aerofreno y magnético)
			if (filtered)
				m += ag;
			else
			{
				m += pujj + valves + kick + ag + sig + tail;
				if (outside)
					m += land;
			}
			if (bw >= 0.001)
				ext = _bwBP.Process(w) * bw * bwG * engine;
			if (wallIn != null)
				ext += wallIn[offset + i];   // soplido de muros (sonido-10, 5): con lo de fuera, por la cabina
			if (!filtered)
			{
				m += ext;
				ext = 0;
			}
			if (abrG > 0.0005)
			{
				double x = _abrBP.Process(w) * 0.8 + _abrLP.Process(bn) * 0.6;
				double air = Math.Tanh(x * 1.5) * abrG * (0.8 + 6 * _fl) * engine;
				if (filtered)
					ext += air;
				else
					m += air;
			}
			mgT += mgW / sr;
			if (mgT >= 1)
				mgT -= 1;
			if (mgG > 0.0005)
			{
				_mgPh += mgF / sr;
				if (_mgPh >= 1)
					_mgPh -= 1;
				double x = Math.Sin(SynthMath.Tau * _mgPh) + 0.5 * Math.Sin(2 * SynthMath.Tau * _mgPh);
				double magnetic = Math.Tanh(x * 3) * (1 - 0.5 * (0.5 + 0.5 * Math.Sin(SynthMath.Tau * mgT))) * mgG * engine;
				if (filtered)
					ext += magnetic;
				else
					m += magnetic;
			}
			if (filtered)
				m += _cabin.Process(pujj + valves + kick + sig + tail + land + ext, i);

			// Túnel (sonido-9): graves, envío y el eco que vuelve (por su cabina); sin túnel, todo igual al bit
			m = _tunnelShelf.Process(m);
			if (send != null)
				send[offset + i] = (float)(m * sendGain);
			if (ret != null)
			{
				double wet = ret[offset + i];
				m += wetFiltered ? _tunnelCabin.Process(wet, i) : wet;
			}

			// Sin saturación, como la maqueta (sonido-4, decisión del usuario: el tanh se comía los picos del núcleo 2); lo que
			// pase de 1 lo recogen el compresor y el limitador del bus Master
			buf[offset + i] = (float)(m * master);
		}
		BeatPhase = mgT;
		BlowEnvelope = bw * Math.Exp(-dt / gb.BlowDecay);
	}
}
