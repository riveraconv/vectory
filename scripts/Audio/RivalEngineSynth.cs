using System;
using System.Runtime.CompilerServices;
using Vectory.Ship;

namespace Vectory.Audio;

// Sintetizador reducido de un rival (spec docs/sonido-3-motores-naves.md, 9; el de docs/sonido-1b-motores-sinteticos.md, 9,
// con el núcleo en lugar de los dos motores del 5-B): el núcleo soplo de su nave (4.2 y 4.3) con el tono de 4.1 (su
// velocidad y su gas) y el filtro de 4.4, × 0,87; y el empuje (5.2) con ganancia fija 0,075·g (la mitad de la spec). Sin
// bamboleo, capas, golpe ni válvula; con el difuminado en punta de tu nave, que el boost quita. El desafinado y el
// Doppler multiplican el tono del núcleo. Al final, el filtro de distancia; encima, el soplido al pasar; y la cabina de
// tu cámara (paso bajo de 18 000 a 1300 Hz y volumen × 0,7), que es lo único de cabina que lleva. Encima, el volumen por
// ralentí (en segundo plano parado) y el factor de conjunto de todos los rivales (RivalVoiceGroup), los dos suavizados.
// A más de 400 m entrega silencio sin calcular. Bloques de 128 muestras, como EngineSynth. El lado y la atenuación por
// distancia los pone el AudioStreamPlayer3D. Sin Godot y sin basura. Lógica pura.
//
// Con docs/sonido-5-rivales-completos.md, lo de tu nave de la sonido-4: el bajón de vueltas al soltar (2.4) y el núcleo 2
// antigravedad de su nave (3, AntiGravCore), con su tono por el desafinado y el Doppler y sin nada de cabina (la cabina va
// al final); y el golpe al retomar el gas (4, GasKick + KickVoice), con su eco, su pop y la espera del núcleo 2, con el
// tono por el desafinado y el Doppler de cada bloque. Y la firma de su nave (5, ShipSignature), con el tsik de BLADE al soltar y al
// empezar a frenar y el quejido de HAMMER al frenar (su fuerza de frenada, brS), este con el Doppler. Y la cola del boost de
// su nave (docs/sonido-6-cola-boost.md, 5, BoostTail), × 0,87, con el tono y el Doppler de cuando acaba el impulso. Y el
// aterrizaje (docs/sonido-7-aterrizaje.md, 5, LandingVoice), × 1 sin pasar por el tanh y más fuerte de lejos (LandingFar; decisión del usuario: con el 0,87 de la spec apenas se oía), sin Doppler. Y los golpes de choque y el roce continuo (docs/sonido-8-choques.md, 6), por el mismo camino que el aterrizaje, × CollisionFactor; lejos, sin golpes y el roce se apaga sin clic. Gas y freno, retenidos (RivalDriveHold): la IA los pisa a pulsos. Cada capa con su volumen (11); a 0 no se
// calcula. A más de 400 m los suavizados de la conducción siguen avanzando, sin calcular voces.
//
// Túneles (docs/sonido-9-tuneles.md, 4.1, 4.3 y 5): graves (LowShelf) en el motor antes del filtro de distancia y en lo de
// fuera del tanh, y el golpe de aire en la boca por el camino del aterrizaje. Todo eso, con el soplido, va al eco de tu
// nave (TunnelSend). Sin túneles, la salida es la de siempre muestra a muestra.
public sealed class RivalEngineSynth
{
	public const double CoreFactor = 0.87;
	public const double ThrustGain = 0.075;   // la mitad de la spec (0,15), como el empuje de tu nave (decisión del usuario)
	public const float SilenceDistance = 400f;
	private const double CabinCutoff = 1300;
	private const double CabinVolume = 0.7;
	private const double GasRise = 0.18, GasFall = 0.5, BoostRise = 0.15, BoostFall = 0.6;

	private readonly double _sr;
	private readonly SynthRandom _rng;
	private readonly BlowCore _core;
	private readonly AntiGravCore _antiGrav;
	private readonly RivalDriveHold _hold = new();
	private readonly GasKick _gasKick = new();
	private readonly KickVoice _kick;
	private readonly PujjVoices _pujj;
	private readonly ShipSignature _signature;
	private readonly BoostTail _tail;
	private bool _tailPending, _tailFull;
	private readonly LandingVoice _landing;
	private readonly Biquad _landDistLP = new(), _landCabLP = new();   // los de distancia y cabina, solo para el aterrizaje
	private bool _landingWas;   // sonaba algo de fuera del tanh (aterrizaje, golpes o roce) en el bloque anterior
	private readonly LandingVoice _hitBarrier, _hitShips;   // golpes de choque (sonido-8, 6): como el aterrizaje
	private readonly ScrapeVoice _scrape;                   // roce continuo (sonido-8, 4 y 6)
	private readonly float[] _scrapeBlock = new float[EngineSynth.BlockSize];
	private readonly WallAirVoice _wall;                   // soplido de muros (sonido-10, 6), mono
	private readonly float[] _wallBlock = new float[EngineSynth.BlockSize];
	private readonly KerbRumbleVoice _kerb;                // pianos (circuito-suelo-pianos-barrera 15.2.4), mono
	private readonly float[] _kerbBlock = new float[EngineSynth.BlockSize];
	private readonly SpinAirVoice _spinAir;                // aire del trompo (naves-12-choques, 10.2), mono
	private readonly float[] _spinAirBlock = new float[EngineSynth.BlockSize];
	private readonly FireVoice _fire;                      // fuego del daño 3 (naves-13-destruccion, 9), mono
	private readonly float[] _fireBlock = new float[EngineSynth.BlockSize];
	private readonly WakeVoice _wake;                      // rastro y explosiones (naves-10-rastro, 8), mono
	private readonly BurstVoice _burst;
	private readonly float[] _wakeBlock = new float[EngineSynth.BlockSize], _burstBlock = new float[EngineSynth.BlockSize];
	private DestroyedVoice _destroyed;                     // nave destruida (naves-13-destruccion, 17.6), mono; null hasta PrepareDestroyed
	private readonly float[] _destroyedBlock = new float[EngineSynth.BlockSize];
	private double _dragSpeed, _stoppedTime, _engineLevel = 1;
	private bool _previousGas, _previousBrake;
	private readonly Biquad _coreLP = new(), _thrBP = new(), _distLP = new(), _cabLP = new(), _whooshBP = new();
	private double _coreGain;
	// Túnel (sonido-9, 4.1 y 5): graves del motor y de lo de fuera (a 0 dB devuelven lo mismo), u suavizada y golpe de boca
	private readonly LowShelf _tunnelShelf, _tunnelLandShelf;
	private readonly LandingVoice _mouth;
	private double _tunnelU;
	private IdleVoices _hover;   // idle; null hasta SetIdleProfile
	private readonly float[] _hoverBlock = new float[EngineSynth.BlockSize];

	// Entradas, cada frame
	public float SpeedRatio;      // velocidad / punta base, sin limitar por arriba
	public float TopKmh = (float)EngineRecipe.ReferenceTopKmh;   // punta base de su nave
	public bool Accelerate;
	public bool BoostActive;
	public bool Brake;            // freno pisado, sin suavizar (sonido-5, 2.3)
	public bool Cockpit;          // tu cámara
	public float Distance;        // m a la cámara
	public float DopplerTarget = 1f;
	public float RelativeSpeed;   // |vS − vL|, m/s
	public float GroupTarget = 1f;   // factor de conjunto (RivalVoiceGroup)

	// Fijo por rival: desafinado de 0,95 a 1,07
	public double Detune { get; }

	// Tono y filtro del núcleo: la receta de tu nave (el mismo objeto del Player)
	public EngineRecipe Recipe = new();
	// El bajón de vueltas al soltar: el de tu nave (el mismo objeto del Player)
	public GasBrakeSettings GasBrake = new();
	public float Master = SynthMix.Default.Master;
	// Al ralentí, en segundo plano: volumen del motor parado, que sube hasta 1 al llegar a IdleSpeed de la punta
	public float IdleLevel = SynthMix.Default.RivalIdleLevel;
	public float IdleSpeed = SynthMix.Default.RivalIdleSpeed;
	// Capas (sonido-5, 11; 1 = 100 %, a 0 no se calculan), Doppler y retenidos: los de SynthMix
	public float CoreLayer = 1f, ThrustLayer = 1f, AntiGravLayer = 1f, PassLayer = 1f, KickLayer = 1f;
	public float SignatureLayer = 1f;   // rsig: la firma
	public float EventsLayer = 1f;      // revt: tsik de BLADE y quejido de HAMMER
	public float TailFactor = 0.87f;    // cola del boost (sonido-6, 5): × sobre la de tu nave; a 0 no se calcula
	public float LandingFactor = 1f;    // aterrizaje (sonido-7, 5): × sobre el de tu nave (SynthMix), sin tanh; a 0 no suena
	// Aterrizaje de lejos (decisión del usuario: que se oiga de bastante lejos): compensa en parte la atenuación del
	// reproductor 3D (entero hasta Reach m, luego Reach / d): × (d / Reach)^LandingFar; 0, sin compensar; 1, igual a cualquier distancia
	public float LandingFar = 0.7f;
	public float Reach = SynthMix.Default.RivalReach;
	// golpes y roce (sonido-8, 6): × sobre los de tu nave (SynthMix), como el aterrizaje: sin tanh y con la ley de lejos; a 0 no suenan
	public float CollisionFactor = 1f;
	public float DopplerAmount = 1f;
	public float GasHold = RivalDriveHold.DefaultGasHold, BrakeHold = RivalDriveHold.DefaultBrakeHold;
	// Túnel (sonido-9): u de este rival (TunnelHearing), y su envío al eco, Chunk muestras que llena Mix (null: sin túneles).
	// El envío va antes del master, como el de tu nave, × u × factor de cabina × la atenuación de su reproductor 3D ×
	// TunnelSendVolume (el volumen de los rivales, que en lo de siempre pone el bus)
	public float TunnelInside;
	public float[] TunnelSend;
	public float TunnelSendVolume = 1f;
	// Soplido de muros (sonido-10, 6): metros hasta la barrera más cercana (WallGap.Far, lejos) y la capa rwall (a 0 no se
	// calcula). Sin lado: lo pone su reproductor 3D
	public float WallDistance = Audio.WallGap.Far;
	public float WallLayer = 1f;
	// Pianos (circuito-suelo-pianos-barrera 15.2.4): su contacto con el piano (8.3) y la capa rkerb (× el volumen de tu
	// cámara). Mono; el lado lo pone su reproductor 3D
	public float KerbHit;
	public float KerbLayer = 1f;
	// Aire del trompo (naves-12-choques, 10.2): m/s de la nave, los que van de lado y cuánto sopla (SpinAirVoice.Amount; 0 si no
	// es de los más cercanos)
	public float SpinAirSpeed, SpinAirSide, SpinAirAmount;
	// Fuego del daño 3 (naves-13-destruccion, 9): 1, el de tu nave; 0 si no arde o no es de los más cercanos
	public float FireAmount;
	// Rastro (naves-10-rastro, 8.1): la I de esta nave, si levanta agua y lo mojada que está la pista
	public float WakeIntensity, WakeWet;
	public bool WakeWater;
	// Destruida: el motor y todo lo suyo se apagan con un fundido de EngineSynth.EngineOffTime y no vuelven; el fuego pasa a ser el
	// de la chatarra (FireAmount, × DestroyedVoice.FireVolume)
	public bool EngineOff { get; private set; }
	// Idle (naves-7-idle 6.3): × sobre el de tu nave; a 0 no se calcula. El lado lo pone su reproductor 3D
	public float HoverLayer = SynthMix.Default.RivalHover;

	// Suavizados, para las pruebas
	public ShipCore Core => _core.Core;
	public AntiGravCore AntiGrav => _antiGrav;
	public GasKick GasKick => _gasKick;
	public KickVoice Kick => _kick;
	public PujjVoices Pops => _pujj;
	public ShipSignature Signature => _signature;
	public BoostTail Tail => _tail;
	public LandingVoice Landing => _landing;
	public LandingVoice HitBarrier => _hitBarrier;
	public LandingVoice HitShips => _hitShips;
	public ScrapeVoice Scrape => _scrape;
	public LandingVoice Mouth => _mouth;
	public WallAirVoice Wall => _wall;
	public KerbRumbleVoice Kerb => _kerb;
	public SpinAirVoice SpinAir => _spinAir;
	public FireVoice Fire => _fire;
	public WakeVoice Wake => _wake;
	public BurstVoice Burst => _burst;
	public DestroyedVoice Destroyed => _destroyed;
	public IdleVoices Hover => _hover;
	public double TunnelU => _tunnelU;
	public double TunnelBassDb => _tunnelShelf.GainDb;
	public double TunnelSendGain { get; private set; }   // lo que multiplica el envío en el último bloque
	public bool TunnelSent { get; private set; }         // el último Mix mandó algo al eco
	// Lo que multiplica el golpe, su eco y su pop (sonido-5, 4.2 y 4.3): × 0,87 y su capa
	public double KickGain => CoreFactor * KickLayer;
	public bool HeldGas => _hold.Gas;
	public bool HeldBrake => _hold.Brake;
	public double Gas { get; private set; }         // g
	public double Boost { get; private set; }       // b
	public double Unload { get; private set; }      // unl: 0 con gas, 1 sin gas (τ 0,08 y 0,25)
	public double S { get; private set; }           // velocidad / punta, τ 0,03 (la del núcleo 2)
	public double BrakeStrength { get; private set; }   // brS: 1 frenando con S > 0,02 (τ 0,12 y 0,25)
	public double PitchDip { get; private set; } = 1;   // bajón de vueltas: lo que multiplica el tono
	public double RateTarget { get; private set; }  // objetivo de tono, con el bajón; sin desafinado ni Doppler
	public double Rate { get; private set; }        // factor de tono, sin desafinado ni Doppler; τ 0,09
	public double CoreCutoff { get; private set; }
	public double ThrustFrequency { get; private set; } = 900;
	public double Cabin { get; private set; }
	public double Doppler { get; private set; } = 1;
	public double Cutoff { get; private set; } = RivalSoundMath.DistanceCutoff(0f);
	public double WhooshFrequency { get; private set; } = 900;
	public double Whoosh { get; private set; }
	public double Group { get; private set; } = 1;   // τ 0,15
	public double Idle { get; private set; }         // volumen por ralentí, τ 0,15
	public double TopFade { get; private set; } = 1;   // difuminado en punta
	public bool Silent { get; private set; }

	// kerbSeed: la de su piano (15.2.5); por defecto, la de un VECTOR rival
	// bursts: las explosiones ya calculadas; por defecto, las comunes de esta frecuencia
	public RivalEngineSynth(double sampleRate, int seed, double detune, ShipCore core = null, int kerbSeed = -1, BurstSoundBank bursts = null)
	{
		_sr = sampleRate;
		_rng = new SynthRandom(seed);
		Detune = detune;
		_core = new BlowCore(core ?? CoreCatalog.Vector, sampleRate, seed);
		_antiGrav = new AntiGravCore(_core.Core, sampleRate, seed);
		_kick = new KickVoice(_core.Core, sampleRate, seed);
		_pujj = new PujjVoices(sampleRate, seed, seed);
		_signature = new ShipSignature(_core.Core, sampleRate, seed, seed);
		_tail = new BoostTail(sampleRate, seed, seed);
		_landing = new LandingVoice(sampleRate);
		_hitBarrier = new LandingVoice(sampleRate);
		_hitShips = new LandingVoice(sampleRate);
		_scrape = new ScrapeVoice(sampleRate);
		_tunnelShelf = new LowShelf(sampleRate);
		_tunnelLandShelf = new LowShelf(sampleRate);
		_mouth = new LandingVoice(sampleRate);
		_wall = new WallAirVoice(sampleRate, seed ^ 0x2E51);
		_spinAir = new SpinAirVoice(sampleRate, seed ^ 0x4F1D);
		_fire = new FireVoice(sampleRate, seed ^ 0x6A97);
		_wake = new WakeVoice(sampleRate, seed ^ 0x58B3);
		_burst = new BurstVoice(sampleRate, seed ^ 0x2C6D, bursts ?? BurstSoundBank.For(sampleRate));
		_kerb = new KerbRumbleVoice(sampleRate, kerbSeed >= 0 ? kerbSeed : KerbRumbleVoice.SeedFor(KerbRumbleVoice.VectorId, 2));
		Rate =CoreMath.PitchRate(0, TopKmh, 0, 0, Recipe);
		RateTarget = Rate;
		_antiGrav.Settle(Rate * detune, Recipe);
		CoreCutoff = CoreMath.Cutoff(_core.Core, 0, 0, false, Recipe);
		Idle = IdleLevel;
	}

	// Ficha del idle de su nave: crea sus voces
	public void SetIdleProfile(IdleProfile profile, int seed) => _hover = new IdleVoices(_sr, seed, profile);

	// Lo del idle de este frame; vapor: si suenan sus soplos (los rivales más cercanos). Lejos, nada
	public void SetIdle(in IdleSoundFrame frame, bool vapor)
	{
		if (Distance <= SilenceDistance)
			_hover?.Set(frame, vapor);
	}

	// Una explosión de su rastro (naves-10-rastro, 8.2), con su fuerza. Lejos (a más de 400 m) no empieza
	public void PlayBurst(BurstSoundKind kind, double k)
	{
		if (Distance <= SilenceDistance)
			_burst.Play(kind, k);
	}

	// ---------- Destruida (naves-13-destruccion, 17.6) ----------

	// Al montar la carrera: en el golpe no se crea nada
	public void PrepareDestroyed(int seed, DestroyedSoundBank bank) => _destroyed = new DestroyedVoice(_sr, seed, bank);

	public void Break()
	{
		EngineOff = true;
		_destroyed?.Break(Recipe);
	}

	// Un golpe de la caída, con su fuerza (0–1). Lejos (a más de 400 m) no empieza
	public void Fall(bool wall, double strength)
	{
		if (Distance <= SilenceDistance)
			_destroyed?.Hit(wall, strength, Recipe);
	}

	// Cada paso: m/s de arrastre y s que lleva parada (0 los dos si no es de las más cercanas)
	public void SetDestroyed(double dragSpeed, double stopped)
	{
		_dragSpeed = dragSpeed;
		_stoppedTime = stopped;
	}

	// Lo que falta por aplicar para que lo que dura (arrastre, motor, metal y fuego) se oiga con la distancia de la receta: aquí
	// detrás van la ley de lejos de los golpes y la atenuación del reproductor 3D
	public static double SteadyGain(double distance, double reach, double far) => DestroyedVoice.DistanceGain(distance)
		/ Math.Max(1e-6, LandingDistanceGain(distance, reach, far) * RivalSoundMath.PlayerAttenuation(distance, reach));

	// Volumen por ralentí: IdleLevel parado, 1 desde IdleSpeed (fracción de la punta), smoothstep entre medias
	public static double IdleGain(double speedRatio, double idleLevel, double idleSpeed) =>
		idleLevel + (1 - idleLevel) * (idleSpeed > 0 ? SynthMath.Smooth(speedRatio / idleSpeed) : 1);

	// Lo que sube el aterrizaje a esta distancia: (d / reach)^far, nunca por debajo de 1
	public static double LandingDistanceGain(double distance, double reach, double far) =>
		far <= 0 ? 1 : Math.Pow(Math.Max(1, distance / Math.Max(0.1, reach)), far);

	// Desafinado al azar entre 0,95 y 1,07
	public static double RandomDetune(Random rng) => 0.95 + 0.12 * rng.NextDouble();

	// El Doppler que suena (sonido-5, 11): 1 + (real − 1)·amount, entre 0,6 y 1,6; al 100 %, el real tal cual
	public static double ScaledDoppler(double real, double amount) =>
		amount == 1 ? real : Math.Clamp(1 + (real - 1) * amount, RivalSoundMath.MinDoppler, RivalSoundMath.MaxDoppler);

	// Final del impulso del boost del rival (sonido-6, 5): entera (acabó solo o en la meta) o corta (frenando, si
	// TailShortOnCancel). Empieza en el bloque siguiente, con el objetivo de tono × desafinado y el Doppler de ese momento
	public void TriggerBoostTail(bool full)
	{
		if (!full && !Recipe.TailShortOnCancel)
			return;
		_tailPending = true;
		_tailFull = full;
	}

	// Aterrizaje del rival (sonido-7 v2.0, 5): las primeras length muestras de buffer (calculado con su semilla por el
	// LandingRenderer de los rivales), × LandingFactor y LandingVolume, sin Doppler; pasa por la distancia y la cabina como
	// lo demás. Lejos (a más de 400 m) o con el factor a 0, no empieza; si suena otro, se funde en 5 ms
	public void PlayLanding(float[] buffer, int length, double volume = 1)
	{
		if (Distance > SilenceDistance || LandingFactor <= 0)
			return;
		_landing.Play(buffer, length, volume * LandingFactor * Recipe.LandingVolume);
	}

	// Golpe de choque del rival (sonido-8, 6): las primeras length muestras de buffer (CollisionRenderer de los rivales),
	// × CollisionFactor y CollisionVolume, por el camino del aterrizaje (sin tanh, distancia, cabina y ley de lejos), sin
	// Doppler. Lejos (a más de 400 m) o con el factor a 0, no empieza; si suena otro del mismo tipo, se funde en 5 ms
	// wreck: acaba en siniestro (naves-12-choques, 10.2), más lento y más alto
	public void PlayHit(HitSoundKind kind, float[] buffer, int length, bool wreck = false)
	{
		if (Distance > SilenceDistance || CollisionFactor <= 0)
			return;
		(kind == HitSoundKind.Barrier ? _hitBarrier : _hitShips).Play(buffer, length,
			(wreck ? WreckSound.HitVolume : 1) * CollisionFactor * Recipe.CollisionVolume, wreck ? WreckSound.HitRate : 1);
	}

	// Golpe de aire en la boca del túnel (sonido-9, 5): las primeras length muestras de buffer (MouthRenderer de los
	// rivales), × MouthVolume, por el camino del aterrizaje (sin tanh, distancia, cabina y ley de lejos), antes de los
	// graves y del envío. Lejos (a más de 400 m) no empieza; si suena otro, se funde en 5 ms
	public void PlayMouth(float[] buffer, int length)
	{
		if (Distance > SilenceDistance)
			return;
		_mouth.Play(buffer, length, Recipe.MouthVolume);
	}

	// Golpe sustituido o cortado (sonido-8, 5): fundido de 5 ms
	public void CutHit(HitSoundKind kind)
	{
		(kind == HitSoundKind.Barrier ? _hitBarrier : _hitShips).Cut();
	}

	// Roce continuo del rival (sonido-8, 4): lo que decide CollisionSoundGate. Lejos o con el factor a 0 no arranca
	public void Scraping(ScrapeAction action, ScrapeSoundKind kind, int seed)
	{
		switch (action)
		{
			case ScrapeAction.Start:
				if (Distance <= SilenceDistance && CollisionFactor > 0)
					_scrape.Start(kind, seed);
				break;
			case ScrapeAction.SetType:
				if (_scrape.On)
					_scrape.SetType(kind);
				break;
			case ScrapeAction.Stop:
				_scrape.Stop();
				break;
		}
	}

	// Recolocación (sonido-5, 9): gas, boost y unl a 0 al momento, sin retenidos; el núcleo 2, sin bajada ni frenada; se
	// cortan sin sonido el golpe, su eco, su pop, el tsik, la cola del boost, el aterrizaje, los golpes de choque y el roce, y no salta otro al seguir pisando; brS a 0
	public void ResetDrive()
	{
		_tail.Stop();
		_landing.Stop();
		_hitBarrier.Stop();
		_hitShips.Stop();
		_scrape.Silence();
		_mouth.Stop();
		_spinAir.Reset();
		_fire.Reset();
		_wake.Reset();
		_burst.Stop();
		_hover?.Reset();
		_tailPending = false;
		Gas = 0;
		Boost = 0;
		Unload = 0;
		_hold.Reset();
		_antiGrav.Reset();
		_gasKick.Reset();
		_kick.Stop();
		_pujj.Clear();
		_signature.Reset();
		BrakeStrength = 0;
		_previousGas = _previousBrake = false;
	}

	// El roce de este bloque en _scrapeBlock, con los G de la receta
	private void MixScrape(int n, EngineRecipe r)
	{
		_scrape.WallG = r.ScrapeG[0];
		_scrape.SideG = r.ScrapeG[1];
		_scrape.RearG = r.ScrapeG[2];
		_scrape.Mix(_scrapeBlock, 0, n);
	}

	public void Mix(float[] output, int frames)
	{
		int offset = 0;
		TunnelSent = false;
		while (offset < frames)
		{
			int n = Math.Min(EngineSynth.BlockSize, frames - offset);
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
		double top = TopKmh > 0f ? TopKmh : EngineRecipe.ReferenceTopKmh;
		double v = Math.Max(0, SpeedRatio) * top;

		// Conducción (sonido-5, 2.3), también en silencio: gas y freno retenidos, g, b, unl y S
		_hold.Update(dt, Accelerate || BoostActive, Brake, GasHold, BrakeHold);
		bool gon = _hold.Gas, brake = _hold.Brake;
		double gas = gon ? 1 : 0, bst = BoostActive ? 1 : 0;
		Gas = Follow(Gas, gas, gas > Gas ? GasRise : GasFall, dt);
		Boost = Follow(Boost, bst, bst > Boost ? BoostRise : BoostFall, dt);
		Unload = Follow(Unload, gon ? 0 : 1, gon ? 0.08 : 0.25, dt);
		S = Follow(S, Math.Max(0, SpeedRatio), 0.03, dt);
		// Fuerza de frenada (2.3), la del quejido de HAMMER
		double sNow = Math.Max(0, SpeedRatio);
		double brT = brake && sNow > 0.02 ? 1 : 0;
		BrakeStrength = Follow(BrakeStrength, brT, brT > BrakeStrength ? 0.12 : 0.25, dt);
		double g = Gas, b = Boost, v2 = S * top;
		// Tono (2.4): el de tu nave, con el bajón al soltar
		GasBrakeSettings gb = GasBrake;
		PitchDip = gb.RevDip ? CoreMath.RevDip(Unload, v, top, gb.RevDipAmount) : 1;
		RateTarget = CoreMath.PitchRate(v, top, g, b, r) * PitchDip;

		Silent = Distance > SilenceDistance;

		// Túnel (sonido-9, 3.2 y 4.1): u también avanza en silencio; los graves, siempre puestos (a 0 dB no cambian nada)
		_tunnelU = Follow(_tunnelU, TunnelInside, EngineSynth.TunnelTau, dt);
		if (TunnelInside <= 0 && _tunnelU < EngineSynth.TunnelSnap)
			_tunnelU = 0;
		_tunnelShelf.Set(r.TunnelBassFreq, r.TunnelBass * _tunnelU);
		_tunnelLandShelf.Set(r.TunnelBassFreq, r.TunnelBass * _tunnelU);
		float[] send = TunnelSend;
		if (Silent)
		{
			// Lejos no manda nada (4.3) ni suena el golpe de boca
			TunnelSendGain = 0;
			_mouth.Stop();
			if (send != null)
				Array.Clear(send, offset, n);
		}

		// Tsik de BLADE (5.1): al soltar con S > 0,2 y al empezar a frenar con S > 0,1, con el gas y el freno retenidos; lejos
		// (o con la capa a 0) no salta, y el que sonaba se corta. Las demás naves no lo tienen (TriggerTsik no hace nada)
		if (!Silent && EventsLayer > 0)
		{
			double evt = CoreFactor * EventsLayer * r.SigEvents, uNow = Math.Min(1, sNow);
			if (_previousGas && !gon && sNow > 0.2)
				_signature.TriggerTsik(uNow, evt);
			if (brake && !_previousBrake && sNow > 0.1)
				_signature.TriggerTsik(uNow, evt);
		}
		else if (_signature.TsikActive)
			_signature.Reset();
		_previousGas = gon;
		_previousBrake = brake;

		// Golpe al retomar el gas (sonido-5, 4): las reglas de tu nave (GasKick), con el gas retenido; avanzan también en
		// silencio. Lejos (o con la capa a 0) no empieza ninguno, y el que sonaba se corta sin pop
		_gasKick.Update((float)dt, gon, BoostActive, (float)v, gb);
		bool kickVoice = !Silent && KickLayer > 0;
		if (!kickVoice)
		{
			if (_kick.Active || _kick.EchoActive)
				_kick.Stop();
			_pujj.Clear();
		}
		else if (_gasKick.HasStart)
		{
			bool boost = _gasKick.StartIsBoost;
			_kick.Start(RateTarget, CoreCutoff, boost ? gb.KickBoostDuration : 1, boost ? gb.KickBoostPitch : 1, gb);
		}
		else if (_gasKick.HasCut)
			_kick.Cut();
		// El pop del pico (4.3): el «pujj» de tu nave, solo si este golpe suena
		if (kickVoice && _gasKick.HasPop && _kick.Active)
			_pujj.Trigger(0.7 * 1.6 * gb.KickVolume * gb.PopVolume, 1.3, gb.PopPitch);

		if (Silent)
		{
			// Lejos no hay cola: ni empieza ni sigue la que sonaba (sonido-6, 5)
			_tailPending = false;
			if (_tail.Active)
				_tail.Stop();
			_landing.Stop();   // ni el aterrizaje (sonido-7, 5)
			// Sin voces: el núcleo 2 y la firma solo avanzan sus suavizados (con volumen 0 no calculan la voz)
			double farFac = ScaledDoppler(Doppler, DopplerAmount);
			_antiGrav.Block(n, v2, top, g, gon, brake, RateTarget * Detune * farFac, false, 0, r);
			_signature.Block(n, v2, top, g, RateTarget * Detune * farFac, BrakeStrength, 0, 0, farFac, r);
			// Ni golpes de choque; el roce que sonaba se suelta y se apaga sin clic (sonido-8, 6), por su camino de siempre
			_hitBarrier.Stop();
			_hitShips.Stop();
			if (_wall.Active || _wall.Gain > 0)
				_wall.Reset();   // ni soplido de muros (sonido-10, 6)
			if (_spinAir.Active)
				_spinAir.Reset();   // ni aire del trompo
			if (_fire.Active)
				_fire.Reset();   // ni fuego
			if (_wake.Active)
				_wake.Reset();   // ni rastro
			_burst.Stop();   // ni explosiones
			if (EngineOff)
			{
				_engineLevel = 0;
				_destroyed?.Silence();   // ni la chatarra
			}
			if (_kerb.Active || _kerb.L > 0)
				_kerb.Reset();   // ni pianos (15.2.4)
			if (_hover != null && _hover.Active)
				_hover.Reset();   // ni idle
			if (!_scrape.Active)
			{
				_landingWas = false;
				Array.Clear(buf, offset, n);
				return;
			}
			_scrape.Stop();
			MixScrape(n, r);
			double fadeGain = r.ScrapeVolume * CollisionFactor * LandingDistanceGain(Distance, Reach, LandingFar) * Master;
			double fadeCabin = 1 - (1 - CabinVolume) * Cabin;
			for (int i = 0; i < n; i++)
				buf[offset + i] = (float)(_landCabLP.Process(_landDistLP.Process(_scrapeBlock[i] * fadeGain)) * fadeCabin);
			return;
		}

		// Núcleo (4.1 y 4.4): tono, filtro y ganancia, sin bamboleo; la cabina la pone el final de la cadena
		Rate = Follow(Rate, RateTarget, 0.09, dt);
		CoreCutoff = Follow(CoreCutoff, CoreMath.Cutoff(_core.Core, g, b, false, r), 0.05, dt);
		// Ralentí y conjunto: el ralentí baja solo el motor; el conjunto, también el soplido
		Idle = Follow(Idle, IdleGain(Math.Max(0, SpeedRatio), IdleLevel, IdleSpeed), 0.15, dt);
		double gr0 = Group;
		Group = Follow(Group, Math.Clamp(GroupTarget, 0f, 1f), 0.15, dt);
		double grStep = (Group - gr0) / n;
		double g0 = _coreGain;
		// Difuminado en punta (el de tu nave, que el boost quita): núcleo y empuje
		TopFade = CoreMath.TopFade(v, top, b, r);
		double coreLayer = CoreLayer;
		bool coreOn = coreLayer > 0;
		if (coreOn)
			_coreGain = Follow(_coreGain, CoreFactor * coreLayer * CoreMath.Gain(TopFade, g, b, false), 0.03, dt);
		else
			_coreGain = g0 = 0;
		double coreStep = (_coreGain - g0) / n;

		Cabin = Follow(Cabin, Cockpit ? 1 : 0, 0.08, dt);
		Doppler += (DopplerTarget - Doppler) * Math.Min(1, 12 * dt);
		double fac = ScaledDoppler(Doppler, DopplerAmount);
		Cutoff = Follow(Cutoff, RivalSoundMath.DistanceCutoff(Distance), 0.05, dt);
		WhooshFrequency = Follow(WhooshFrequency, 900 * fac, 0.05, dt);
		Whoosh = Follow(Whoosh, RivalSoundMath.WhooshGain(RelativeSpeed, Distance), 0.03, dt);
		ThrustFrequency = Follow(ThrustFrequency, 900 + 1400 * (v / top) + 800 * b, 0.05, dt);
		// Soplido de muros (sonido-10, 6): su gap, su punta, su Doppler y el volumen de tu cámara × rwall; mono, antes de los
		// graves, la distancia, la cabina y el tanh, y con su envío al eco
		_wall.Update(v, top, WallDistance, 1, Cabin, fac, WallLayer, r.Wall);
		bool walling = _wall.Mix(_wallBlock, 0, n);
		// Aire del trompo (naves-12-choques, 10.2): con su Doppler, por el mismo camino
		_spinAir.Update(SpinAirSpeed, SpinAirSide, SpinAirAmount, fac, r.SpinAirVolume);
		bool spinning = _spinAir.Mix(_spinAirBlock, 0, n);
		// Fuego del daño 3 (naves-13-destruccion, 9): con su Doppler, por el mismo camino
		double steady = EngineOff ? SteadyGain(Distance, Reach, LandingFar) : 1;
		_fire.Update(FireAmount * steady, fac);
		bool burning = _fire.Mix(_fireBlock, 0, n);
		// Rastro y explosiones (naves-10-rastro, 8): por el mismo camino, con el volumen de tu cámara
		_wake.Update(WakeIntensity, WakeWater, WakeWet, WakeSoundSettings.RivalWake * r.Wake.Wake(Cabin));
		bool waking = _wake.Mix(_wakeBlock, 0, n);
		bool bursting = _burst.Mix(_burstBlock, 0, n, WakeSoundSettings.RivalBurst * r.Wake.Burst(Cabin));
		bool scrap = false;
		if (EngineOff && _destroyed != null)
		{
			_destroyed.SetRival(_dragSpeed, _stoppedTime, steady);
			scrap = _destroyed.Mix(_destroyedBlock, 0, n, r);
		}
		// Pianos (15.2.4): su hit, su punta, su Doppler y el volumen de tu cámara × rkerb; mono, por el mismo camino
		bool kerbing = false;
		if (KerbLayer > 0)
		{
			KerbRumbleSettings ks = r.Kerb;
			_kerb.Update(v, top, KerbHit, fac, KerbRumbleVoice.Volume(Cabin, ks) * KerbLayer, 0, ks);
			kerbing = _kerb.Mix(_kerbBlock, 0, n);
		}
		else if (_kerb.Active || _kerb.L > 0)
			_kerb.Reset();

		// Idle (naves-7-idle 6.3): con su Doppler; mono, por el mismo camino. En marcha no calcula nada
		bool hovering = false;
		if (HoverLayer > 0 && _hover != null)
			hovering = _hover.Mix(_hoverBlock, 0, n, r.Idle, fac, HoverLayer);
		else if (_hover != null && _hover.Active)
			_hover.Reset();

		_core.SetRate(Rate * Detune * fac, 0);
		// Golpe (4.4): su tono, × el desafinado y el Doppler de cada bloque; va antes que el núcleo 2 por su espera (4.5)
		_kick.Block(n, Detune * fac);
		_pujj.Block(n);
		bool kicking = _kick.Active || _kick.EchoActive || _pujj.Active > 0;
		double kickGain = KickGain;
		// Núcleo 2 (sonido-5, 3): el objetivo de tono con el desafinado y el Doppler, sin cabina, × 0,87 y su capa
		double agVolume = AntiGravLayer > 0 ? CoreFactor * AntiGravLayer : 0;
		_antiGrav.Block(n, v2, top, g, gon, brake, RateTarget * Detune * fac, false, agVolume, r, _kick.Duck);
		// Firma (5): su nota con el desafinado y el Doppler, × 0,87 y su capa; el quejido (5.2), con su capa y el Doppler
		double sigVolume = SignatureLayer > 0 ? CoreFactor * SignatureLayer : 0;
		double evVolume = EventsLayer > 0 ? CoreFactor * EventsLayer : 0;
		bool signing = sigVolume > 0 || evVolume > 0;
		if (signing)
			_signature.Block(n, v2, top, g, RateTarget * Detune * fac, BrakeStrength, sigVolume, evVolume, fac, r);
		// Cola del boost (sonido-6, 5): la de su nave, × TailFactor, con el tono × desafinado y el Doppler al disparar, que
		// quedan fijos; pasa por la distancia y la cabina como lo demás
		if (_tailPending)
		{
			_tailPending = false;
			if (TailFactor > 0)
				_tail.Start(_core.Core, RateTarget * Detune, fac, _tailFull, r, TailFactor);
		}
		if (TailFactor <= 0 && _tail.Active)
			_tail.Stop();
		_tail.Block(n);
		bool tailing = _tail.Active;
		if (LandingFactor <= 0)
			_landing.Stop();
		if (CollisionFactor <= 0)
		{
			_hitBarrier.Stop();
			_hitShips.Stop();
			_scrape.Silence();
		}
		// Golpes de choque y roce (sonido-8, 6): por el mismo camino que el aterrizaje
		bool hits = _hitBarrier.Active || _hitShips.Active;
		bool scraping = _scrape.Active;
		if (scraping)
			MixScrape(n, r);
		double scrapeVolume = r.ScrapeVolume * CollisionFactor;
		bool mouth = _mouth.Active;
		bool landing = _landing.Active || hits || scraping || mouth || scrap;
		// El aterrizaje va aparte del tanh (decisión del usuario: con él, subirlo apenas se oía, el tanh se comía la ganancia):
		// por su propia copia del filtro de distancia y de la cabina, × la ganancia de lejos, y se suma a la salida
		double landingGain = landing ? LandingDistanceGain(Distance, Reach, LandingFar) * Master : 0;
		if (landing && !_landingWas)
		{
			_landDistLP.Clear();
			_landCabLP.Clear();
			_tunnelLandShelf.Clear();
		}
		_landingWas = landing;

		_coreLP.Set(BiquadType.LowPass, CoreCutoff, 1.07, 0, sr);
		_thrBP.Set(BiquadType.BandPass, ThrustFrequency, 0.8, 0, sr);
		_distLP.Set(BiquadType.LowPass, Cutoff, 0.707, 0, sr);
		_whooshBP.Set(BiquadType.BandPass, WhooshFrequency, 0.7, 0, sr);
		_cabLP.Set(BiquadType.LowPass, 18000 * Math.Pow(CabinCutoff / 18000, Cabin), 0.707, 0, sr);
		if (landing)
		{
			_landDistLP.Set(BiquadType.LowPass, Cutoff, 0.707, 0, sr);
			_landCabLP.Set(BiquadType.LowPass, 18000 * Math.Pow(CabinCutoff / 18000, Cabin), 0.707, 0, sr);
		}
		double cabinGain = 1 - (1 - CabinVolume) * Cabin;
		double thG = ThrustGain * ThrustLayer * g * TopFade, whoosh = Whoosh * PassLayer, master = Master, idle = Idle;
		// Envío al eco del túnel (sonido-9, 4.1 y 4.3): × u × factor de cabina × la atenuación de su reproductor 3D × el
		// volumen de los rivales; lo de fuera del tanh ya lleva el master, así que va × sendGain / master
		double sendGain = send == null ? 0 : _tunnelU * (1 + (r.TunnelCabin - 1) * Cabin)
			* RivalSoundMath.PlayerAttenuation(Distance, Reach) * TunnelSendVolume;
		TunnelSendGain = sendGain;
		if (sendGain > 0)
			TunnelSent = true;
		double landSend = master > 0 ? sendGain / master : 0;
		double engineStep = EngineOff ? 1 / (EngineSynth.EngineOffTime * sr) : 0;

		for (int i = 0; i < n; i++)
		{
			double w = _rng.NextSigned();
			double e = coreOn ? _coreLP.Process(_core.Sample()) * (g0 + coreStep * (i + 1)) : 0;
			if (thG > 0.0005)
				e += _thrBP.Process(0.5 * w) * thG;

			// El ralentí baja el núcleo y el empuje; el núcleo 2 ya calla parado, y el golpe es el arranque
			double x = e * idle + _antiGrav.Sample(i);
			if (signing)
				x += _signature.Sample(i);
			if (kicking)
				x += (_kick.Sample(i) + _pujj.Sample()) * kickGain;
			if (tailing)
				x += _tail.Sample();
			if (engineStep > 0)
			{
				_engineLevel = Math.Max(0, _engineLevel - engineStep);
				x *= _engineLevel * _engineLevel;
			}
			if (walling)
				x += _wallBlock[i];
			if (spinning)
				x += _spinAirBlock[i];
			if (burning && !scrap)
				x += _fireBlock[i];
			if (waking)
				x += _wakeBlock[i];
			if (bursting)
				x += _burstBlock[i];
			if (kerbing)
				x += _kerbBlock[i];
			if (hovering)
				x += engineStep > 0 ? _hoverBlock[i] * _engineLevel * _engineLevel : _hoverBlock[i];
			x = _tunnelShelf.Process(x);
			double m = _distLP.Process(x);
			if (whoosh > 0.0005)
			{
				double wh = _whooshBP.Process(_rng.NextSigned()) * whoosh;
				if (engineStep > 0)
					wh *= _engineLevel * _engineLevel;
				m += wh;
				x += wh;   // el soplido también va al eco (x ya no se usa para lo de siempre)
			}
			m = _cabLP.Process(m) * cabinGain * (gr0 + grStep * (i + 1));
			double y = Math.Tanh(m * master);
			double sent = x * sendGain;
			if (landing)
			{
				double land = _landing.Sample();
				if (hits)
					land += _hitBarrier.Sample() + _hitShips.Sample();
				if (scraping)
					land += _scrapeBlock[i] * scrapeVolume;
				if (mouth)
					land += _mouth.Sample();
				if (scrap)
					land += _destroyedBlock[i] + (burning ? _fireBlock[i] : 0);
				double lg = _tunnelLandShelf.Process(land * landingGain);
				y += _landCabLP.Process(_landDistLP.Process(lg)) * cabinGain;
				sent += lg * landSend;
			}
			if (send != null)
				send[offset + i] = (float)sent;
			buf[offset + i] = (float)y;
		}
	}
}
