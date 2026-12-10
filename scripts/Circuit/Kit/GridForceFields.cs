using System.Collections.Generic;
using Godot;
using Vectory.Core;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Campos de fuerza de la parrilla (spec docs/circuito-meta-salida.md, 5.1): una placa vertical de 5 × 2,2 m y 7 cm por
// puesto, encima de su emisor (pieza grid_force_field), en una sola malla. Solo en RACE: la monta Track.ShowGridFields
// con el puesto del jugador. Sin colisión.
// Shader de 5.2 (force_field.gdshader) con el color de Palette; de momento se ocultan en el GO (el deshacerse de 5.3
// llega en la etapa 4). Caras grandes con UV de 0 a 1 (u a lo ancho, v de abajo arriba) y COLOR.r = 1 en tu puesto.
public partial class GridForceFields : Node3D
{
	public const float Width = 5f;
	public const float Bottom = 0.05f;
	public const float Top = 2.25f;
	public const float Thickness = 0.07f;
	private const string ShaderPath = "res://shaders/track_kit/force_field.gdshader";
	private static readonly StringName SnFieldColor = "field_color";
	private static readonly StringName SnEdgeWhite = "edge_white";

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
		_mesh = new MeshInstance3D { Name = "Fields", Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild(_mesh);
	}

	public override void _Process(double delta)
	{
		// Hasta la etapa 4 (deshacerse, 5.3): desde el GO ya no se ven
		double? sinceGo = GridMarksFade.TimeSinceGo(_sequence);
		if (sinceGo.HasValue && sinceGo.Value >= 0.0)
		{
			Visible = false;
			SetProcess(false);
		}
	}

	// Caja centrada en el lateral del puesto: x a lo ancho, y arriba, z hacia delante
	private static void AddBox(NVec3 basePoint, NVec3 right, NVec3 forward, Color color, List<Vector3> verts,
		List<Vector3> normals, List<Vector2> uvs, List<Color> colors, List<int> indices)
	{
		float hx = Width * 0.5f, hz = Thickness * 0.5f;
		Vector3 o = G(basePoint), r = G(right), fw = G(forward), up = Vector3.Up;
		Vector3 P(float x, float y, float z) => o + r * x + up * y + fw * z;

		// Caras grandes (delante y detrás) con su UV; luego los cantos
		Quad(P(-hx, Bottom, -hz), P(hx, Bottom, -hz), P(hx, Top, -hz), P(-hx, Top, -hz), -fw, true);
		Quad(P(hx, Bottom, hz), P(-hx, Bottom, hz), P(-hx, Top, hz), P(hx, Top, hz), fw, true);
		Quad(P(-hx, Top, -hz), P(hx, Top, -hz), P(hx, Top, hz), P(-hx, Top, hz), up, false);
		Quad(P(-hx, Bottom, hz), P(hx, Bottom, hz), P(hx, Bottom, -hz), P(-hx, Bottom, -hz), -up, false);
		Quad(P(hx, Bottom, -hz), P(hx, Bottom, hz), P(hx, Top, hz), P(hx, Top, -hz), r, false);
		Quad(P(-hx, Bottom, hz), P(-hx, Bottom, -hz), P(-hx, Top, -hz), P(-hx, Top, hz), -r, false);

		void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, bool face)
		{
			int i = verts.Count;
			verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
			for (int k = 0; k < 4; k++)
			{
				normals.Add(n);
				colors.Add(color);
			}
			uvs.Add(face ? new Vector2(0f, 0f) : Vector2.Zero);
			uvs.Add(face ? new Vector2(1f, 0f) : Vector2.Zero);
			uvs.Add(face ? new Vector2(1f, 1f) : Vector2.Zero);
			uvs.Add(face ? new Vector2(0f, 1f) : Vector2.Zero);
			// Sin culling: el orden da igual para verse; se deja con el criterio de Godot mirando hacia n
			indices.Add(i); indices.Add(i + 2); indices.Add(i + 1);
			indices.Add(i); indices.Add(i + 3); indices.Add(i + 2);
		}
	}

	private static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);
}
