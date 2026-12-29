using System;
using Godot;
using Vectory.Circuit;
using Vectory.Core;
using Vectory.Rivals;
using Vectory.Settings;
using Vectory.Ship;
using NVector3 = System.Numerics.Vector3;

namespace Vectory.Effects;

// El vapor de las bocas de todas las naves (spec docs/naves-7-idle.md, 5.4), hijo de Main: un solo MultiMesh, de lejos a
// cerca. Lee tu nave y los rivales cuando ya se han movido, se lo pasa a VaporField, que tiene las reglas, y lo dibuja. Con
// la pausa no avanza. Siempre está puesto: sin vapor queda una instancia vacía, para que su shader se compile al cargar.
public partial class VaporView : MultiMeshInstance3D
{
	private const int Stride = 20;   // transformación (12), color (4) e INSTANCE_CUSTOM (4)
	// Lo último de su prioridad: encima de las llamas, que son en suma (y del calor, que va antes con −1)
	private const float Sorting = 150000f;

	// Luz que recibe, como en la maqueta: de noche, la de la pista; de día, según lo alto que esté el sol
	private const float NightLight = 0.4f;
	private const float DayLight = 0.48f;
	private const float DayLightSun = 0.38f;
	private const float AmbienceTint = 0.6f;   // cuánto toma el color del sol y del cielo
	private const float FlameCover = 0.5f;     // cuánto tapa el tinte de la llama a esa luz

	private static readonly StringName SnAtlas = "atlas";
	private static readonly Aabb Everywhere = new(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f));

	private readonly float[] _buffer = new float[VaporField.MaxPuffs * Stride];
	private readonly float[] _depth = new float[VaporField.MaxPuffs];
	private readonly int[] _order = new int[VaporField.MaxPuffs];

	private Track _track;
	private Player _player;
	private RivalField _rivals;
	private VaporField _field;
	private MultiMesh _multi;
	private LiftState[] _lifts;
	private int[] _respawns;
	private float[] _opacity;
	private NVector3[] _flames;   // color de su llama, lineal
	private NVector3 _outside;    // luz fuera del túnel y dentro, lineales
	private NVector3 _inside;
	private int _drawn = -1;

	// clouds: la textura de las 4 nubes del humo de daños
	public void Setup(Track track, Player player, RivalField rivals, Texture2D clouds)
	{
		_track = track;
		_player = player;
		_rivals = rivals;
		// Después de las naves y de las cámaras
		ProcessPriority = 1;

		int ships = 1 + (rivals?.Ships.Count ?? 0);
		_field = new VaporField(ships, new Random(), track.Frame);
		_lifts = new LiftState[ships];
		_respawns = new int[ships];
		_opacity = new float[ships];
		_flames = new NVector3[ships];
		SetLight(track.Ambience);

		_multi = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			UseCustomData = true,
			Mesh = new QuadMesh { Size = Vector2.One },
			InstanceCount = VaporField.MaxPuffs,
			CustomAabb = Everywhere
		};
		var material = new ShaderMaterial { Shader = new Shader { Code = VaporShader } };
		material.SetShaderParameter(SnAtlas, clouds);
		Multimesh = _multi;
		MaterialOverride = material;
		CastShadow = ShadowCastingSetting.Off;
		Layers = RaceWeather.Layer;   // no la ven las sondas de reflejo: se quedarían con el vapor de la parrilla
		CustomAabb = Everywhere;
		SortingOffset = Sorting;
		Draw(null, 0f);
	}

	public override void _Process(double delta)
	{
		if (_field == null)
			return;
		float dt = (float)delta;
		IdleSettings settings = _player.BuildIdleSettings();
		_field.Update(dt);

		System.Numerics.Vector2 v = _player.PlanVelocity;
		Feed(0, _player.Hull, _player.Lift, _player.Physics, new NVector3(v.X, _player.VerticalSpeed, v.Y), 0f, _player.Respawns, settings, dt);
		for (int i = 1; i < _lifts.Length; i++)
		{
			RivalShip ship = _rivals.Ships[i - 1];
			RivalCar car = ship.Car;
			v = car.Dynamics.Velocity;
			Feed(i, ship.Hull, ship.Lift, car.Physics, new NVector3(v.X, car.Physics.Vertical.VerticalSpeed, v.Y), ship.CameraDistance,
				car.Respawns, settings, dt);
		}
		Draw(GetViewport().GetCamera3D(), settings.Vapor);
	}

	private void Feed(int index, Spaceship ship, LiftState lift, ShipPhysics physics, NVector3 velocity, float distance, int respawns,
		in IdleSettings settings, float dt)
	{
		// Recolocada o con otro casco (F10): sin su vapor de antes
		if (lift != _lifts[index] || respawns != _respawns[index])
		{
			_field.Clear(index);
			_lifts[index] = lift;
			_respawns[index] = respawns;
			_flames[index] = Linear(ship.Visual.Idle.FlameWith(ship.Visual.Thrusters.Colors).Out);
		}
		_opacity[index] = ship.HullOpacity;
		if (!physics.HasSurface)
			return;
		Transform3D hull = ship.DrawnTransform;
		Basis b = hull.Basis;
		var pose = new ShipPose(N(hull.Origin), N(b.X.Normalized()), N(b.Y.Normalized()), N(b.Z.Normalized()));
		float quality = settings.Vapor > 0f && ship.Visible ? ActiveSettings.Particles : 0f;
		_field.Emit(index, lift, ship.Visual.Idle, new VaporShip(pose, velocity, physics.Surface, distance, quality, settings.Flame), dt);
	}

	private void Draw(Camera3D camera, float strength)
	{
		int count = camera != null ? _field.Count : 0;
		if (count == 0)
		{
			if (_drawn == 0)
				return;
			Array.Clear(_buffer, 0, Stride);
		}
		else
		{
			Fill(count, N(camera.GlobalPosition), strength);
		}
		RenderingServer.MultimeshSetBuffer(_multi.GetRid(), new ReadOnlySpan<float>(_buffer));
		int visible = Math.Max(1, count);
		if (_drawn < 0 || visible != Math.Max(1, _drawn))
			_multi.VisibleInstanceCount = visible;
		_drawn = count;
	}

	private void Fill(int count, NVector3 eye, float strength)
	{
		for (int i = 0; i < count; i++)
		{
			_order[i] = i;
			_depth[i] = -_field.DistanceSquared(i, eye.X, eye.Y, eye.Z);
		}
		Array.Sort(_depth, _order, 0, count);
		NVector3 light = NVector3.Lerp(_inside, _outside, _track.TunnelSunFactor);
		VaporSprite p = default;
		float[] buffer = _buffer;
		for (int q = 0, o = 0; q < count; q++, o += Stride)
		{
			_field.Read(_order[q], ref p);
			ref readonly NVector3 flame = ref _flames[p.Ship];
			float white = 1f - FlameCover * MathF.Min(1f, p.Tint);
			// La columna Y lleva la normal de la pista: el shader la lee de ahí
			buffer[o] = 1f; buffer[o + 1] = p.Normal.X; buffer[o + 2] = 0f; buffer[o + 3] = p.Position.X;
			buffer[o + 4] = 0f; buffer[o + 5] = p.Normal.Y; buffer[o + 6] = 0f; buffer[o + 7] = p.Position.Y;
			buffer[o + 8] = 0f; buffer[o + 9] = p.Normal.Z; buffer[o + 10] = 1f; buffer[o + 11] = p.Position.Z;
			buffer[o + 12] = light.X * white + flame.X * p.Tint;
			buffer[o + 13] = light.Y * white + flame.Y * p.Tint;
			buffer[o + 14] = light.Z * white + flame.Z * p.Tint;
			buffer[o + 15] = MathF.Min(1f, p.Opacity * strength * _opacity[p.Ship]);
			buffer[o + 16] = p.Rotation; buffer[o + 17] = p.Tile;
			buffer[o + 18] = p.Radius; buffer[o + 19] = p.Height;
		}
	}

	// Blanco frío con la luz de la ambientación. Dentro del túnel no llega el sol: la de noche
	private void SetLight(TrackAmbience ambience)
	{
		NVector3 white = C(Palette.IdleVapor);
		_inside = Linear(white) * NightLight;
		_outside = _inside;
		if (ambience == null)
			return;
		NVector3 sky = (Tone(C(ambience.SunColor)) + Tone(C(ambience.AmbientSky))) * 0.5f;
		float light = ambience.IsNight
			? NightLight
			: DayLight + DayLightSun * MathF.Max(0f, MathF.Sin(ambience.SunElevationDeg * MathF.PI / 180f));
		_outside = Linear(NVector3.Lerp(white, sky, AmbienceTint)) * light;
	}

	// Solo el tono: el canal más alto, a 1
	private static NVector3 Tone(NVector3 c) => c / MathF.Max(1e-3f, MathF.Max(c.X, MathF.Max(c.Y, c.Z)));

	private static NVector3 Linear(NVector3 c) => C(new Color(c.X, c.Y, c.Z).SrgbToLinear());
	private static NVector3 C(Color c) => new(c.R, c.G, c.B);
	private static NVector3 N(Vector3 v) => new(v.X, v.Y, v.Z);

	// Cuadrado de cara a la cámara. COLOR: color lineal y opacidad; INSTANCE_CUSTOM: giro, nube, radio y altura del centro
	// sobre la pista. Se funde con el suelo por la altura de cada píxel, y al acercarse a la cámara.
	private const string VaporShader = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, skip_vertex_transform;
uniform sampler2D atlas : filter_linear_mipmap, repeat_disable;
varying vec4 tint;
varying float height;
varying flat float shade;
void vertex() {
	float a = INSTANCE_CUSTOM.x;
	vec2 p = VERTEX.xy * 2.0 * INSTANCE_CUSTOM.z;
	vec2 q = vec2(p.x * cos(a) - p.y * sin(a), p.x * sin(a) + p.y * cos(a));
	vec3 offset = INV_VIEW_MATRIX[0].xyz * q.x + INV_VIEW_MATRIX[1].xyz * q.y;
	height = INSTANCE_CUSTOM.w + dot(offset, MODEL_MATRIX[1].xyz);
	VERTEX = (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz + offset, 1.0)).xyz;
	float tile = INSTANCE_CUSTOM.y;
	UV = vec2(mod(tile, 2.0), floor(tile / 2.0)) * 0.5 + UV * 0.5;
	tint = COLOR;
	shade = 0.85 + 0.1 * tile;
}
void fragment() {
	vec4 t = texture(atlas, UV);
	// Volumen: cada nube con su tono, y más oscuro abajo
	ALBEDO = tint.rgb * (0.3 + 0.8 * t.r) * shade * mix(0.68, 1.06, smoothstep(0.0, 1.3, height));
	ALPHA = tint.a * t.a * smoothstep(0.0, 0.3, height) * smoothstep(2.0, 3.0, length(VERTEX));
}
";
}
