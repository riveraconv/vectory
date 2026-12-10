using System.Collections.Generic;
using Godot;
using Vectory.Core;
using Vectory.UI;

namespace Vectory.Circuit;

// Pantallas del kit (spec docs/circuito-meta-salida.md, 3.3, 6.1, 6.2 y 6.4): el marcador de la meta y los tres carteles
// de cada pórtico de checkpoint. Cada una se dibuja en su SubViewport (2D, con Orbitron, como la maqueta) que solo se
// vuelve a pintar cuando cambia lo que enseña (UpdateMode Once): el nombre del circuito una vez al montar, LAP cuando
// cambia la vuelta y el marcador cuando cambia algún dato. Su textura va al material kit_screen de cada pantalla.
// Lo que se enseña lo deciden StartFinishBoardModel, CheckpointBoardModel y CheckpointPassModel (puros); esto solo
// dibuja. Etapa 4: la cuenta de la salida en el marcador (4.3) y el paso de cada nave por el cartel central (6.3), que se
// repintan cada frame solo mientras cambian. Hijo de Track.
public partial class KitScreens : Node
{
	private static readonly StringName SnScreen = "screen";

	// Tamaños de las texturas (px), con la proporción de cada pantalla: marcador 16,2 × 4,4 m al doble de la maqueta;
	// carteles laterales de 11 × 2,8 y central de 14 × 2,8 m, como la maqueta
	private static readonly Vector2I BoardSize = new(1024, 278);
	private static readonly Vector2I SideSize = new(704, 180);
	private static readonly Vector2I CenterSize = new(900, 180);
	private const float StripeAlpha = 0.08f;

	private readonly StartFinishBoardModel _board;
	private CheckpointBoardModel _checkpoint;
	private KitScreenCanvas _boardScreen;
	private KitScreenCanvas _lapScreen;
	private readonly CheckpointIdleModel _idle = new();
	private CheckpointPassModel[] _passes = System.Array.Empty<CheckpointPassModel>();
	private KitScreenCanvas[] _centers = System.Array.Empty<KitScreenCanvas>();
	private StartSequence _sequence;
	private BoardCountdown _countdown;

	// Duración del GO en el marcador (4.3) y tiempo visible del paso por el checkpoint (6.3): los pone Track
	public float CountdownGoTime = 0.7f;
	public float PassTime = 5f;

	// Lo último que ha pasado Main (sin basura: valores, no objetos)
	private int _lap = 1, _laps, _position;
	private double? _last, _best, _record;
	private double _lapTime;

	public KitScreens() : this(StartFinishBoardModel.DefaultHighlightTime)
	{
	}

	public KitScreens(float lastHighlightTime)
	{
		_board = new StartFinishBoardModel(lastHighlightTime);
	}

	// board: el material de la pantalla del marcador (null sin meta del kit); left/right: los de los carteles laterales
	// (comunes a todos los pórticos); centers: el material del cartel central de cada pórtico, en orden de carrera
	public void Build(string circuitName, Material board, Material left, Material right, IReadOnlyList<Material> centers)
	{
		_checkpoint = new CheckpointBoardModel(circuitName);
		if (board is ShaderMaterial bm)
		{
			_boardScreen = MakeScreen("Board", BoardSize, PaintBoard);
			bm.SetShaderParameter(SnScreen, _boardScreen.Viewport.GetTexture());
		}
		if (left is ShaderMaterial lm)
		{
			KitScreenCanvas name = MakeScreen("CircuitName", SideSize, s =>
			{
				Background(s, SideSize);
				FitText(s, _checkpoint.CircuitName, SideSize, 0.53f, Palette.ScreenHighlight);
			});
			lm.SetShaderParameter(SnScreen, name.Viewport.GetTexture());
			name.Redraw();
		}
		if (right is ShaderMaterial rm)
		{
			_lapScreen = MakeScreen("Lap", SideSize, s =>
			{
				Background(s, SideSize);
				FitText(s, _checkpoint.LapText, SideSize, 0.61f, Palette.ScreenLap);
			});
			rm.SetShaderParameter(SnScreen, _lapScreen.Viewport.GetTexture());
			_checkpoint.UpdateLap(1, 0);
			_lapScreen.Redraw();
		}
		_passes = new CheckpointPassModel[centers.Count];
		_centers = new KitScreenCanvas[centers.Count];
		for (int i = 0; i < centers.Count; i++)
		{
			if (centers[i] is not ShaderMaterial cm)
				continue;
			var pass = new CheckpointPassModel(PassTime);
			_passes[i] = pass;
			KitScreenCanvas center = MakeScreen($"Checkpoint{i + 1}", CenterSize, s => PaintCenter(s, _idle, pass));
			cm.SetShaderParameter(SnScreen, center.Viewport.GetTexture());
			center.Redraw();
			_centers[i] = center;
		}
	}

	// La secuencia de salida (RACE); sin ella (TIME TRIAL) no hay cuenta
	public void SetStartSequence(StartSequence sequence) => _sequence = sequence;

	// Una nave cierra el sector del pórtico index (6.3): sustituye a lo que hubiera
	public void ShowPass(int index, bool isPlayer, string nickname, int sectorIndex, double time, double? previousBest)
	{
		if (index < 0 || index >= _passes.Length || _passes[index] == null)
			return;
		_passes[index].ShowTime = PassTime;
		_passes[index].Pass(isPlayer, nickname, sectorIndex, time, previousBest);
		_centers[index].Redraw();
	}

	// Cada frame, desde Main: los datos del jugador. laps ≤ 0: sin límite; position 0: sin posición (TIME TRIAL).
	// lapTime: la vuelta en curso; record: el récord de la pista (null sin él), para el reposo de los pórticos
	public void SetPlayer(int lap, int laps, int position, double? last, double? best, double lapTime, double? record)
	{
		_lapTime = lapTime;
		_record = record;
		_lap = lap;
		_laps = laps;
		_position = position;
		_last = last;
		_best = best;
	}

	public override void _Process(double delta)
	{
		bool board = _boardScreen != null && _board.Update((float)delta, _lap, _laps, _position, _last, _best);
		if (_boardScreen != null)
		{
			BoardCountdown c = _sequence == null
				? BoardCountdown.Of(false, 0, 0, 0, 0)
				: BoardCountdown.Of(true, _sequence.LightsOn, _sequence.LightCount, GridMarksFade.TimeSinceGo(_sequence) ?? -1.0,
					CountdownGoTime);
			if (c.Mode != _countdown.Mode || c.Number != _countdown.Number || c.GoFlash != _countdown.GoFlash)
				board = true;
			_countdown = c;
		}
		if (board)
			_boardScreen.Redraw();
		bool idle = _idle.Update(_lapTime, _record);
		for (int i = 0; i < _passes.Length; i++)
		{
			if (_passes[i] == null)
				continue;
			bool showing = _passes[i].Showing;
			if (_passes[i].Update(delta) || (idle && !showing))
				_centers[i].Redraw();
		}
		if (_lapScreen != null && _checkpoint.UpdateLap(_lap, _laps))
			_lapScreen.Redraw();
	}

	private KitScreenCanvas MakeScreen(string name, Vector2I size, System.Action<KitScreenCanvas> paint)
	{
		var viewport = new SubViewport
		{
			Name = name,
			Size = size,
			Disable3D = true,
			TransparentBg = false,
			RenderTargetClearMode = SubViewport.ClearMode.Always,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Once
		};
		AddChild(viewport);
		var screen = new KitScreenCanvas { Name = "Canvas", Viewport = viewport, Paint = paint };
		viewport.AddChild(screen);
		return screen;
	}

	// ---------- Dibujo ----------

	private static Font _orbitron700, _orbitron900;

	private static Font Orbitron(int weight)
	{
		if (weight >= 900)
			return _orbitron900 ??= MenuFonts.Make(MenuFonts.Orbitron, 900, 64f, 0f);
		return _orbitron700 ??= MenuFonts.Make(MenuFonts.Orbitron, 700, 64f, 0f);
	}

	// Desplazamiento de la línea de base para centrar en vertical las mayúsculas
	private static float Middle(Font font, int size) => font.GetAscent(size) * 0.36f;

	// Fondo oscuro con rayado vertical cian muy tenue (3.3), cada 4 px
	private static void Background(KitScreenCanvas s, Vector2I size)
	{
		s.DrawRect(new Rect2(0f, 0f, size.X, size.Y), Palette.KitScreenBase);
		var stripe = new Color(Palette.ScreenStripes, StripeAlpha);
		for (int x = 0; x < size.X; x += 4)
			s.DrawLine(new Vector2(x + 0.5f, 0f), new Vector2(x + 0.5f, size.Y), stripe, 1f);
	}

	// Texto centrado, ajustado al hueco (6.2): alto máximo heightFraction del cartel y 92 % del ancho
	private static void FitText(KitScreenCanvas s, string text, Vector2I size, float heightFraction, Color color) =>
		FitText(s, text, size.X * 0.5f, size.Y * 0.51f, size.X * 0.92f, size.Y * heightFraction, color);

	// Texto centrado en (cx, cy), ajustado a maxWidth con tamaño máximo maxSize
	private static void FitText(KitScreenCanvas s, string text, float cx, float cy, float maxWidth, float maxSize, Color color)
	{
		if (string.IsNullOrEmpty(text))
			return;
		Font font = Orbitron(900);
		const int reference = 100;
		float widthPerSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, reference).X / reference;
		TextFit fit = TextFit.Fit(widthPerSize, maxSize, maxWidth);
		int fontSize = Mathf.Max(1, Mathf.RoundToInt(fit.Size));
		float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize).X * fit.ScaleX;
		var origin = new Vector2(cx - width * 0.5f, cy + Middle(font, fontSize));
		s.DrawSetTransform(origin, 0f, new Vector2(fit.ScaleX, 1f));
		s.DrawString(font, Vector2.Zero, text, HorizontalAlignment.Left, -1, fontSize, color);
		s.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	private static readonly string[] Numbers = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

	// Marcador de la meta (3.3), como la maqueta: LAP y posición arriba; LAST y BEST con sus tiempos debajo. En la previa,
	// la cuenta (4.3): READY, el número en naranja y el GO en oscuro sobre cian
	private void PaintBoard(KitScreenCanvas s)
	{
		Vector2I size = BoardSize;
		float w = size.X, h = size.Y;
		Background(s, size);
		Font heavy = Orbitron(900), bold = Orbitron(700);
		switch (_countdown.Mode)
		{
			case BoardMode.Ready:
				FitText(s, "READY", w * 0.5f, h * 0.5f, w * 0.92f, h * 0.34f, Palette.ScreenLabel);
				return;
			case BoardMode.Number:
			{
				int n = _countdown.Number;
				FitText(s, n >= 0 && n < Numbers.Length ? Numbers[n] : n.ToString(), w * 0.5f, h * 0.55f, w * 0.92f, h * 0.8f,
					Palette.ScreenPosition);
				return;
			}
			case BoardMode.Go:
			{
				float g = (float)_countdown.GoFlash;
				Color fill = Palette.ScreenLap * (0.25f + 0.75f * g);
				fill.A = 1f;
				s.DrawRect(new Rect2(0f, 0f, w, h), fill);
				FitText(s, "GO", w * 0.5f, h * 0.55f, w * 0.92f, h * 0.7f, Palette.KitScreenBase);
				return;
			}
		}
		int big = Mathf.RoundToInt(h * 0.26f), label = Mathf.RoundToInt(h * 0.17f), time = Mathf.RoundToInt(h * 0.2f);
		s.DrawString(heavy, new Vector2(w * 0.05f, h * 0.3f), _board.LapText, HorizontalAlignment.Left, -1, big, Palette.ScreenLap);
		DrawRight(s, heavy, _board.PositionText, w * 0.95f, h * 0.3f, big, Palette.ScreenPosition);
		s.DrawString(bold, new Vector2(w * 0.05f, h * 0.6f), "LAST", HorizontalAlignment.Left, -1, label, Palette.ScreenLabel);
		s.DrawString(bold, new Vector2(w * 0.05f, h * 0.86f), "BEST", HorizontalAlignment.Left, -1, label, Palette.ScreenLabel);
		DrawRight(s, bold, _board.LastText, w * 0.95f, h * 0.6f, time,
			_board.LastHighlighted ? Palette.ScreenHighlight : Palette.ScreenTime);
		DrawRight(s, bold, _board.BestText, w * 0.95f, h * 0.86f, time, Palette.ScreenTime);
	}

	// Cartel central del pórtico (6.3): en reposo, LAP con el cronómetro de tu vuelta a la izquierda y RECORD con el de
	// la pista a la derecha (decisión del usuario); al pasar una nave, quién es (YOU en blanco o su apodo en magenta), el
	// sector en naranja y, grande a la derecha, la diferencia (BETTER en cian, WORSE en naranja) o su tiempo en su color,
	// con la opacidad del paso
	private static void PaintCenter(KitScreenCanvas s, CheckpointIdleModel idle, CheckpointPassModel pass)
	{
		Vector2I size = CenterSize;
		float w = size.X, h = size.Y;
		Background(s, size);
		Font bold = Orbitron(700), heavy = Orbitron(900);
		if (!pass.Showing)
		{
			int idleLabel = Mathf.RoundToInt(h * 0.15f), clockSize = Mathf.RoundToInt(h * 0.44f);
			float labelY = h * 0.2f + Middle(bold, idleLabel), clockY = h * 0.62f + Middle(heavy, clockSize);
			s.DrawString(bold, new Vector2(w * 0.04f, labelY), "LAP", HorizontalAlignment.Left, -1, idleLabel,
				Palette.ScreenLabel);
			s.DrawString(heavy, new Vector2(w * 0.04f, clockY), idle.LapClock, HorizontalAlignment.Left, -1, clockSize,
				Palette.ScreenTime);
			DrawRight(s, bold, "RECORD", w * 0.96f, labelY, idleLabel, Palette.ScreenLabel);
			DrawRight(s, heavy, idle.RecordText, w * 0.96f, clockY, clockSize, Palette.ScreenHighlight);
			return;
		}
		float a = pass.Alpha;
		Color who = pass.IsPlayer ? Palette.ScreenTime : Palette.Magenta;
		Color big = pass.BigKind == PassBig.Better ? Palette.ScreenLap
			: pass.BigKind == PassBig.Worse ? Palette.ScreenPosition : who;
		int whoSize = Mathf.RoundToInt(h * 0.19f), sectorSize = Mathf.RoundToInt(h * 0.33f),
			labelSize = Mathf.RoundToInt(h * 0.17f);
		s.DrawString(bold, new Vector2(w * 0.04f, h * 0.24f + Middle(bold, whoSize)), pass.Who, HorizontalAlignment.Left, -1,
			whoSize, new Color(who, a));
		s.DrawString(heavy, new Vector2(w * 0.04f, h * 0.66f + Middle(heavy, sectorSize)), pass.Sector,
			HorizontalAlignment.Left, -1, sectorSize, new Color(Palette.ScreenPosition, a));
		FitText(s, pass.Big, w * 0.6f, h * 0.58f, w * 0.68f, h * (pass.BigKind == PassBig.Time ? 0.58f : 0.6f),
			new Color(big, a));
		if (pass.BigKind != PassBig.Time)
			DrawRight(s, bold, pass.Label, w - 30f, h * 0.2f + Middle(bold, labelSize), labelSize, new Color(big, a));
	}

	private static void DrawRight(KitScreenCanvas s, Font font, string text, float right, float baseline, int size, Color color)
	{
		if (string.IsNullOrEmpty(text))
			return;
		float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
		s.DrawString(font, new Vector2(right - width, baseline), text, HorizontalAlignment.Left, -1, size, color);
	}
}
