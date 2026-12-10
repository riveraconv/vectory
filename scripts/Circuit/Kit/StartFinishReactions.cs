using System;
using Vectory.Records;

namespace Vectory.Circuit;

// Destello de una pieza (spec docs/circuito-meta-salida.md, 2.3): f = (1 − t / d)² durante d s desde el disparo y 0
// después; dispararlo a mitad lo reinicia. Con el reloj de carrera (en pausa no se avanza). Lógica pura.
public sealed class KitFlash
{
	private double _t = double.MaxValue;

	public double Duration { get; set; }

	public KitFlash(double duration)
	{
		Duration = duration;
	}

	public double Value
	{
		get
		{
			if (Duration <= 0 || _t >= Duration)
				return 0;
			double x = 1 - _t / Duration;
			return x * x;
		}
	}

	public bool Active => Duration > 0 && _t < Duration;

	public void Trigger() => _t = 0;

	public void Update(double delta)
	{
		if (_t < double.MaxValue && delta > 0)
			_t += delta;
	}
}

// Cuenta en el marcador de la meta (4.3): antes de la primera luz READY; con n luces el número n.º de la cuenta (5…1);
// en el GO, un destello de GoTime s y después el contenido de carrera. Sin secuencia (TIME TRIAL), contenido de carrera.
public enum BoardMode { Race, Ready, Number, Go }

public readonly struct BoardCountdown
{
	public readonly BoardMode Mode;
	public readonly int Number;     // con Number: 5…1
	public readonly double GoFlash; // con Go: el destello g (1 → 0)

	public BoardCountdown(BoardMode mode, int number, double goFlash)
	{
		Mode = mode;
		Number = number;
		GoFlash = goFlash;
	}

	// lightsOn: luces encendidas (0 antes de la primera y desde el GO); sinceGo: s desde el GO (< 0 antes)
	public static BoardCountdown Of(bool hasSequence, int lightsOn, int lightCount, double sinceGo, double goTime)
	{
		if (!hasSequence)
			return new BoardCountdown(BoardMode.Race, 0, 0);
		if (sinceGo >= 0)
		{
			if (sinceGo >= goTime || goTime <= 0)
				return new BoardCountdown(BoardMode.Race, 0, 0);
			double x = 1 - sinceGo / goTime;
			return new BoardCountdown(BoardMode.Go, 0, x * x);
		}
		if (lightsOn <= 0)
			return new BoardCountdown(BoardMode.Ready, 0, 0);
		return new BoardCountdown(BoardMode.Number, lightCount + 1 - lightsOn, 0);
	}
}

// El campo de fuerza en el GO (5.3), con t = s desde el GO: brillo × Boost los primeros BoostTime s; se deshace de
// arriba abajo en DissolveTime s (solo se ve donde v < Cut, con una línea brillante en el corte) y queda oculto; la
// línea del emisor se apaga en EmitterFadeTime s. Antes del GO (t < 0), entero y sin línea.
public readonly struct GridFieldGo
{
	public const float BoostTime = 0.08f;
	public const float BoostGain = 2.3f;

	public readonly float Cut;          // 1 entero … 0 deshecho
	public readonly bool Line;          // la línea del corte se ve
	public readonly float Boost;        // × el brillo
	public readonly bool Visible;
	public readonly float EmitterLight; // 1 … 0

	private GridFieldGo(float cut, bool line, float boost, bool visible, float emitter)
	{
		Cut = cut;
		Line = line;
		Boost = boost;
		Visible = visible;
		EmitterLight = emitter;
	}

	public static GridFieldGo At(double sinceGo, float dissolveTime, float emitterFadeTime)
	{
		if (sinceGo < 0)
			return new GridFieldGo(1f, false, 1f, true, 1f);
		float t = (float)sinceGo;
		float k = dissolveTime > 0 ? Math.Min(1f, t / dissolveTime) : 1f;
		float emitter = emitterFadeTime > 0 ? Math.Max(0f, 1f - t / emitterFadeTime) : 0f;
		return new GridFieldGo(1f - k, k < 1f, t < BoostTime ? BoostGain : 1f, k < 1f, emitter);
	}
}

// Paso de una nave por un pórtico de checkpoint (6.3): quién es, el sector que acaba de cerrar y la diferencia con su
// mejor tiempo en ese sector (o su tiempo, si aún no tenía mejor). Visible ShowTime s: aparece en FadeIn s y se
// desvanece en los últimos FadeOut s; otro paso lo sustituye. Los textos se hacen al pasar, no cada frame.
public enum PassBig { Better, Worse, Time }

public sealed class CheckpointPassModel
{
	public const float FadeIn = 0.1f;
	public const float FadeOut = 0.3f;
	public const string You = "YOU";

	private double _t = double.MaxValue;
	private float _alpha;

	public float ShowTime { get; set; }
	public bool IsPlayer { get; private set; }
	public string Who { get; private set; } = "";
	public string Sector { get; private set; } = "";
	public string Big { get; private set; } = "";
	public PassBig BigKind { get; private set; }
	public string Label => BigKind == PassBig.Better ? "BETTER" : BigKind == PassBig.Worse ? "WORSE" : "";
	public float Alpha => _alpha;
	public bool Showing => _alpha > 0f;

	public CheckpointPassModel(float showTime = 5f)
	{
		ShowTime = showTime;
	}

	// sectorIndex en base 0 (S1…); previousBest: el mejor de esa nave en ese sector antes de este (null, ninguno)
	public void Pass(bool isPlayer, string nickname, int sectorIndex, double time, double? previousBest)
	{
		IsPlayer = isPlayer;
		Who = isPlayer ? You : (nickname ?? "").ToUpperInvariant();
		SectorTimeText text = SectorTimeText.Build(sectorIndex, time, previousBest);
		Sector = text.Label;
		if (text.HasDelta)
		{
			Big = text.Delta;
			BigKind = text.IsBetter ? PassBig.Better : PassBig.Worse;
		}
		else
		{
			Big = text.Time;
			BigKind = PassBig.Time;
		}
		_t = 0;
	}

	// Avanza; devuelve true si cambia lo que se ve (la opacidad o el final)
	public bool Update(double delta)
	{
		if (_t == double.MaxValue)
			return false;
		if (delta > 0)
			_t += delta;
		float alpha = AlphaAt(_t, ShowTime);
		if (alpha <= 0f)
			_t = double.MaxValue;
		bool changed = alpha != _alpha;
		_alpha = alpha;
		return changed;
	}

	public static float AlphaAt(double t, float showTime)
	{
		if (t < 0 || t >= showTime)
			return 0f;
		if (t < FadeIn)
			return (float)(t / FadeIn);
		double left = showTime - t;
		return left < FadeOut ? (float)(left / FadeOut) : 1f;
	}
}

// Sonidos de la meta para tu nave (3.5 y 3.6): el soplo en cada paso bajo la meta (también el primero) y el arpegio
// solo si el cruce termina una vuelta (el primer cruce tras la salida no la termina), ArpeggioDelay s después del soplo
public sealed class FinishCrossCue
{
	public const double ArpeggioDelay = 0.05;

	private bool _whoosh, _arpeggio;

	public void LineCrossed() => _whoosh = true;

	public void LapCompleted() => _arpeggio = true;

	public void Take(out bool whoosh, out bool arpeggio)
	{
		whoosh = _whoosh;
		arpeggio = _arpeggio;
		_whoosh = _arpeggio = false;
	}
}

// Ánimos holográficos de la meta (decisión del usuario, en lugar del destello blanco de 3.4): al cruzar la meta un rival
// sale bajo el brazo un mensaje grande sorteado (nunca el mismo dos veces seguidas), con su color, y la torre destella
// en ese color; cada cruce lo sustituye. Visible ShowTime s: aparece en FadeIn s y se desvanece en los últimos FadeOut s.
// Tu cruce no saca mensaje: la torre destella en naranja, más suave (Main). Sin Godot: el color es un índice de Colors.
public enum CheerColor { Cyan, Orange, Magenta, Blue }

public sealed class FinishCheerModel
{
	public const float FadeIn = 0.08f;
	public const float FadeOut = 0.5f;

	public static readonly string[] Messages = { "LET'S GO!!", "FASTER!!", "GO GO GO!!", "CHEER UP", "DON'T GIVE UP!" };
	public static readonly CheerColor[] Colors =
		{ CheerColor.Cyan, CheerColor.Orange, CheerColor.Magenta, CheerColor.Blue, CheerColor.Cyan };

	private readonly Random _rng;
	private double _t = double.MaxValue;

	public float ShowTime { get; set; }
	public int Message { get; private set; } = -1;   // índice en Messages (−1 sin ninguno todavía)
	public CheerColor Color => Message >= 0 ? Colors[Message] : CheerColor.Cyan;
	public float Alpha { get; private set; }

	public FinishCheerModel(float showTime = 2.5f, int seed = 1)
	{
		ShowTime = showTime;
		_rng = new Random(seed);
	}

	// Un rival cruza la meta: otro mensaje, distinto del anterior
	public void Cross()
	{
		int next = _rng.Next(Messages.Length - (Message >= 0 ? 1 : 0));
		if (Message >= 0 && next >= Message)
			next++;
		Message = next;
		_t = 0;
	}

	public void Update(double delta)
	{
		if (_t == double.MaxValue)
			return;
		if (delta > 0)
			_t += delta;
		Alpha = AlphaAt(_t, ShowTime);
		if (Alpha <= 0f)
			_t = double.MaxValue;
	}

	public static float AlphaAt(double t, float showTime)
	{
		if (t < 0 || t >= showTime)
			return 0f;
		if (t < FadeIn)
			return (float)(t / FadeIn);
		double left = showTime - t;
		return left < FadeOut ? (float)(left / FadeOut) : 1f;
	}
}
