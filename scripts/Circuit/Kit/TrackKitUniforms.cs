using Godot;

namespace Vectory.Circuit;

// Uniformes globales del kit de circuito (spec docs/circuito-kit-base.md, 4.2), declarados en project.godot:
// vectory_time (el reloj de los elementos, que se congela en pausa), vectory_wetness y vectory_ships (8 × 1, RGBA float:
// por nave s, lateral, velocidad y 1 jugador / 0 rival / −1 vacío). Las naves las pasa Main con SetShip; aquí solo se
// suben, una vez por frame. Sin reglas. Hijo de Track; solo existe si el circuito tiene piezas del kit.
public partial class TrackKitUniforms : Node
{
	public const int MaxShips = 8;

	private static readonly StringName SnTime = "vectory_time";
	private static readonly StringName SnWetness = "vectory_wetness";
	private static readonly StringName SnShips = "vectory_ships";

	private static readonly Color Empty = new(0f, 0f, 0f, -1f);

	public Track Track;
	public float Wetness;

	private Image _image;
	private ImageTexture _texture;

	public override void _Ready()
	{
		_image = Image.CreateEmpty(MaxShips, 1, false, Image.Format.Rgbaf);
		for (int i = 0; i < MaxShips; i++)
			_image.SetPixel(i, 0, Empty);
		_texture = ImageTexture.CreateFromImage(_image);
		RenderingServer.GlobalShaderParameterSet(SnShips, _texture);
		Upload();
	}

	public void SetShip(int slot, float s, float lateral, float speed, bool player)
	{
		if (_image != null && slot >= 0 && slot < MaxShips)
			_image.SetPixel(slot, 0, new Color(s, lateral, speed, player ? 1f : 0f));
	}

	public void ClearShip(int slot)
	{
		if (_image != null && slot >= 0 && slot < MaxShips)
			_image.SetPixel(slot, 0, Empty);
	}

	public override void _Process(double delta) => Upload();

	private void Upload()
	{
		RenderingServer.GlobalShaderParameterSet(SnTime, Track?.Elements?.Time ?? 0f);
		RenderingServer.GlobalShaderParameterSet(SnWetness, Wetness);
		_texture.Update(_image);
	}

	public override void _ExitTree()
	{
		// El reloj vuelve a 0 para la próxima carrera
		RenderingServer.GlobalShaderParameterSet(SnTime, 0f);
	}
}
