using Godot;
using Vectory.Circuit;
using Vectory.Core;

namespace Vectory.UI;

// SOLO DE DEPURACIÓN (spec docs/circuito-atmosfera.md, 3): modo de comparar la atmósfera. F3 alterna ACTUAL / NUEVA y
// Mayúsculas + F3, en NUEVA, apaga una capa cada vez (las reglas, en AtmosphereCompare); RaceAmbience aplica lo que toca.
// El estado sale en una esquina a partir de la primera pulsación de F3, para no molestar jugando. F11 vuelca además los
// valores en vivo de la atmósfera ([Atmosphere] ...), sin quitarle la tecla al panel de ajuste. Main solo lo crea en
// compilaciones de depuración, después del panel de ajuste (así recibe F11 antes que él). Funciona también con la pausa.
// F3, Mayúsculas + F3 y esta clase se quitan al cerrar la spec (etapa 5).
public partial class AtmosphereDebug : CanvasLayer
{
	private static readonly StringName SnDebugAtmosphereToggle = "debug_atmosphere_toggle";
	private static readonly StringName SnDebugAtmosphereLayer = "debug_atmosphere_layer";
	private static readonly StringName SnDebugTuningDump = "debug_tuning_dump";

	private const int DebugLayer = 11;    // capa de depuración, por encima de la pausa (10)
	private const float MarginX = 40f;    // medidas sobre 1280×720
	private const float MarginY = 162f;   // debajo de AUTOPILOT
	private const int FontSize = 14;

	public RaceAmbience Ambience { get; set; }

	private readonly AtmosphereCompare _compare = new();
	private Label _label;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		Layer = DebugLayer;

		_label = new Label
		{
			Name = "AtmosphereLabel",
			Position = new Vector2(MarginX, MarginY) * UiScale.Factor,
			LabelSettings = MenuFonts.Settings(MenuFonts.Mono, Mathf.RoundToInt(FontSize * UiScale.Factor), Palette.BlueGray, Colors.Transparent, 0f),
			Visible = false
		};
		AddChild(_label);

		if (Ambience != null)
			Ambience.Compare = _compare;
	}

	public override void _Input(InputEvent @event)
	{
		// F11 es también del panel de ajuste: se vuelca sin marcarla como usada
		if (@event.IsActionPressed(SnDebugTuningDump))
		{
			string line = Ambience?.AtmosphereDumpLine();
			if (line != null)
				GD.Print(line);
			return;
		}

		// Mayúsculas + F3 antes que F3: las dos con las teclas exactas
		if (@event.IsActionPressed(SnDebugAtmosphereLayer, false, true))
		{
			if (!_compare.NextLayer())
			{
				GetViewport().SetInputAsHandled();
				return;
			}
		}
		else if (@event.IsActionPressed(SnDebugAtmosphereToggle, false, true))
		{
			_compare.Toggle();
		}
		else
		{
			return;
		}

		Ambience?.ApplyAtmosphere();
		_label.Text = _compare.Text;
		_label.Visible = true;
		GD.Print($"[Atmosphere] {_compare.Text}");
		GetViewport().SetInputAsHandled();
	}
}
