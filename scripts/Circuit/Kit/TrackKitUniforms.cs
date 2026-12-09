using Godot;

namespace Vectory.Circuit;

// Uniformes globales del kit de circuito (spec docs/circuito-kit-base.md, 4.2), declarados en project.godot:
// vectory_time (el reloj de los elementos, que se congela en pausa), vectory_wetness y vectory_ships (8 × 1, RGBA float:
// por nave s, lateral, velocidad y 1 jugador / 0 rival / −1 vacío). Las naves las pasa Main con SetShip; aquí solo se
// suben, una vez por frame. Para las luces animadas (spec circuito-suelo-pianos-barrera, 7 y 4.5): vectory_player (tu s,
// la vuelta, el medio ancho y si hay nave), vectory_barrier_lights (la fila de luces de la barrera y su energía) y
// vectory_blink (su parpadeo); los dos últimos, una vez al montar. Sin reglas. Hijo de Track; solo existe si el circuito
// tiene piezas del kit.
public partial class TrackKitUniforms : Node
{
	public const int MaxShips = 8;

	private static readonly StringName SnTime = "vectory_time";
	private static readonly StringName SnWetness = "vectory_wetness";
	private static readonly StringName SnShips = "vectory_ships";
	private static readonly StringName SnPlayer = "vectory_player";
	private static readonly StringName SnBarrierLights = "vectory_barrier_lights";
	private static readonly StringName SnBlink = "vectory_blink";
	private static readonly StringName SnMotion = "vectory_motion";

	private static readonly Color Empty = new(0f, 0f, 0f, -1f);

	public Track Track;
	public float Wetness;
	public KitLightRow LightRow;
	public float LightEnergy;      // la de las pintadas (la de las reales × Track.KitPaintedGlow)
	public KitBlinkSettings Blink = new();
	public float BlurStretch;   // con el difuminado entero, la estela de detrás de cada mancha pintada es 1 + esto veces más larga

	private Image _image;
	private ImageTexture _texture;
	private float _playerS;
	private float _blur;
	private bool _hasPlayer;

	public override void _Ready()
	{
		_image = Image.CreateEmpty(MaxShips, 1, false, Image.Format.Rgbaf);
		for (int i = 0; i < MaxShips; i++)
			_image.SetPixel(i, 0, Empty);
		_texture = ImageTexture.CreateFromImage(_image);
		RenderingServer.GlobalShaderParameterSet(SnShips, _texture);
		RenderingServer.GlobalShaderParameterSet(SnBarrierLights, LightRow.IsValid
			? new Vector4(LightRow.Spacing, LightRow.Offset, LightRow.Count, LightEnergy)
			: Vector4.Zero);
		RenderingServer.GlobalShaderParameterSet(SnBlink, new Vector4(Blink.Period, Blink.Duty, Blink.Fade, Blink.Low));
		Upload();
	}

	public void SetShip(int slot, float s, float lateral, float speed, bool player)
	{
		if (_image != null && slot >= 0 && slot < MaxShips)
			_image.SetPixel(slot, 0, new Color(s, lateral, speed, player ? 1f : 0f));
		if (player)
		{
			_playerS = s;
			_hasPlayer = true;
		}
	}

	// Difuminado de las luces de la barrera por la velocidad de tu nave (0–1)
	public void SetBlur(float blur) => _blur = blur;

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
		RenderingServer.GlobalShaderParameterSet(SnPlayer, new Vector4(_playerS, Track?.LapLength ?? 0f,
			(Track?.TrackWidth ?? 0f) * 0.5f, _hasPlayer ? 1f : 0f));
		RenderingServer.GlobalShaderParameterSet(SnMotion, new Vector4(_blur, 1f + _blur * BlurStretch, 0f, 0f));
		_texture.Update(_image);
	}

	public override void _ExitTree()
	{
		// El reloj vuelve a 0 para la próxima carrera
		RenderingServer.GlobalShaderParameterSet(SnTime, 0f);
		RenderingServer.GlobalShaderParameterSet(SnPlayer, Vector4.Zero);
		RenderingServer.GlobalShaderParameterSet(SnBarrierLights, Vector4.Zero);
		RenderingServer.GlobalShaderParameterSet(SnMotion, Vector4.Zero);
	}
}
