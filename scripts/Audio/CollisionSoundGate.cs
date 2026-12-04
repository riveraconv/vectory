using System;
using Vectory.Circuit;

namespace Vectory.Audio;

// Qué hacer con un golpe que llega (CollisionSoundGate): si suena, en qué nave, y hasta dos voces de golpe que se cortan
// con un fundido de 5 ms (la del rival más lejano si el tope está lleno, o el medio de otra nave al llegar un fuerte).
// CutShip / CutShip2 −1: ninguna
public readonly record struct HitSoundDecision(bool Play, int Ship, HitSoundKind Kind, HitSoundLevel Level,
	int CutShip = -1, HitSoundKind CutKind = HitSoundKind.Barrier, int CutShip2 = -1, HitSoundKind CutKind2 = HitSoundKind.Ships)
{
	public static readonly HitSoundDecision Silent = new(false, -1, HitSoundKind.Barrier, HitSoundLevel.Medium);
}

// Golpes sin metralleta (spec docs/sonido-8-choques.md, 5; solo sonido, no toca la espera de 0,3 s, el daño ni los
// efectos). Recibe los golpes que cuentan, con el tiempo del juego (sin avanzar en pausa), y decide:
// 1. un golpe por nave y tipo cada HitCooldown s (barrera y naves, cada uno su ventana), contado desde el que sonó;
// 2. dentro de la ventana, un fuerte tras un medio sí suena (el medio se corta) y la ventana empieza de nuevo;
// 3. un golpe entre naves suena una vez: en tu nave si está en la pareja; entre dos rivales, en la que embiste (o la de
//    menor id si es mutuo). La ventana cuenta para las dos;
// 5. como mucho MaxVoices golpes sonando entre todas: el tuyo sustituye al del rival más lejano; el de un rival, al más
//    lejano si este está más lejos; si no, no suena (ni abre ventana).
// Un golpe nuevo en una nave cuyo golpe del mismo tipo aún suena va a la misma voz (la voz funde el viejo). Una voz deja
// de contar al acabar su búfer. Y el roce (4.3 y 5.4, Scrape): no se reinicia con avisos repetidos; si el contacto
// parpadea, espera ScrapeHold s desde el último aviso antes de apagarse, y si vuelve en ese rato sigue sin clic; si cambia
// de tipo sonando, se cambia sin apagar. Ids de 0 a maxShips − 1 (los demás se ignoran). Sin basura. Lógica pura.
public sealed class CollisionSoundGate
{
	public const double DefaultHitCooldown = 0.6;
	public const int DefaultMaxVoices = 4;
	public const double DefaultScrapeHold = 0.15;

	private struct ScrapeState
	{
		public bool On;
		public ScrapeSoundKind Kind;
		public double Last;   // tiempo del último aviso de roce
	}

	private readonly ScrapeState[] _scrapes;
	public double ScrapeHold = DefaultScrapeHold;

	private struct Window
	{
		public double Until;
		public HitSoundLevel Level;
		public int Owner;   // la nave en la que sonó
	}

	private struct Voice
	{
		public bool On;
		public int Ship;
		public HitSoundKind Kind;
		public double End;
		public double Distance;
	}

	private readonly Window[] _windows;   // [nave · 2 + tipo]
	private readonly Voice[] _voices;
	private readonly int _ships;

	public double HitCooldown = DefaultHitCooldown;
	public int MaxVoices = DefaultMaxVoices;   // hasta voiceCapacity
	public int PlayerId;

	public CollisionSoundGate(int maxShips = 16, int voiceCapacity = 16)
	{
		_ships = maxShips;
		_windows = new Window[maxShips * 2];
		_voices = new Voice[voiceCapacity];
		_scrapes = new ScrapeState[maxShips];
		Clear();
	}

	// El roce de una nave en este paso: kind, el que roza ahora (barrera antes que naves, lo decide quien llama), o None
	// si no roza. Devuelve qué hacer con su voz de roce
	public ScrapeAction Scrape(int ship, ScrapeSoundKind kind, double time)
	{
		if (!Valid(ship))
			return ScrapeAction.None;
		ref ScrapeState s = ref _scrapes[ship];
		if (kind != ScrapeSoundKind.None)
		{
			s.Last = time;
			if (!s.On)
			{
				s.On = true;
				s.Kind = kind;
				return ScrapeAction.Start;
			}
			if (kind != s.Kind)
			{
				s.Kind = kind;
				return ScrapeAction.SetType;
			}
			return ScrapeAction.None;
		}
		if (s.On && time - s.Last >= ScrapeHold - 1e-9)
		{
			s.On = false;
			return ScrapeAction.Stop;
		}
		return ScrapeAction.None;
	}

	// El tipo de roce que suena en una nave (None si no suena)
	public ScrapeSoundKind ScrapeKind(int ship) => Valid(ship) && _scrapes[ship].On ? _scrapes[ship].Kind : ScrapeSoundKind.None;

	// El nivel que suena de un aviso de choque: solo los golpes medios y fuertes que cuentan (5.7: uno dentro de la espera
	// de 0,3 s llega como roce o sin IsNewImpact, y no suena)
	public static bool TryLevel(bool isNewImpact, ImpactLevel level, out HitSoundLevel sound)
	{
		sound = level == ImpactLevel.Strong ? HitSoundLevel.Strong : HitSoundLevel.Medium;
		return isNewImpact && level != ImpactLevel.Graze;
	}

	// Golpes que suenan ahora, para las pruebas
	public int Sounding(double time)
	{
		int c = 0;
		for (int i = 0; i < _voices.Length; i++)
			if (_voices[i].On && _voices[i].End > time)
				c++;
		return c;
	}

	// Golpe contra la barrera de una nave a distance m de tu nave
	public HitSoundDecision Barrier(int ship, HitSoundLevel level, double time, double distance)
	{
		if (!Valid(ship))
			return HitSoundDecision.Silent;
		int w = ship * 2 + (int)HitSoundKind.Barrier;
		// Dentro de la ventana solo pasa un fuerte tras un medio; el medio suena en la misma voz, que lo funde
		if (time < _windows[w].Until && (level != HitSoundLevel.Strong || _windows[w].Level != HitSoundLevel.Medium))
			return HitSoundDecision.Silent;
		if (!TakeVoice(ship, HitSoundKind.Barrier, level, time, distance, out int cut, out HitSoundKind cutKind))
			return HitSoundDecision.Silent;
		Open(w, level, time, ship);
		return new HitSoundDecision(true, ship, HitSoundKind.Barrier, level, cut, cutKind);
	}

	// Golpe entre las naves a y b; rammer: la que embiste (−1 si es mutuo); distanceA / distanceB: a tu nave
	public HitSoundDecision Ships(int a, int b, int rammer, HitSoundLevel level, double time, double distanceA, double distanceB)
	{
		if (!Valid(a) || !Valid(b))
			return HitSoundDecision.Silent;
		int owner = a == PlayerId || b == PlayerId ? PlayerId : rammer == a || rammer == b ? rammer : Math.Min(a, b);
		double distance = owner == a ? distanceA : distanceB;
		int wa = a * 2 + (int)HitSoundKind.Ships, wb = b * 2 + (int)HitSoundKind.Ships;
		bool openA = time < _windows[wa].Until, openB = time < _windows[wb].Until;
		int cut2 = -1, cut3 = -1;
		if (openA || openB)
		{
			// Dentro de una ventana solo pasa un fuerte, y solo si lo que sonó en todas las abiertas fue un medio
			if (level != HitSoundLevel.Strong || (openA && _windows[wa].Level != HitSoundLevel.Medium)
				|| (openB && _windows[wb].Level != HitSoundLevel.Medium))
				return HitSoundDecision.Silent;
			// El medio que sonó en otra nave se corta (en la misma, lo funde la voz)
			if (openA && _windows[wa].Owner != owner)
				cut2 = _windows[wa].Owner;
			if (openB && _windows[wb].Owner != owner && _windows[wb].Owner != cut2)
				cut3 = _windows[wb].Owner;
		}
		if (!TakeVoice(owner, HitSoundKind.Ships, level, time, distance, out int cut, out HitSoundKind cutKind))
			return HitSoundDecision.Silent;
		if (cut2 >= 0)
			Release(cut2, HitSoundKind.Ships);
		if (cut3 >= 0)
			Release(cut3, HitSoundKind.Ships);
		Open(wa, level, time, owner);
		Open(wb, level, time, owner);
		// Hasta dos cortes: el del tope y el de un medio en otra nave (rara vez los tres a la vez; el tercero acaba solo)
		if (cut < 0)
			return new HitSoundDecision(true, owner, HitSoundKind.Ships, level, cut2, HitSoundKind.Ships, cut3, HitSoundKind.Ships);
		return new HitSoundDecision(true, owner, HitSoundKind.Ships, level, cut, cutKind, cut2 >= 0 ? cut2 : cut3, HitSoundKind.Ships);
	}

	// Recolocación: su ventana a 0 y sus golpes y su roce dejan de sonar (quien lo usa los corta sin sonido)
	public void ResetShip(int ship)
	{
		if (!Valid(ship))
			return;
		_windows[ship * 2] = new Window { Until = double.NegativeInfinity, Owner = -1 };
		_windows[ship * 2 + 1] = new Window { Until = double.NegativeInfinity, Owner = -1 };
		Release(ship, HitSoundKind.Barrier);
		Release(ship, HitSoundKind.Ships);
		_scrapes[ship] = default;   // y su roce (quien lo usa lo calla sin sonido)
	}

	// Un golpe de esa nave y tipo se ha cortado por otro motivo (F10, fuera de alcance): deja de contar para el tope
	public void Release(int ship, HitSoundKind kind)
	{
		for (int i = 0; i < _voices.Length; i++)
			if (_voices[i].On && _voices[i].Ship == ship && _voices[i].Kind == kind)
				_voices[i].On = false;
	}

	public void Clear()
	{
		for (int i = 0; i < _windows.Length; i++)
			_windows[i] = new Window { Until = double.NegativeInfinity, Owner = -1 };
		Array.Clear(_voices);
		Array.Clear(_scrapes);
	}

	private bool Valid(int ship) => ship >= 0 && ship < _ships;

	private void Open(int w, HitSoundLevel level, double time, int owner)
	{
		_windows[w].Until = time + HitCooldown;
		_windows[w].Level = level;
		_windows[w].Owner = owner;
	}

	// Una voz para el golpe: la que ya tenga esa nave y tipo, una libre o la del rival más lejano (5.5). cut: la nave cuya voz
	// se sustituye (−1 ninguna)
	private bool TakeVoice(int ship, HitSoundKind kind, HitSoundLevel level, double time, double distance, out int cut,
		out HitSoundKind cutKind)
	{
		cut = -1;
		cutKind = HitSoundKind.Barrier;
		int limit = Math.Min(MaxVoices, _voices.Length);
		int same = -1, free = -1, active = 0, farthest = -1;
		for (int i = 0; i < _voices.Length; i++)
		{
			ref Voice v = ref _voices[i];
			if (v.On && v.End <= time)
				v.On = false;
			if (!v.On)
			{
				if (free < 0)
					free = i;
				continue;
			}
			active++;
			if (v.Ship == ship && v.Kind == kind)
				same = i;
			else if (v.Ship != PlayerId && (farthest < 0 || v.Distance > _voices[farthest].Distance))
				farthest = i;
		}
		int slot = same;
		if (slot < 0 && active < limit)
			slot = free;
		if (slot < 0)
		{
			if (farthest < 0 || (ship != PlayerId && _voices[farthest].Distance <= distance))
				return false;
			slot = farthest;
			cut = _voices[slot].Ship;
			cutKind = _voices[slot].Kind;
		}
		_voices[slot] = new Voice
		{
			On = true, Ship = ship, Kind = kind, End = time + CollisionGenerator.Seconds(kind, level), Distance = distance
		};
		return true;
	}
}

// Qué hacer con la voz de roce de una nave (CollisionSoundGate.Scrape)
public enum ScrapeAction
{
	None,      // nada: sigue como estaba
	Start,     // empieza (con clic de entrada)
	SetType,   // cambia de tipo sonando, sin clic
	Stop       // se apaga sin cortar
}
