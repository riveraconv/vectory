using System;
using Godot;
using Vectory.Core;
using Vectory.UI;

namespace Vectory.Menu;

// Aviso de nave destruida (spec docs/naves-13-destruccion.md, 8.2): la franja de la pausa, pegada abajo, con SHIP DESTROYED,
// RACE OVER y RESTART RACE / BACK TO MAIN MENU, sin confirmación. La carrera sigue detrás. Cuándo sale lo dice DestroyedNotice.
// Main la crea al montar la carrera y ejecuta lo que se elija. Medidas sobre 1280×720, por UiScale.Factor.
public partial class DestroyedMenu : CanvasLayer
{
	private static readonly StringName SnMenuAccept = "menu_accept";
	private static readonly StringName SnMenuDown = "menu_down";
	private static readonly StringName SnMenuUp = "menu_up";

	private const string Title = "SHIP\nDESTROYED";
	private const string Hint = "RACE OVER";

	private const float BandHeight = 260f;
	private const float BottomMargin = 0.05f;   // del alto de la pantalla
	private const float DimOpacity = 0.45f, BandOpacity = 0.9f;
	private const float TextLeft = 96f, SeparatorX = 500f, SeparatorHeight = 204f, OptionsLeft = 560f;   // como la pausa
	private const float TitleGap = 12f;
	private const int TitleFontSize = 44, HintFontSize = 16, OptionFontSize = 28;
	private const int WarmFrames = 3;           // se dibuja transparente al cargar: al salir ya tiene sus letras hechas

	private readonly MenuOption[] _menuOptions;
	private MenuModel _model;
	private DestroyedNotice _notice;
	private Control _root;
	private OptionList _options;
	private int _warmed;

	// options: las opciones, con los identificadores que recibe Chosen
	public DestroyedMenu(MenuOption[] options) => _menuOptions = options;

	public DestroyedMenu() : this(Array.Empty<MenuOption>()) { }

	// La opción elegida
	public event Action<string> Chosen;

	public bool Shown => _notice.Shown;

	// s desde que se para la chatarra hasta el aviso. Antes de entrar en el árbol
	public float Delay { get; set; }

	// s que lleva parada la chatarra; 0 si no hay o aún se mueve. Cada frame
	public float StoppedTime { get; set; }

	public override void _Ready()
	{
		Layer = 9;   // por encima del HUD y por debajo de la pausa
		_notice = new DestroyedNotice(Delay);
		_model = new MenuModel(_menuOptions);
		Build();
	}

	public override void _Process(double delta)
	{
		if (_warmed < WarmFrames && ++_warmed == WarmFrames && !_notice.Shown)
			_root.Visible = false;

		if (_notice.Update(StoppedTime, (float)delta))
			_root.Visible = true;
		if (!_notice.Shown)
			return;
		_root.MouseFilter = Control.MouseFilterEnum.Stop;
		_root.Modulate = new Color(Palette.White, _notice.Opacity);

		if (Input.IsActionJustPressed(SnMenuDown))
		{
			_model.MoveNext();
			_options.Refresh();
		}
		else if (Input.IsActionJustPressed(SnMenuUp))
		{
			_model.MovePrevious();
			_options.Refresh();
		}
		else if (_notice.Accept(Input.IsActionPressed(SnMenuAccept) || Input.IsActionJustPressed(SnMenuAccept)))
		{
			Chosen?.Invoke(_model.Confirm());
		}
	}

	private void Build()
	{
		float scale = UiScale.Factor;
		_root = new Control { Name = "DestroyedRoot", MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(Palette.White, 0f) };
		_root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);

		var band = new MenuBand { Name = "MenuBand" };
		_root.AddChild(band);
		band.Setup(BandHeight, DimOpacity, BandOpacity, UiScale.ReferenceHeight * (1f - BottomMargin) - BandHeight * 0.5f);

		VBoxContainer left = band.AddColumn("Text", TextLeft, TitleGap);
		int titleSize = Mathf.RoundToInt(TitleFontSize * scale), hintSize = Mathf.RoundToInt(HintFontSize * scale);
		left.AddChild(new Label
		{
			Name = "Title",
			Text = Title,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			LabelSettings = MenuFonts.Settings(MenuFonts.Make(MenuFonts.Orbitron, 900, titleSize, 0.08f), titleSize,
				Palette.DestroyedTitle, Palette.DestroyedTitleGlow, 16f * scale)
		});
		left.AddChild(new Label
		{
			Name = "Hint",
			Text = Hint,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			LabelSettings = MenuFonts.Settings(MenuFonts.Make(MenuFonts.Mono, 400, hintSize, 0.18f), hintSize,
				Palette.PauseHint, Colors.Transparent, 0f)
		});
		band.AddSeparator(SeparatorX, SeparatorHeight);

		VBoxContainer column = band.AddColumn("OptionsColumn", OptionsLeft, 0f);
		_options = new OptionList { Name = "Options" };
		_options.Setup(OptionListStyle.Scaled(scale, OptionFontSize, 48f, 6f, new Vector2(4f, 36f), 20f));
		_options.SetModel(_model);
		_options.Chosen += OnClicked;
		column.AddChild(_options);
	}

	private void OnClicked(string id)
	{
		if (_notice.Shown)
			Chosen?.Invoke(id);
	}
}
