using Godot;
using Vectory.Core;
using Vectory.UI;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Ánimos holográficos de la meta (decisión del usuario sobre la spec docs/circuito-meta-salida.md, 3.4): un panel
// vertical bajo el brazo de la torre, en la línea de meta, por debajo del marcador. Los mensajes de FinishCheerModel van
// todos en una textura (una fila cada uno, en blanco) que se dibuja una sola vez al montar; en carrera solo cambian la
// fila, el color y la opacidad del shader kit_holo_cheer. Hijo de Track; lo que se enseña, en FinishCheerModel.
public partial class FinishCheers : MeshInstance3D
{
	private const string ShaderPath = "res://shaders/track_kit/kit_holo_cheer.gdshader";
	private static readonly StringName SnMessage = "message";
	private static readonly StringName SnRows = "rows";
	private static readonly StringName SnRow = "row";
	private static readonly StringName SnColor = "holo_color";
	private static readonly StringName SnAlpha = "alpha";

	// Panel: 30 m a lo ancho, de 1,6 a 5,6 m sobre la pista (el marcador empieza a 5,8)
	public const float HalfWidth = 15f;
	public const float Bottom = 1.6f;
	public const float Top = 5.6f;
	private static readonly Vector2I RowSize = new(2048, 273);

	private readonly FinishCheerModel _model;
	private ShaderMaterial _material;
	private float _alpha = -1f;

	public FinishCheers(float showTime)
	{
		_model = new FinishCheerModel(showTime, (int)(System.Random.Shared.Next() & 0x7FFFFFFF));
	}

	public FinishCheers() : this(2.5f)
	{
	}

	public CheerColor LastColor => _model.Color;

	public void Build(TrackFrame frame)
	{
		FramePoint f = frame.At(0f);
		Vector3 c = G(f.Position), r = G(f.PlanRight), up = Vector3.Up, n = -G(f.PlanTangent);
		Vector3 P(float x, float y) => c + r * x + up * y;
		var vertices = new[] { P(-HalfWidth, Bottom), P(HalfWidth, Bottom), P(HalfWidth, Top), P(-HalfWidth, Top) };
		var normals = new[] { n, n, n, n };
		var uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
		// De frente para quien llega a la meta (mirando hacia delante)
		var indices = new[] { 0, 2, 1, 0, 3, 2 };
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = vertices;
		arrays[(int)Mesh.ArrayType.Normal] = normals;
		arrays[(int)Mesh.ArrayType.TexUV] = uv;
		arrays[(int)Mesh.ArrayType.Index] = indices;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		_material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
		_material.SetShaderParameter(SnRows, (float)FinishCheerModel.Messages.Length);
		_material.SetShaderParameter(SnAlpha, 0f);
		_material.SetShaderParameter(SnMessage, BuildAtlas().GetTexture());
		mesh.SurfaceSetMaterial(0, _material);
		Mesh = mesh;
		CastShadow = ShadowCastingSetting.Off;
	}

	// Un rival cruza la meta: otro mensaje
	public void Cross()
	{
		_model.Cross();
		_material?.SetShaderParameter(SnRow, (float)_model.Message);
		Color col = ColorOf(_model.Color);
		_material?.SetShaderParameter(SnColor, new Vector3(col.R, col.G, col.B));
	}

	public static Color ColorOf(CheerColor c) => c switch
	{
		CheerColor.Orange => Palette.FinishCheerOrange,
		CheerColor.Magenta => Palette.FinishCheerMagenta,
		CheerColor.Blue => Palette.FinishCheerBlue,
		_ => Palette.FinishCheerCyan
	};

	public override void _Process(double delta)
	{
		_model.Update(delta);
		if (_model.Alpha == _alpha || _material == null)
			return;
		_alpha = _model.Alpha;
		_material.SetShaderParameter(SnAlpha, _alpha);
	}

	// Los mensajes, uno por fila, en blanco y ajustados al hueco (TextFit, como los carteles); se dibuja una vez
	private SubViewport BuildAtlas()
	{
		int rows = FinishCheerModel.Messages.Length;
		var viewport = new SubViewport
		{
			Name = "CheerAtlas",
			Size = new Vector2I(RowSize.X, RowSize.Y * rows),
			Disable3D = true,
			TransparentBg = false,
			RenderTargetClearMode = SubViewport.ClearMode.Always,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Once
		};
		AddChild(viewport);
		var canvas = new KitScreenCanvas { Name = "Canvas", Viewport = viewport, Paint = PaintAtlas };
		viewport.AddChild(canvas);
		canvas.Redraw();
		return viewport;
	}

	private static void PaintAtlas(KitScreenCanvas s)
	{
		int rows = FinishCheerModel.Messages.Length;
		s.DrawRect(new Rect2(0f, 0f, RowSize.X, RowSize.Y * rows), Palette.HoloAtlasBlank);
		Font font = MenuFonts.Make(MenuFonts.Orbitron, 900, 64f, 0f);
		const int reference = 100;
		for (int i = 0; i < rows; i++)
		{
			string text = FinishCheerModel.Messages[i];
			float widthPerSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, reference).X / reference;
			TextFit fit = TextFit.Fit(widthPerSize, RowSize.Y * 0.86f, RowSize.X * 0.94f);
			int size = Mathf.Max(1, Mathf.RoundToInt(fit.Size));
			float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X * fit.ScaleX;
			float baseline = RowSize.Y * (i + 0.5f) + font.GetAscent(size) * 0.36f;
			s.DrawSetTransform(new Vector2((RowSize.X - width) * 0.5f, baseline), 0f, new Vector2(fit.ScaleX, 1f));
			s.DrawString(font, Vector2.Zero, text, HorizontalAlignment.Left, -1, size, Palette.HoloAtlasInk);
		}
		s.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	private static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);
}
