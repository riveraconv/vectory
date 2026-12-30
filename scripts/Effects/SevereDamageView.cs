using System;
using Godot;
using Vectory.Circuit;
using Vectory.Core;
using Vectory.Ship;
using NVector3 = System.Numerics.Vector3;

namespace Vectory.Effects;

// Dibuja el daño 3 (spec docs/naves-13-destruccion.md, 3), hijo de CollisionEffects: llamas y brasas en dos MultiMesh, tres
// luces fijas y el aire caliente de tu nave. El humo no: va en el de CollisionEffects, en orden con el del nivel 2. Las
// reglas son de SevereDamageFx y SevereFireLights. Las llamas y las brasas están siempre puestas, y el calor los primeros
// frames, sin tamaño, para que sus shaders se compilen al cargar.
public partial class SevereDamageView : Node3D
{
	private const int Stride = 16;            // transformación (12) e INSTANCE_CUSTOM (4)
	private const int HeatPlanes = 2;
	private const int HeatWarmFrames = 10;
	// Con la misma proporción que las luces de los golpes entre la maqueta y el juego: 34 cd × 70 % allí
	private const float FireEnergy = 6.4f;
	private const float FireRange = 26f;      // m
	private const float FireAttenuation = 1.7f;

	private static readonly StringName SnEdge = "edge_color";
	private static readonly StringName SnMid = "mid_color";
	private static readonly StringName SnCore = "core_color";
	private static readonly StringName SnHalf = "half_size";
	private static readonly StringName SnHeat = "heat";
	private static readonly Aabb Everywhere = new(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f));

	private readonly SevereFireLights _lights = new();
	private readonly OmniLight3D[] _lightNodes = new OmniLight3D[SevereFireLights.Count];
	private readonly MeshInstance3D[] _heat = new MeshInstance3D[HeatPlanes];
	private readonly ShaderMaterial[] _heatMaterials = new ShaderMaterial[HeatPlanes];
	private SevereDamageFx _fx;
	private SevereFlame[] _sheets;
	private MultiMesh _flames, _embers;
	private float[] _flameBuffer, _emberBuffer;
	private int _flamesDrawn, _embersDrawn, _warmFrames;

	public void Setup(SevereDamageFx fx)
	{
		_fx = fx;
		_sheets = new SevereFlame[fx.SheetsPerShip];
		var flame = new ShaderMaterial { Shader = new Shader { Code = FlameShader }, RenderPriority = 1 };
		flame.SetShaderParameter(SnEdge, Raw(Palette.SevereFireEdge));
		flame.SetShaderParameter(SnMid, Raw(Palette.SevereFireMid));
		flame.SetShaderParameter(SnCore, Raw(Palette.SevereFireCore));
		(_flames, _flameBuffer) = AddMulti("SevereFlames", flame, SevereDamageFx.MaxShips * fx.SheetsPerShip);
		var ember = new ShaderMaterial { Shader = new Shader { Code = EmberShader }, RenderPriority = 1 };
		ember.SetShaderParameter(SnHalf, 0.5f * fx.Settings.EmberSize);
		(_embers, _emberBuffer) = AddMulti("SevereEmbers", ember, Math.Max(1, fx.Settings.MaxEmbers));

		for (int i = 0; i < HeatPlanes; i++)
		{
			// Antes que lo transparente (prioridad −1), como el de las toberas: copia la pantalla sin ello
			_heatMaterials[i] = new ShaderMaterial { Shader = ThrusterFlames.HeatShared, RenderPriority = -1 };
			_heatMaterials[i].SetShaderParameter(SnHeat, Vector4.Zero);
			_heat[i] = new MeshInstance3D
			{
				Name = $"SevereHeat{i}",
				Mesh = ThrusterFlames.QuadShared,
				MaterialOverride = _heatMaterials[i],
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Layers = RaceWeather.Layer,
				CustomAabb = Everywhere
			};
			AddChild(_heat[i]);
		}
		for (int i = 0; i < _lightNodes.Length; i++)
		{
			_lightNodes[i] = new OmniLight3D
			{
				Name = $"SevereLight{i}",
				Layers = RaceWeather.Layer,   // fuera de las sondas de reflejo
				LightCullMask = TrackKitBuilder.KitLayers | ShipHull3D.HullLayer | ShipHull3D.RivalLayer,
				LightColor = Palette.SevereFireLight,
				LightEnergy = 0f,
				OmniRange = FireRange,
				OmniAttenuation = FireAttenuation,
				ShadowEnabled = false,
				Visible = false
			};
			AddChild(_lightNodes[i]);
		}
	}

	private (MultiMesh, float[]) AddMulti(string name, ShaderMaterial material, int max)
	{
		var multi = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseCustomData = true,
			Mesh = new QuadMesh { Size = Vector2.One },
			InstanceCount = max,
			VisibleInstanceCount = 1,
			CustomAabb = Everywhere
		};
		var buffer = new float[max * Stride];
		RenderingServer.MultimeshSetBuffer(multi.GetRid(), new ReadOnlySpan<float>(buffer));
		AddChild(new MultiMeshInstance3D
		{
			Name = name,
			Multimesh = multi,
			MaterialOverride = material,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Layers = RaceWeather.Layer,
			CustomAabb = Everywhere
		});
		return (multi, buffer);
	}

	// Cada frame, después de avanzar SevereDamageFx. eye: la cámara
	public void Draw(Vector3 eye, float dt)
	{
		DrawFlames();
		DrawEmbers();
		DrawLights(dt);
		DrawHeat(eye);
	}

	private void DrawFlames()
	{
		int count = 0;
		for (int s = 0; s < _fx.Ships; s++)
		{
			if (!_fx.Ship(s).ShowFire)
				continue;
			int sheets = _fx.Flames(s, _sheets);
			for (int k = 0; k < sheets; k++)
			{
				ref readonly SevereFlame f = ref _sheets[k];
				int o = count++ * Stride;
				// La columna X lleva el brillo y la Y, el eje: el shader los lee de ahí
				Row(_flameBuffer, o, f.Intensity, f.Axis.X, 0f, f.Base.X);
				Row(_flameBuffer, o + 4, 0f, f.Axis.Y, 0f, f.Base.Y);
				Row(_flameBuffer, o + 8, 0f, f.Axis.Z, 1f, f.Base.Z);
				Row(_flameBuffer, o + 12, f.Width, f.Height, f.Time, f.Seed);
			}
		}
		Upload(_flames, _flameBuffer, count, ref _flamesDrawn);
	}

	private void DrawEmbers()
	{
		int count = _fx.EmberCount;
		Color hot = Palette.SevereEmberHot, cold = Palette.SevereEmberCold;
		for (int i = 0; i < count; i++)
		{
			ref readonly SevereEmber e = ref _fx.Ember(i);
			NVector3 at = _fx.PositionOf(e);
			float bright = _fx.BrightnessOf(e), u = e.Age / e.Life;
			int o = i * Stride;
			Row(_emberBuffer, o, 1f, 0f, 0f, at.X);
			Row(_emberBuffer, o + 4, 0f, 1f, 0f, at.Y);
			Row(_emberBuffer, o + 8, 0f, 0f, 1f, at.Z);
			Row(_emberBuffer, o + 12, bright * Mathf.Lerp(hot.R, cold.R, u), bright * Mathf.Lerp(hot.G, cold.G, u),
				bright * Mathf.Lerp(hot.B, cold.B, u), 1f);
		}
		Upload(_embers, _emberBuffer, count, ref _embersDrawn);
	}

	private void DrawLights(float dt)
	{
		_lights.Update(_fx, dt);
		for (int i = 0; i < _lightNodes.Length; i++)
		{
			OmniLight3D light = _lightNodes[i];
			int slot = _lights.SlotOf(i);
			float energy = slot < 0 ? 0f
				: _lights.LevelOf(i) * (FireEnergy * _fx.LightStrength(slot) + CrashLightPool.Energy * _fx.Flash(slot));
			bool on = energy > 0f;
			if (light.Visible != on)
				light.Visible = on;
			if (!on)
				continue;
			light.GlobalPosition = G(_fx.LightPosition(slot));
			light.LightEnergy = energy;
		}
	}

	// Solo el de tu nave, y no en cabina: el fuego queda detrás
	private void DrawHeat(Vector3 eye)
	{
		if (_warmFrames < HeatWarmFrames)
		{
			_warmFrames++;
			return;
		}
		int own = -1;
		for (int s = 0; s < _fx.Ships && own < 0; s++)
			if (_fx.Ship(s).Own && _fx.Ship(s).ShowFire)
				own = s;
		for (int i = 0; i < HeatPlanes; i++)
		{
			Vector3 at = own >= 0 ? G(_fx.HeatPosition(own, i)) : Vector3.Zero;
			float strength = own >= 0 ? _fx.HeatAt(own, eye.DistanceTo(at)) : 0f;
			bool on = strength > 0f;
			if (_heat[i].Visible != on)
				_heat[i].Visible = on;
			if (!on)
				continue;
			_heat[i].GlobalPosition = at;
			_heatMaterials[i].SetShaderParameter(SnHeat,
				new Vector4(_fx.Settings.HeatWidth, _fx.Settings.HeatHeight, strength, _fx.TimeOf(own) + 3f * i));
		}
	}

	// Sin nada, queda una instancia a cero: no se ve, y su shader sigue compilado
	private static void Upload(MultiMesh multi, float[] buffer, int count, ref int drawn)
	{
		if (count == 0)
		{
			if (drawn == 0)
				return;
			Array.Clear(buffer, 0, Stride);
		}
		RenderingServer.MultimeshSetBuffer(multi.GetRid(), new ReadOnlySpan<float>(buffer));
		if (Math.Max(1, count) != Math.Max(1, drawn))
			multi.VisibleInstanceCount = Math.Max(1, count);
		drawn = count;
	}

	private static void Row(float[] buffer, int o, float x, float y, float z, float w)
	{
		buffer[o] = x;
		buffer[o + 1] = y;
		buffer[o + 2] = z;
		buffer[o + 3] = w;
	}

	private static Vector3 G(NVector3 v) => new(v.X, v.Y, v.Z);
	private static Vector3 Raw(Color c) => new(c.R, c.G, c.B);

	// Lámina de fuego de la maqueta (flames): sobre su base, girada hacia la cámara alrededor de su eje, con lenguas de ruido que
	// suben. Vista de punta (tumbada, desde detrás) no se queda en nada: se levanta lo justo para que se vea su grueso.
	// INSTANCE_CUSTOM: ancho, alto, tiempo del ruido y semilla
	private const string FlameShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
uniform vec3 edge_color;
uniform vec3 mid_color;
uniform vec3 core_color;
varying flat vec3 data;
// Con enteros: con fract(sin()), el redondeo daba valores distintos a los dos lados de una celda y la llama salía a cuadros
float hash(vec2 p) {
	uvec2 q = uvec2(ivec2(p)) * uvec2(1597334673u, 3812015801u);
	uint n = (q.x ^ q.y) * 1597334673u;
	n ^= n >> 15u;
	return float(n >> 8u) / 16777215.0;
}
float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
float fbm(vec2 p) { return noise(p) * 0.55 + noise(p * 2.1 + 3.0) * 0.28 + noise(p * 4.4 + 9.0) * 0.17; }
void vertex() {
	vec3 base = MODEL_MATRIX[3].xyz;
	vec3 up = MODEL_MATRIX[1].xyz;
	vec3 to_eye = normalize(INV_VIEW_MATRIX[3].xyz - base);
	vec3 side = up - to_eye * dot(up, to_eye);
	float seen = length(side);
	vec3 rise = normalize(mix(INV_VIEW_MATRIX[1].xyz, side / max(seen, 1e-4), smoothstep(0.1, 0.5, seen)));
	vec3 right = normalize(cross(rise, to_eye));
	float thick = max(0.0, 0.55 * INSTANCE_CUSTOM.x - seen * INSTANCE_CUSTOM.y);
	vec3 world = base + right * (VERTEX.x * INSTANCE_CUSTOM.x)
		+ (up * INSTANCE_CUSTOM.y + rise * thick) * (VERTEX.y + 0.5);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
	data = vec3(INSTANCE_CUSTOM.zw, MODEL_MATRIX[0].x);
}
void fragment() {
	float time = data.x;
	float seed = data.y;
	float y = clamp(1.0 - UV.y, 0.0, 1.0);
	vec2 q = vec2((UV.x - 0.5) * 2.0, y);
	q.x += (fbm(vec2(q.x * 1.3 + seed, y * 2.2 - time * 1.7)) - 0.5) * 1.1 * y;
	float w = 0.62 * pow(1.0 - y, 0.75) * smoothstep(-0.02, 0.14, y) + 0.02;
	float b = 1.0 - abs(q.x) / w;
	float t = fbm(vec2(q.x * 2.6 + seed * 3.0, y * 3.2 - time * 2.9));
	float f = clamp(b, 0.0, 1.0) * 1.25 + (t - 0.62) * (1.1 + 1.5 * y);
	f *= 1.0 - smoothstep(0.55, 1.0, y);
	vec3 c = mix(edge_color, mid_color, smoothstep(0.15, 0.55, f));
	c = mix(c, core_color, smoothstep(0.55, 1.05, f) * (1.0 - y * 0.8));
	ALBEDO = c * data.z * (1.1 + 1.5 * smoothstep(0.4, 1.0, f));
	ALPHA = smoothstep(0.12, 0.75, f);
}
";

	// Brasa: un punto redondo de cara a la cámara, en suma. INSTANCE_CUSTOM: su color, ya con su brillo, y su escala
	private const string EmberShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
uniform float half_size;
varying flat vec3 tint;
void vertex() {
	vec2 p = VERTEX.xy * 2.0 * half_size * INSTANCE_CUSTOM.w;
	vec3 world = MODEL_MATRIX[3].xyz + INV_VIEW_MATRIX[0].xyz * p.x + INV_VIEW_MATRIX[1].xyz * p.y;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
	tint = INSTANCE_CUSTOM.xyz;
}
void fragment() {
	float d = length(UV - 0.5) * 2.0;
	ALBEDO = tint;
	ALPHA = d < 0.35 ? mix(1.0, 0.5, d / 0.35) : 0.5 * clamp((1.0 - d) / 0.65, 0.0, 1.0);
}
";
}
