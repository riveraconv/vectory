using System;
using Vectory.Core;

namespace Vectory.Circuit;

// Ajuste de un texto a su hueco (spec docs/circuito-meta-salida.md, 6.2): empieza al tamaño máximo y baja hasta que cabe
// en el ancho; si al llegar a minFraction del máximo aún no cabe, se estrecha en horizontal lo justo. Nunca se corta ni
// pasa a dos líneas. widthPerSize: el ancho del texto con tamaño 1 (el ancho es proporcional al tamaño)
public readonly struct TextFit
{
	public const float DefaultMinFraction = 0.55f;

	public readonly float Size;
	public readonly float ScaleX;

	public TextFit(float size, float scaleX)
	{
		Size = size;
		ScaleX = scaleX;
	}

	public float Width(float widthPerSize) => widthPerSize * Size * ScaleX;

	public static TextFit Fit(float widthPerSize, float maxSize, float maxWidth, float minFraction = DefaultMinFraction)
	{
		if (widthPerSize <= 0f || maxSize <= 0f || maxWidth <= 0f)
			return new TextFit(Math.Max(0f, maxSize), 1f);
		float size = Math.Min(maxSize, maxWidth / widthPerSize);
		float min = maxSize * Math.Clamp(minFraction, 0f, 1f);
		if (size >= min)
			return new TextFit(size, 1f);
		return new TextFit(min, maxWidth / (widthPerSize * min));
	}
}

// Contenido del marcador de la meta en carrera (3.3), para el jugador: LAP n/total en cian, posición en naranja y LAST
// y BEST con sus tiempos; LAST en naranja durante HighlightTime s tras hacer una vuelta. Los textos solo se rehacen
// cuando cambia algo (Update devuelve true): nada de basura cada frame.
public sealed class StartFinishBoardModel
{
	public const float DefaultHighlightTime = 4f;
	public const string NoTime = "-:--.---";

	private readonly float _highlightTime;
	private int _lap = -1, _laps = int.MinValue, _position = -1;
	private long _lastMs = long.MinValue, _bestMs = long.MinValue;
	private bool _highlight;
	private float _highlightLeft;
	private bool _first = true;

	public string LapText { get; private set; } = "";
	public string PositionText { get; private set; } = "";   // vacío sin posición (TIME TRIAL)
	public string LastText { get; private set; } = NoTime;
	public string BestText { get; private set; } = NoTime;
	public bool LastHighlighted => _highlight;

	public StartFinishBoardModel(float highlightTime = DefaultHighlightTime)
	{
		_highlightTime = highlightTime;
	}

	// lap: la vuelta en la que está (antes de salir, 1); laps: el total (≤ 0, sin límite); position: 1..N (0, ninguna);
	// last y best en s (null, sin tiempo). Una vuelta nueva (last cambia a otro valor) enciende el naranja de LAST
	public bool Update(float delta, int lap, int laps, int position, double? last, double? best)
	{
		bool changed = _first;
		int l = Math.Max(1, lap);
		if (l != _lap || laps != _laps)
		{
			_lap = l;
			_laps = laps;
			LapText = laps > 0 ? $"LAP {Math.Min(l, laps)}/{laps}" : $"LAP {l}";
			changed = true;
		}
		if (position != _position)
		{
			_position = position;
			PositionText = position > 0 ? $"P{position}" : "";
			changed = true;
		}
		long lastMs = Ms(last);
		if (lastMs != _lastMs)
		{
			if (!_first && last.HasValue)
				_highlightLeft = _highlightTime;
			_lastMs = lastMs;
			LastText = last.HasValue ? TimeFormat.Format(last.Value) : NoTime;
			changed = true;
		}
		long bestMs = Ms(best);
		if (bestMs != _bestMs)
		{
			_bestMs = bestMs;
			BestText = best.HasValue ? TimeFormat.Format(best.Value) : NoTime;
			changed = true;
		}
		if (_highlightLeft > 0f)
			_highlightLeft -= delta;
		bool highlight = _highlightLeft > 0f;
		if (highlight != _highlight)
		{
			_highlight = highlight;
			changed = true;
		}
		_first = false;
		return changed;
	}

	private static long Ms(double? t) => t.HasValue ? (long)Math.Round(t.Value * 1000.0) : -1;
}

// Contenido de los carteles laterales del pórtico de checkpoint (6.1, 6.2 y 6.4): nombre del circuito (izquierda) y
// LAP n con la vuelta del jugador (derecha); el central, en CheckpointIdleModel y CheckpointPassModel. LAP solo se rehace cuando cambia.
public sealed class CheckpointBoardModel
{
	private int _lap = -1;

	public string CircuitName { get; }
	public string LapText { get; private set; } = "";

	public CheckpointBoardModel(string circuitName)
	{
		CircuitName = (circuitName ?? "").ToUpperInvariant();
	}

	// lap: la vuelta del jugador (antes de salir, 1); laps: el total (≤ 0, sin límite). Devuelve true si cambia
	public bool UpdateLap(int lap, int laps)
	{
		int l = Math.Max(1, laps > 0 ? Math.Min(lap, laps) : lap);
		if (l == _lap)
			return false;
		_lap = l;
		LapText = $"LAP {l}";
		return true;
	}
}

// Reposo del cartel central del pórtico (decisión del usuario, en lugar de CHECKPOINT n de 6.3): el cronómetro de tu
// vuelta en curso, a la décima (m:ss.d, para repintar como mucho diez veces por segundo), y el récord de la pista
// (m:ss.mmm, o NoTime sin récord). Los textos solo se rehacen cuando cambian.
public sealed class CheckpointIdleModel
{
	public const string NoTime = "-:--.---";

	private long _tenths = -1;
	private long _recordMs = -2;

	public string LapClock { get; private set; } = "";
	public string RecordText { get; private set; } = "";

	// lapTime: segundos de la vuelta en curso (antes de salir, 0); record: el de la pista (null sin él). True si cambia
	public bool Update(double lapTime, double? record)
	{
		bool changed = false;
		long tenths = (long)Math.Floor(Math.Max(0.0, lapTime) * 10.0 + 1e-6);
		if (tenths != _tenths)
		{
			_tenths = tenths;
			LapClock = Tenths(tenths);
			changed = true;
		}
		long ms = record.HasValue ? (long)Math.Round(record.Value * 1000.0) : -1;
		if (ms != _recordMs)
		{
			_recordMs = ms;
			RecordText = record.HasValue ? TimeFormat.Format(record.Value) : NoTime;
			changed = true;
		}
		return changed;
	}

	public static string Tenths(long tenths)
	{
		long minutes = tenths / 600, seconds = tenths / 10 % 60, d = tenths % 10;
		return $"{minutes}:{seconds:00}.{d}";
	}
}
