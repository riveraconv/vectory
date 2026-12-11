using Godot;

namespace Vectory.Circuit;

// Uniformes globales del kit de circuito (spec docs/circuito-kit-base.md, 4.2), declarados en project.godot:
// vectory_time (el reloj de los elementos, que se congela en pausa), vectory_wetness y vectory_ships (8 × 2, RGBA float:
// fila 0, por nave s, lateral, velocidad y 1 jugador / 0 rival / −1 vacío; fila 1, su contacto con el piano en R, spec
// circuito-suelo-pianos-barrera 8.3). Las naves las pasa Main con SetShip; aquí solo se suben, una vez por frame. El
// destello de la barrera (8.1), uno por lado: vectory_barrier_flash_left / _right (s del impacto, radio, intensidad). Para las luces animadas (spec circuito-suelo-pianos-barrera, 7 y 4.5): vectory_player (tu s,
// la vuelta, el medio ancho y si hay nave), vectory_barrier_lights (la fila de luces de la barrera y su energía) y
// vectory_blink (su parpadeo); los dos últimos, una vez al montar. Naranja de los tramos de curva (15.1.4), una vez al
// montar: vectory_orange_spans (por texel inicio, largo, lado +1 derecha / −1 izquierda, fundido; largo 0, nada) y
// vectory_orange_lights (el factor de cada luz de la fila: R la derecha, G la izquierda). vectory_track_lights (las luces
// de la pista de la ambientación, spec circuito-luz-ambiente 4.5) y vectory_fog (su niebla, para los aditivos), una vez al
// montar; al salir vuelven a 1 y a sin niebla. Sin reglas. Hijo de Track; solo existe si el circuito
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
	private static readonly StringName SnFlashLeft = "vectory_barrier_flash_left";
	private static readonly StringName SnFlashRight = "vectory_barrier_flash_right";
	private static readonly StringName SnOrangeSpans = "vectory_orange_spans";
	private static readonly StringName SnOrangeLights = "vectory_orange_lights";
	private static readonly StringName SnTrackLights = "vectory_track_lights";
	private static readonly StringName SnFog = "vectory_fog";

	private static readonly Color Empty = new(0f, 0f, 0f, -1f);

	public Track Track;
	public float Wetness;
	public KitLightRow LightRow;
	public float LightEnergy;      // la de las pintadas (la de las reales × Track.KitPaintedGlow)
	public KitBlinkSettings Blink = new();
	public float BlurStretch;   // con el difuminado entero, la estela de detrás de cada mancha pintada es 1 + esto veces más larga
	public CurveOrangeSpans Orange = CurveOrangeSpans.Empty;
	// Luces de la pista de la ambientación (spec circuito-luz-ambiente, 4.5): vectory_track_lights, una vez al montar
	public float TrackLights = 1f;
	// Su niebla para los shaders aditivos (vectory_fog: de, a, 1 si la hay), una vez al montar; al salir, sin niebla
	public Vector4 Fog = Vector4.Zero;

	private Image _image;
	private ImageTexture _texture;
	private ImageTexture _orangeSpans;
	private ImageTexture _orangeLights;
	private float _playerS;
	private float _blur;
	private float _tunnelGroup;
	private bool _hasPlayer;
	private Vector4 _flashLeft;
	private Vector4 _flashRight;

	public override void _Ready()
	{
		_image = Image.CreateEmpty(MaxShips, 2, false, Image.Format.Rgbaf);
		for (int i = 0; i < MaxShips; i++)
		{
			_image.SetPixel(i, 0, Empty);
			_image.SetPixel(i, 1, Colors.Transparent);
		}
		_texture = ImageTexture.CreateFromImage(_image);
		RenderingServer.GlobalShaderParameterSet(SnShips, _texture);
		RenderingServer.GlobalShaderParameterSet(SnBarrierLights, LightRow.IsValid
			? new Vector4(LightRow.Spacing, LightRow.Offset, LightRow.Count, LightEnergy)
			: Vector4.Zero);
		RenderingServer.GlobalShaderParameterSet(SnBlink, new Vector4(Blink.Period, Blink.Duty, Blink.Fade, Blink.Low));
		RenderingServer.GlobalShaderParameterSet(SnTrackLights, TrackLights);
		RenderingServer.GlobalShaderParameterSet(SnFog, Fog);
		UploadOrange();
		Upload();
	}

	private void UploadOrange()
	{
		CurveOrangeSpans orange = Orange ?? CurveOrangeSpans.Empty;
		var spans = Image.CreateEmpty(Mathf.Max(1, orange.Spans.Count), 1, false, Image.Format.Rgbaf);
		spans.SetPixel(0, 0, Colors.Transparent);
		for (int i = 0; i < orange.Spans.Count; i++)
		{
			OrangeSpan span = orange.Spans[i];
			spans.SetPixel(i, 0, new Color(span.Start, span.Length, span.Side == KitSide.Right ? 1f : -1f, orange.Fade));
		}
		_orangeSpans = ImageTexture.CreateFromImage(spans);
		RenderingServer.GlobalShaderParameterSet(SnOrangeSpans, _orangeSpans);

		int count = LightRow.IsValid ? LightRow.Count : 0;
		var lights = Image.CreateEmpty(Mathf.Max(1, count), 1, false, Image.Format.Rgbaf);
		lights.SetPixel(0, 0, Colors.Transparent);
		for (int j = 0; j < count; j++)
		{
			float s = LightRow.Offset + j * LightRow.Spacing;
			lights.SetPixel(j, 0, new Color(orange.Factor(s, KitSide.Right), orange.Factor(s, KitSide.Left), 0f, 0f));
		}
		_orangeLights = ImageTexture.CreateFromImage(lights);
		RenderingServer.GlobalShaderParameterSet(SnOrangeLights, _orangeLights);
	}

	// kerbHit: su contacto con el piano (0–1)
	public void SetShip(int slot, float s, float lateral, float speed, bool player, float kerbHit = 0f)
	{
		if (_image != null && slot >= 0 && slot < MaxShips)
		{
			_image.SetPixel(slot, 0, new Color(s, lateral, speed, player ? 1f : 0f));
			_image.SetPixel(slot, 1, new Color(kerbHit, 0f, 0f, 0f));
		}
		if (player)
		{
			_playerS = s;
			_hasPlayer = true;
		}
	}

	// Difuminado de las luces de la barrera por la velocidad de tu nave (0–1)
	public void SetBlur(float blur) => _blur = blur;

	// Cuánto ha pasado el grupo de luces reales al túnel del kit (spec circuito-tunel-wipeout 5.3, TunnelLightLayout.
	// GroupWeight): la fila de la barrera se pinta entera con 1. Solo cambia el reparto entre reales y pintadas, no el
	// estiramiento del difuminado
	public void SetTunnelGroup(float group) => _tunnelGroup = group;

	public void ClearShip(int slot)
	{
		if (_image != null && slot >= 0 && slot < MaxShips)
		{
			_image.SetPixel(slot, 0, Empty);
			_image.SetPixel(slot, 1, Colors.Transparent);
		}
	}

	// Destello de un lado: s del impacto, radio e intensidad máxima (0: nada)
	public void SetFlash(BarrierSide side, float center, float radius, float peak)
	{
		var v = new Vector4(center, radius, peak, 0f);
		if (side == BarrierSide.Left)
			_flashLeft = v;
		else
			_flashRight = v;
	}

	public override void _Process(double delta) => Upload();

	private void Upload()
	{
		RenderingServer.GlobalShaderParameterSet(SnTime, Track?.Elements?.Time ?? 0f);
		RenderingServer.GlobalShaderParameterSet(SnWetness, Wetness);
		RenderingServer.GlobalShaderParameterSet(SnPlayer, new Vector4(_playerS, Track?.LapLength ?? 0f,
			(Track?.TrackWidth ?? 0f) * 0.5f, _hasPlayer ? 1f : 0f));
		RenderingServer.GlobalShaderParameterSet(SnMotion, new Vector4(TrackLightPool.CombinedBlur(_blur, _tunnelGroup),
			1f + _blur * BlurStretch, 0f, 0f));
		RenderingServer.GlobalShaderParameterSet(SnFlashLeft, _flashLeft);
		RenderingServer.GlobalShaderParameterSet(SnFlashRight, _flashRight);
		_texture.Update(_image);
	}

	public override void _ExitTree()
	{
		// El reloj vuelve a 0 para la próxima carrera
		RenderingServer.GlobalShaderParameterSet(SnTime, 0f);
		RenderingServer.GlobalShaderParameterSet(SnPlayer, Vector4.Zero);
		RenderingServer.GlobalShaderParameterSet(SnBarrierLights, Vector4.Zero);
		RenderingServer.GlobalShaderParameterSet(SnMotion, Vector4.Zero);
		RenderingServer.GlobalShaderParameterSet(SnFlashLeft, Vector4.Zero);
		RenderingServer.GlobalShaderParameterSet(SnFlashRight, Vector4.Zero);
		RenderingServer.GlobalShaderParameterSet(SnTrackLights, 1f);
		RenderingServer.GlobalShaderParameterSet(SnFog, Vector4.Zero);
	}
}
