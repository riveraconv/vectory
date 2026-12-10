using System.Collections.Generic;
using Godot;
using Vectory.Core;
using Vectory.UI;

namespace Vectory.Circuit;

// Pantallas del kit (spec docs/circuito-meta-salida.md, 3.3, 6.1, 6.2 y 6.4): el marcador de la meta y los tres carteles
// de cada pórtico de checkpoint. Cada una se dibuja en su SubViewport (2D, con Orbitron, como la maqueta) que solo se
// vuelve a pintar cuando cambia lo que enseña (UpdateMode Once): el nombre del circuito una vez al montar, LAP cuando
// cambia la vuelta y el marcador cuando cambia algún dato. Su textura va al material kit_screen de cada pantalla.
// Lo que se enseña lo deciden StartFinishBoardModel y CheckpointBoardModel (puros); esto solo dibuja. Hijo de Track.
public partial class KitScreens : Node
{
	private static readonly StringName SnScreen = "screen";

	// Tamaños de las texturas (px), con la proporción de cada pantalla: marcador 16,2 × 4,4 m al doble de la maqueta;
	// carteles laterales de 11 × 2,8 y central de 14 × 2,8 m, como la maqueta
	private static readonly Vector2I BoardSize = new(1024, 278);
	private static readonly Vector2I SideSize = new(704, 180);
	private static readonly Vector2I CenterSize = new(900, 180);
	private const float StripeAlpha = 0.08f;
	private const float IdleAlpha = 0.6f;

	private readonly StartFinishBoardModel _board = new();
	private CheckpointBoardModel _checkpoint;
	private KitScreenCanvas _boardScreen;
	private KitScreenCanvas _lapScreen;

	// Lo último que ha pasado Main (sin basura: valores, no objetos)
	private int _lap = 1, _laps, _position;
	private double? _last, _best;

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
		for (int i = 0; i < centers.Count; i++)
		{
			if (centers[i] is not ShaderMaterial cm)
				continue;
			string idle = CheckpointBoardModel.IdleText(i + 1);
			KitScreenCanvas center = MakeScreen($"Checkpoint{i + 1}", CenterSize, s =>
			{
				Background(s, CenterSize);
				Font font = Orbitron(700);
				const int size = 54;
				Vector2 textSize = font.GetStringSize(idle, HorizontalAlignment.Left, -1, size);
				var pos = new Vector2((CenterSize.X - textSize.X) * 0.5f, CenterSize.Y * 0.5f + Middle(font, size));
				s.DrawString(font, pos, idle, HorizontalAlignment.Left, -1, size, new Color(Palette.ScreenLap, IdleAlpha));
			});
			cm.SetShaderParameter(SnScreen, center.Viewport.GetTexture());
			center.Redraw();
		}
	}

	// Cada frame, desde Main: los datos del jugador. laps ≤ 0: sin límite; position 0: sin posición (TIME TRIAL)
	public void SetPlayer(int lap, int laps, int position, double? last, double? best)
	{
		_lap = lap;
		_laps = laps;
		_position = position;
		_last = last;
		_best = best;
	}

	public override void _Process(double delta)
	{
		if (_boardScreen != null && _board.Update((float)delta, _lap, _laps, _position, _last, _best))
			_boardScreen.Redraw();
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
	private static void FitText(KitScreenCanvas s, string text, Vector2I size, float heightFraction, Color color)
	{
		if (string.IsNullOrEmpty(text))
			return;
		Font font = Orbitron(900);
		const int reference = 100;
		float widthPerSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, reference).X / reference;
		TextFit fit = TextFit.Fit(widthPerSize, size.Y * heightFraction, size.X * 0.92f);
		int fontSize = Mathf.Max(1, Mathf.RoundToInt(fit.Size));
		float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize).X * fit.ScaleX;
		var origin = new Vector2((size.X - width) * 0.5f, size.Y * 0.51f + Middle(font, fontSize));
		s.DrawSetTransform(origin, 0f, new Vector2(fit.ScaleX, 1f));
		s.DrawString(font, Vector2.Zero, text, HorizontalAlignment.Left, -1, fontSize, color);
		s.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	// Marcador de la meta (3.3), como la maqueta: LAP y posición arriba; LAST y BEST con sus tiempos debajo
	private void PaintBoard(KitScreenCanvas s)
	{
		Vector2I size = BoardSize;
		float w = size.X, h = size.Y;
		Background(s, size);
		Font heavy = Orbitron(900), bold = Orbitron(700);
		int big = Mathf.RoundToInt(h * 0.26f), label = Mathf.RoundToInt(h * 0.17f), time = Mathf.RoundToInt(h * 0.2f);
		s.DrawString(heavy, new Vector2(w * 0.05f, h * 0.3f), _board.LapText, HorizontalAlignment.Left, -1, big, Palette.ScreenLap);
		DrawRight(s, heavy, _board.PositionText, w * 0.95f, h * 0.3f, big, Palette.ScreenPosition);
		s.DrawString(bold, new Vector2(w * 0.05f, h * 0.6f), "LAST", HorizontalAlignment.Left, -1, label, Palette.ScreenLabel);
		s.DrawString(bold, new Vector2(w * 0.05f, h * 0.86f), "BEST", HorizontalAlignment.Left, -1, label, Palette.ScreenLabel);
		DrawRight(s, bold, _board.LastText, w * 0.95f, h * 0.6f, time,
			_board.LastHighlighted ? Palette.ScreenHighlight : Palette.ScreenTime);
		DrawRight(s, bold, _board.BestText, w * 0.95f, h * 0.86f, time, Palette.ScreenTime);
	}

	private static void DrawRight(KitScreenCanvas s, Font font, string text, float right, float baseline, int size, Color color)
	{
		if (string.IsNullOrEmpty(text))
			return;
		float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
		s.DrawString(font, new Vector2(right - width, baseline), text, HorizontalAlignment.Left, -1, size, color);
	}
}
