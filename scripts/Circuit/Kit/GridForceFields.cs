using System.Collections.Generic;
using Godot;
using Vectory.Core;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Campos de fuerza de la parrilla (spec docs/circuito-meta-salida.md, 5.1): una placa vertical de 5 × 2,2 m y 7 cm por
// puesto, encima de su emisor (pieza grid_force_field), en una sola malla. Solo en RACE: la monta Track.ShowGridFields
// con el puesto del jugador. Sin colisión.
// Shader de 5.2 (force_field.gdshader) con el color de Palette; en el GO (5.3, GridFieldGo) destellan, se deshacen de
// arriba abajo y quedan ocultos, y la línea de los emisores (su material, común) se apaga. Caras grandes con UV de 0 a 1 (u a lo ancho, v de abajo arriba) y COLOR.r = 1 en tu puesto.
public partial class GridForceFields : Node3D
{
	public const float Width = 5f;
	public const float Bottom = 0.05f;
	public const float Top = 2.25f;
	public const float Thickness = 0.07f;
	private const string ShaderPath = "res://shaders/track_kit/force_field.gdshader";
	private static readonly StringName SnFieldColor = "field_color";
	private static readonly StringName SnEdgeWhite = "edge_white";
	private static readonly StringName SnCut = "cut";
	private static readonly StringName SnGoLine = "go_line";
	private static readonly StringName SnBoost = "boost";
	private static readonly StringName SnLightEnergy = "light_energy";

	// Tiempos de 5.3 (los pone Track) y el material de la línea de los emisores con su brillo de reposo
	public float DissolveTime = 0.35f;
	public float EmitterFadeTime = 0.6f;
	public ShaderMaterial EmitterLight;
	private float _emitterEnergy;
	private ShaderMaterial _material;
	private GridFieldGo _go = GridFieldGo.At(-1, 1, 1);

	private StartSequence _sequence;
	private MeshInstance3D _mesh;

	public void Build(TrackFrame frame, IReadOnlyList<GridFieldSpot> spots, int playerPosition, StartSequence sequence)
	{
		_sequence = sequence;
		var verts = new List<Vector3>();
		var normals = new List<Vector3>();
		var uvs = new List<Vector2>();
		var colors = new List<Color>();
		var indices = new List<int>();
		foreach (GridFieldSpot spot in spots)
		{
			FramePoint f = frame.At(spot.S);
			// Vertical (spec 2.1): base sobre la superficie en el lateral del puesto
			NVec3 surface = frame.PointAt(spot.S, spot.Lateral, 0f);
			NVec3 right = f.PlanRight;
			NVec3 forward = f.PlanTangent;
			var basePoint = new NVec3(surface.X, surface.Y, surface.Z);
			var c = new Color(spot.Position == playerPosition ? 1f : 0f, 0f, 0f, 1f);
			AddBox(basePoint, right, forward, c, verts, normals, uvs, colors, indices);
		}
		if (verts.Count == 0)
			return;

		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
		arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
		arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
		arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
		arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		var material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
		// Colores de luz tal cual (vec3), como los demás del kit
		Color fc = Palette.GridField, w = Palette.GridFieldWhite;
		material.SetShaderParameter(SnFieldColor, new Vector3(fc.R, fc.G, fc.B));
		material.SetShaderParameter(SnEdgeWhite, new Vector3(w.R, w.G, w.B));
		mesh.SurfaceSetMaterial(0, material);
		_material = material;
		if (EmitterLight != null)
			_emitterEnergy = (float)EmitterLight.GetShaderParameter(SnLightEnergy);
		_mesh = new MeshInstance3D { Name = "Fields", Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild(_mesh);
	}

	public override void _Process(double delta)
	{
		double? sinceGo = GridMarksFade.TimeSinceGo(_sequence);
		if (!sinceGo.HasValue || _material == null)
			return;
		GridFieldGo go = GridFieldGo.At(sinceGo.Value, DissolveTime, EmitterFadeTime);
		if (go.Cut != _go.Cut || go.Line != _go.Line || go.Boost != _go.Boost)
		{
			_material.SetShaderParameter(SnCut, go.Cut);
			_material.SetShaderParameter(SnGoLine, go.Line ? 1f : 0f);
			_material.SetShaderParameter(SnBoost, go.Boost);
		}
		if (EmitterLight != null && go.EmitterLight != _go.EmitterLight)
			EmitterLight.SetShaderParameter(SnLightEnergy, _emitterEnergy * go.EmitterLight);
		_mesh.Visible = go.Visible;
		_go = go;
		// Deshecho y la línea apagada: ya no vuelve
		if (!go.Visible && go.EmitterLight <= 0f)
			SetProcess(false);
	}

	// Caja centrada en el lateral del puesto: x a lo ancho, y arriba, z hacia delante
	private static void AddBox(NVec3 basePoint, NVec3 right, NVec3 forward, Color color, List<Vector3> verts,
		List<Vector3> normals, List<Vector2> uvs, List<Color> colors, List<int> indices)
	{
		float hx = Width * 0.5f, hz = Thickness * 0.5f;
		Vector3 o = G(basePoint), r = G(right), fw = G(forward), up = Vector3.Up;
		Vector3 P(float x, float y, float z) => new(x, y, z);

		// Caras grandes (delante y detrás) y cantos; todas con su UV por la posición en la placa (u a lo ancho, v de abajo
		// arriba), para que el corte del GO (5.3) se lleve también los cantos
		Quad(P(-hx, Bottom, -hz), P(hx, Bottom, -hz), P(hx, Top, -hz), P(-hx, Top, -hz), -fw);
		Quad(P(hx, Bottom, hz), P(-hx, Bottom, hz), P(-hx, Top, hz), P(hx, Top, hz), fw);
		Quad(P(-hx, Top, -hz), P(hx, Top, -hz), P(hx, Top, hz), P(-hx, Top, hz), up);
		Quad(P(-hx, Bottom, hz), P(hx, Bottom, hz), P(hx, Bottom, -hz), P(-hx, Bottom, -hz), -up);
		Quad(P(hx, Bottom, -hz), P(hx, Bottom, hz), P(hx, Top, hz), P(hx, Top, -hz), r);
		Quad(P(-hx, Bottom, hz), P(-hx, Bottom, -hz), P(-hx, Top, -hz), P(-hx, Top, hz), -r);

		void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
		{
			int i = verts.Count;
			Corner(a);
			Corner(b);
			Corner(c);
			Corner(d);
			// Sin culling: el orden da igual para verse; se deja con el criterio de Godot mirando hacia n
			indices.Add(i); indices.Add(i + 2); indices.Add(i + 1);
			indices.Add(i); indices.Add(i + 3); indices.Add(i + 2);

			void Corner(Vector3 local)
			{
				verts.Add(o + r * local.X + up * local.Y + fw * local.Z);
				normals.Add(n);
				colors.Add(color);
				uvs.Add(new Vector2((local.X + hx) / Width, (local.Y - Bottom) / (Top - Bottom)));
			}
		}
	}

	private static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);
}
