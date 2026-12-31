using System;
using System.Collections.Generic;
using Godot;
using Vectory.Settings;
using Vectory.Ship;
using NVector3 = System.Numerics.Vector3;

namespace Vectory.Effects;

// Lo que la nave sabe en este frame, para sus thrusters de sustentación. Near: lleva luz y calor (la tuya y los rivales
// más cercanos)
public readonly record struct LiftView(IdleSettings Settings, float Distance, bool Near, bool Night);

// Thrusters de sustentación de una nave (spec docs/naves-7-idle.md, 5.2 y 5.3), hijo de su Spaceship. Todas las llamas van
// en un MultiMesh (penacho y núcleo de cada boca), que flota con el casco. La luz y el calor, uno por nave, son nodos aparte
// que Spaceship cuelga de sí misma: no se mueven con el idle, que es lo caro (historial). También enciende las gargantas del
// casco. Solo dibuja: las reglas están en LiftState y LiftFlame. Apagado se queda puesto, a 0.
public partial class LiftThrusters : MultiMeshInstance3D
{
	public const int MaxMouths = 8;
	private const int FlameLayers = 2;   // penacho y núcleo
	private const int Stride = 16;    // transformación (12) + INSTANCE_CUSTOM (4)
	private const int ConeSegments = 20;
	private const int ConeRings = 10;

	// Núcleo, respecto al penacho
	private const float CoreRadius = 0.5f;
	private const float CoreLength = 0.55f;
	private const float CoreBrightness = 0.6f;

	private const float ScrollSpeed = 9f;     // celdas de ruido por segundo
	private const float ScrollPeriod = 64f;   // el ruido del shader se repite aquí: sin salto

	private const float LightHeight = 0.75f;   // m sobre la pista
	private const float LightRange = 14f;
	private const float LightAttenuation = 1.8f;

	// Calor: más suave que el de las toberas, y del tamaño de la panza (m)
	private const float HeatStrength = 0.25f;
	private const float HeatMaxPower = 1.4f;
	private const float HeatWidthBase = 1f;
	private const float HeatWidthReach = 2.6f;
	private const float HeatHeight = 1.8f;

	// Cambios que no se ven y no se escriben: relativo, y más grande con la nave lejos
	private const float LightEpsilon = 0.02f;
	private const float ThroatEpsilon = 0.04f;
	private const float ThroatFarEpsilon = 0.25f;

	private static readonly StringName SnCore = "col_core";
	private static readonly StringName SnMid = "col_mid";
	private static readonly StringName SnOut = "col_out";
	private static readonly StringName SnHeat = "heat";

	private static ArrayMesh _cone;
	private static Shader _shader;

	private readonly float[] _buffer = new float[MaxMouths * FlameLayers * Stride];
	private readonly float[] _throatWritten = new float[MaxMouths];
	private readonly MultiMesh _multi;
	private readonly ShaderMaterial _material;
	private readonly ShaderMaterial _heatMaterial;
	private readonly ThrusterFxSettings _heatSettings;
	private readonly float _trackY;
	private ShipHull3D _hull;
	private int _mouths;
	private float _heatWidth;
	private float _time;
	private float _scroll;
	private float _sinceWrite;
	private float _near;
	private float _lightWritten;
	private bool _lit;   // hay llama en el búfer
	private bool _exterior = true;
	private bool _heatVisible;

	// Los cuelga Spaceship de sí misma
	public OmniLight3D Light { get; }
	public MeshInstance3D Heat { get; }

	// Lo pide Godot para sus clases; en el juego se usa el otro
	public LiftThrusters() : this(ShipHull3D.HullLayer, -2f, 0f, null)
	{
	}

	// phase: desfase del titileo, para que dos naves no vayan a la vez. heatSettings: las reglas del calor de las toberas
	public LiftThrusters(uint hullLayer, float trackY, float phase, ThrusterFxSettings heatSettings)
	{
		_trackY = trackY;
		_time = phase;
		_heatSettings = heatSettings ?? ThrusterFxSettings.Default;
		_cone ??= ThrusterFlames.BuildCone(ConeSegments, ConeRings);
		_shader ??= new Shader { Code = FlameShader };

		_multi = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseCustomData = true,
			Mesh = _cone,
			InstanceCount = MaxMouths * FlameLayers,
			VisibleInstanceCount = 0
		};
		_material = new ShaderMaterial { Shader = _shader };
		Name = "LiftThrusters";
		Multimesh = _multi;
		MaterialOverride = _material;
		CastShadow = ShadowCastingSetting.Off;

		Light = new OmniLight3D
		{
			Name = "LiftLight",
			Position = new Vector3(0f, trackY + LightHeight, 0f),
			OmniRange = LightRange,
			OmniAttenuation = LightAttenuation,
			ShadowEnabled = false,
			LightCullMask = ShipWorldLights.TrackLightLayer | hullLayer,
			LightEnergy = 0f,
			Visible = false
		};
		_heatMaterial = new ShaderMaterial { Shader = ThrusterFlames.HeatShared, RenderPriority = -1 };
		Heat = new MeshInstance3D
		{
			Name = "LiftHeat",
			Mesh = ThrusterFlames.QuadShared,
			MaterialOverride = _heatMaterial,
			CastShadow = ShadowCastingSetting.Off,
			ExtraCullMargin = 4f,
			Visible = false
		};
	}

	// En cabina, ni llamas ni calor; la luz sí
	public bool Exterior
	{
		get => _exterior;
		set
		{
			_exterior = value;
			Visible = value && _mouths > 0;
			_sinceWrite = float.PositiveInfinity;
		}
	}

	// Nave destruida (spec docs/naves-13-destruccion.md, 4.4): ni llamas, ni luz, ni calor
	public bool Off
	{
		get => _off;
		set
		{
			if (value == _off)
				return;
			_off = value;
			_sinceWrite = float.PositiveInfinity;
			if (!value)
				return;
			TurnOffFlames();
			WriteLight(0f);
			SetHeatVisible(false);
		}
	}

	private bool _off;

	// Casco nuevo (al montar la nave y con F10). Sin bocas, todo apagado
	public void SetHull(ShipHull3D hull, IReadOnlyList<HullManifestLift> mouths, in IdleFlameColors colors)
	{
		_hull = hull;
		_mouths = Math.Min(mouths?.Count ?? 0, MaxMouths);
		_multi.VisibleInstanceCount = _mouths * FlameLayers;
		Exterior = _exterior;
		TurnOffFlames();
		WriteLight(0f);
		SetHeatVisible(false);
		if (_mouths == 0)
			return;

		Color core = ToColor(colors.Core);
		_material.SetShaderParameter(SnCore, core);
		_material.SetShaderParameter(SnMid, ToColor(LiftFlame.MidColor(colors)));
		_material.SetShaderParameter(SnOut, ToColor(colors.Out));
		Light.LightColor = ToColor(colors.Out);
		_hull?.SetLiftColor(core);

		Vector3 center = Vector3.Zero;
		float reach = 0f;
		Aabb bounds = default;
		for (int i = 0; i < _mouths; i++)
		{
			NVector3 p = mouths[i].Point;
			float r = mouths[i].R;
			var box = new Aabb(new Vector3(p.X - r, p.Y - LiftFlame.MaxLength, p.Z - r), new Vector3(2f * r, LiftFlame.MaxLength, 2f * r));
			bounds = i == 0 ? box : bounds.Merge(box);
			center += new Vector3(p.X, p.Y, p.Z) / _mouths;
			reach = MathF.Max(reach, MathF.Abs(p.X));
		}
		_multi.CustomAabb = bounds;
		Heat.Position = new Vector3(center.X, (center.Y + _trackY) * 0.5f, center.Z);
		_heatWidth = HeatWidthBase + HeatWidthReach * reach;
	}

	// Cada frame, con la nave ya movida; en pausa no se llama.
	public void Show(LiftState state, in LiftView view, float dt)
	{
		if (_off || _mouths == 0 || state.Count < _mouths)
			return;
		_time += dt;
		_scroll = (_scroll + ScrollSpeed * dt) % ScrollPeriod;
		_near = LiftFlame.FadeNear(_near, view.Near, dt);

		float total = state.TotalPower;
		bool on = total > LiftFlame.MinPower;
		if (_exterior)
		{
			_sinceWrite += dt;
			float flame = on ? view.Settings.Flame : 0f;
			if (flame <= 0f)
			{
				if (_lit)
					TurnOffFlames();
			}
			else if (!_lit || _sinceWrite >= LiftFlame.WriteInterval(view.Distance))
			{
				WriteFlames(state, flame);
				WriteThroats(state, flame, LiftFlame.WriteInterval(view.Distance) > 0f ? ThroatFarEpsilon : ThroatEpsilon);
			}
		}
		WriteLight(on ? LiftFlame.LightEnergy(total, view.Night) * view.Settings.Light * _near : 0f);
		ShowHeat(on && _exterior ? MathF.Min(HeatMaxPower, total / _mouths) * view.Settings.Heat * _near : 0f, view.Distance);
	}

	private void WriteFlames(LiftState state, float flame)
	{
		// La nave baja al aterrizar y vibra en los pianos: la pista queda más cerca
		float trackY = _trackY - GetParentNode3D().Position.Y;
		for (int i = 0; i < _mouths; i++)
		{
			LiftNozzle n = state[i];
			float power = n.Power > LiftFlame.MinPower ? n.Power : 0f;
			float room = n.Position.Y + n.Height - trackY;
			float length = power > 0f ? LiftFlame.Length(power, room, _time, i) : 0f;
			float radius = length > 0f ? n.Radius * LiftFlame.MouthWidth : 0f;
			float brightness = LiftFlame.Brightness(power) * flame;
			// cada boca, en otra parte del ruido
			float scroll = (_scroll + i * 7f) % ScrollPeriod;
			WriteInstance(i * FlameLayers, n.Position, radius, length, brightness, scroll, 0f);
			WriteInstance(i * FlameLayers + 1, n.Position, radius * CoreRadius, length * CoreLength, brightness * CoreBrightness, scroll, 1f);
		}
		RenderingServer.MultimeshSetBuffer(_multi.GetRid(), _buffer);
		_lit = true;
		_sinceWrite = 0f;
	}

	private void WriteInstance(int index, NVector3 p, float radius, float length, float brightness, float scroll, float layer)
	{
		int o = index * Stride;
		_buffer[o + 0] = radius;
		_buffer[o + 3] = p.X;
		_buffer[o + 5] = length;
		_buffer[o + 7] = p.Y;
		_buffer[o + 10] = radius;
		_buffer[o + 11] = p.Z;
		_buffer[o + 12] = brightness;
		_buffer[o + 13] = scroll;
		_buffer[o + 14] = length;
		_buffer[o + 15] = layer;
	}

	// Las llamas, encogidas a un punto, y las gargantas en reposo
	private void TurnOffFlames()
	{
		Array.Clear(_buffer);
		RenderingServer.MultimeshSetBuffer(_multi.GetRid(), _buffer);
		_lit = false;
		for (int i = 0; i < _mouths; i++)
		{
			_hull?.SetLiftGlow(i, 0f);
			_throatWritten[i] = 0f;
		}
	}

	// Escribir un material cuesta: solo si el cambio se nota
	private void WriteThroats(LiftState state, float flame, float epsilon)
	{
		for (int i = 0; i < _mouths; i++)
		{
			float energy = LiftFlame.Throat(state[i].Power) * flame;
			if (MathF.Abs(energy - _throatWritten[i]) <= epsilon * MathF.Max(1f, energy))
				continue;
			_hull?.SetLiftGlow(i, energy);
			_throatWritten[i] = energy;
		}
	}

	private void WriteLight(float energy)
	{
		if (energy == _lightWritten || (energy > 0f && MathF.Abs(energy - _lightWritten) <= LightEpsilon * MathF.Max(1f, energy)))
			return;
		Light.LightEnergy = energy;
		if (energy > 0f != _lightWritten > 0f)
			Light.Visible = energy > 0f;
		_lightWritten = energy;
	}

	private void ShowHeat(float power, float distance)
	{
		bool particles = ActiveSettings.Particles > ActiveSettings.ParticlesFraction(0);
		float strength = particles ? power * ThrusterState.HeatDistanceFactor(distance, _heatSettings) : 0f;
		bool visible = strength > 0.01f;
		SetHeatVisible(visible);
		if (visible)
			_heatMaterial.SetShaderParameter(SnHeat, new Vector4(_heatWidth, HeatHeight, strength * HeatStrength * _heatSettings.HeatDisplacement, _time));
	}

	private void SetHeatVisible(bool visible)
	{
		if (visible == _heatVisible)
			return;
		Heat.Visible = visible;
		_heatVisible = visible;
	}

	private static Color ToColor(NVector3 c) => new(c.X, c.Y, c.Z);

	// La llama de ThrusterFlames, hacia abajo (−Y) y con los datos por instancia: INSTANCE_CUSTOM = (brillo, lo que ha
	// corrido el ruido, largo en m, capa: 0 penacho / 1 núcleo). El ancho y el largo los pone la escala de la instancia. El
	// ruido se repite alrededor del cono y cada 64 celdas de largo, así que no tiene costura ni salta.
	private const string FlameShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;
uniform vec3 col_core : source_color;
uniform vec3 col_mid : source_color;
uniform vec3 col_out : source_color;
varying float fv;
varying float ft;
varying flat vec4 flame;
float h21(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vn(vec2 p, vec2 period) {
	vec2 i = floor(p);
	vec2 f = p - i;
	vec2 u = f * f * (3.0 - 2.0 * f);
	vec2 a = mod(i, period);
	vec2 b = mod(i + 1.0, period);
	return mix(mix(h21(a), h21(vec2(b.x, a.y)), u.x), mix(h21(vec2(a.x, b.y)), h21(b), u.x), u.y);
}
void vertex() {
	flame = INSTANCE_CUSTOM;
	float v = UV.x;
	float t = UV.y;
	float r = mix(1.0, 1.0 / 3.0, v) * (1.0 + 0.12 * sin(v * PI));
	VERTEX = vec3(cos(t) * r, -v, sin(t) * r);
	NORMAL = vec3(cos(t), 0.0, sin(t));
	fv = v;
	ft = t;
}
void fragment() {
	bool core = flame.w > 0.5;
	// Con MSAA v se sale de 0–1 en los bordes: pow(1 − v) daba NaN
	float v = clamp(fv, 0.0, 1.0);
	vec2 p = vec2(ft / TAU * 9.0, v * flame.z * 2.7 - flame.y);
	float n = 0.67 * vn(p, vec2(9.0, 64.0)) + 0.33 * vn(p * 2.0, vec2(18.0, 128.0));
	float face = clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0);
	float edge = pow(face, core ? 0.8 : 1.6);
	float s = pow(1.0 - v, core ? 2.2 : 1.5) * smoothstep(0.0, 0.05, v + 0.02) * (0.55 + 0.75 * n) * 1.5;
	// Diamantes cortos, solo en el penacho
	if (!core) s += pow(max(0.0, cos(v * 20.0)), 6.0) * exp(-v * 3.0) * 1.0;
	vec3 col = mix(col_core, col_mid, smoothstep(0.0, 0.18, v));
	col = mix(col, col_out, smoothstep(core ? 0.3 : 0.05, core ? 0.7 : 0.45, v));
	ALBEDO = col * (s * edge * flame.x);
}
";
}
