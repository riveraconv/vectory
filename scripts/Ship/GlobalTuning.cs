using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Vectory.Ship;

// Las filas del bloque GLOBAL, en el orden en que salen en el panel
public enum GlobalParameter
{
	TopSpeed,
	Acceleration,
	Brake,
	Turn,
	Grip,
	CoastDrag,
	Boost
}

// Una fila: nombre, rango y lo que pone FAST, en porcentaje
public readonly record struct GlobalRow(string Label, int Min, int Max, int Fast);

// Bloque GLOBAL del panel de ajuste (spec docs/circuito-amber-1-trazado.md, 4): un porcentaje por fila que multiplica lo
// que dé cada nave, así BLADE y HAMMER lo heredan por sus multiplicadores. Solo para tu nave. En TODAY no toca nada:
// devuelve lo que recibe, idéntico al bit. Lógica pura.
public sealed class GlobalTuning
{
	public const int TodayPercent = 100;

	private const float KmhPerMs = 3.6f;

	public static readonly IReadOnlyList<GlobalParameter> Parameters = Enum.GetValues<GlobalParameter>();

	// Mismo orden que GlobalParameter
	private static readonly GlobalRow[] Rows =
	{
		new("TOP SPEED", 80, 200, 152),
		new("ACCELERATION", 80, 400, 230),
		new("BRAKE", 30, 230, 100),
		new("TURN", 40, 160, 90),
		new("GRIP", 50, 200, 150),
		new("COAST DRAG", 40, 160, 70),
		new("BOOST", 50, 200, 150)
	};

	private readonly int[] _percents = new int[Rows.Length];

	public GlobalTuning()
	{
		Array.Fill(_percents, TodayPercent);
	}

	// Todas las filas al 100 %
	public bool IsToday { get; private set; } = true;

	// Cambios desde que se abrió el juego. Cualquiera sale de TODAY o viene de fuera: lo usa GlobalTuningMark
	public int Changes { get; private set; }

	public static GlobalRow Row(GlobalParameter parameter) => Rows[(int)parameter];

	public int Percent(GlobalParameter parameter) => _percents[(int)parameter];

	// Cambia una fila, limitada a su rango. Devuelve si ha cambiado algo.
	public bool SetPercent(GlobalParameter parameter, int percent)
	{
		GlobalRow row = Row(parameter);
		percent = Math.Clamp(percent, row.Min, row.Max);
		if (percent == _percents[(int)parameter])
			return false;

		_percents[(int)parameter] = percent;
		Changes++;
		IsToday = true;
		for (int i = 0; i < _percents.Length; i++)
			IsToday &= _percents[i] == TodayPercent;
		return true;
	}

	// La columna entera: los valores de hoy
	public void SetToday()
	{
		for (int i = 0; i < Rows.Length; i++)
			SetPercent((GlobalParameter)i, TodayPercent);
	}

	// La columna entera: FAST, los valores que eligió el usuario
	public void SetFast()
	{
		for (int i = 0; i < Rows.Length; i++)
			SetPercent((GlobalParameter)i, Rows[i].Fast);
	}

	// La conducción de una nave con las filas puestas
	public ShipTuning Apply(ShipTuning tuning)
	{
		if (IsToday)
			return tuning;

		tuning.MaxSpeed = Scaled(tuning.MaxSpeed, GlobalParameter.TopSpeed);
		tuning.Acceleration = Scaled(tuning.Acceleration, GlobalParameter.Acceleration);
		tuning.BrakeDeceleration = Scaled(tuning.BrakeDeceleration, GlobalParameter.Brake);
		tuning.TurnRate = Scaled(tuning.TurnRate, GlobalParameter.Turn);
		tuning.LateralGrip = Scaled(tuning.LateralGrip, GlobalParameter.Grip);
		tuning.Drag = Scaled(tuning.Drag, GlobalParameter.CoastDrag);
		return tuning;
	}

	// Lo que suma cada carga de boost, en la unidad en que llegue
	public float ApplyBoost(float speedGain) => Scaled(speedGain, GlobalParameter.Boost);

	// Lo que queda en VECTOR, en su unidad: "602 KM/H", "57.5 M/S²"
	public string VectorText(GlobalParameter parameter)
	{
		ShipTuning vector = Apply(ShipDefinitions.Default.Technical);
		return parameter switch
		{
			GlobalParameter.TopSpeed => Number(vector.MaxSpeed * KmhPerMs, "0") + " KM/H",
			GlobalParameter.Acceleration => Number(vector.Acceleration, "0.0") + " M/S²",
			GlobalParameter.Brake => Number(vector.BrakeDeceleration, "0.0") + " M/S²",
			GlobalParameter.Turn => Number(vector.TurnRate * 180.0 / Math.PI, "0.0") + " °/S",
			GlobalParameter.Grip => Number(vector.LateralGrip, "0.00"),
			GlobalParameter.CoastDrag => Number(vector.Drag, "0.0") + " M/S²",
			GlobalParameter.Boost => "+" + Number(ApplyBoost(BoostTuning.DefaultSpeedGainKmh), "0") + " KM/H",
			_ => throw new ArgumentOutOfRangeException(nameof(parameter))
		};
	}

	// "125 %"
	public static string PercentText(int percent) => percent.ToString(CultureInfo.InvariantCulture) + " %";

	// El bloque de F11: una línea por fila, con el porcentaje y lo que queda en VECTOR
	public string DumpText()
	{
		var text = new StringBuilder("[TuningLab] Global (VECTOR values)");
		if (IsToday)
			text.Append(": TODAY");
		foreach (GlobalParameter parameter in Parameters)
		{
			text.Append('\n').Append(Row(parameter).Label).Append(" = ").Append(PercentText(Percent(parameter)))
				.Append("  // ").Append(VectorText(parameter));
		}
		return text.ToString();
	}

	private float Scaled(float value, GlobalParameter parameter)
	{
		int percent = _percents[(int)parameter];
		return percent == TodayPercent ? value : value * (percent / 100f);
	}

	private static string Number(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
