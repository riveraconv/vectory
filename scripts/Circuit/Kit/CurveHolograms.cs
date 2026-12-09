using System.Collections.Generic;
using Godot;
using Vectory.Core;

namespace Vectory.Circuit;

// Chevrons holográficos de curva (spec docs/circuito-suelo-pianos-barrera.md, 15.1): una malla por circuito con todos
// los paneles de HologramLayout (puro), doblados por la pista en Segments tramos a lo largo. UV de 0 a 1 en el sentido
// de la marcha y de abajo arriba; UV2 = (s del chevron, id del panel). El shader (kit_holo_chevron) es aditivo y sin
// luz: no recibe ni da luz ni sombra, y no toca la física. Hijo de Track; solo con la barrera del kit y CurveWarnings.
public partial class CurveHolograms : MeshInstance3D
{
	public const string ShaderPath = "res://shaders/track_kit/kit_holo_chevron.gdshader";
	public const int Segments = 4;

	private static readonly StringName SnColor = "holo_color";

	public void Build(TrackFrame frame, IReadOnlyList<HologramPanel> panels)
	{
		if (frame == null || panels == null || panels.Count == 0)
			return;
		int perPanel = (Segments + 1) * 2;
		var vertices = new Vector3[panels.Count * perPanel];
		var uv = new Vector2[vertices.Length];
		var uv2 = new Vector2[vertices.Length];
		var indices = new int[panels.Count * Segments * 6];
		int v = 0, k = 0;
		foreach (HologramPanel panel in panels)
		{
			int first = v;
			for (int a = 0; a <= Segments; a++)
			{
				float z = -HologramLayout.Width * 0.5f + HologramLayout.Width * a / Segments;
				for (int b = 0; b <= 1; b++)
				{
					float h = panel.Height - HologramLayout.Height * 0.5f + HologramLayout.Height * b;
					System.Numerics.Vector3 p = frame.PointAt(panel.S + z, panel.Lateral, h);
					vertices[v] = new Vector3(p.X, p.Y, p.Z);
					uv[v] = new Vector2((float)a / Segments, b);
					uv2[v] = new Vector2(panel.S, panel.Id);
					v++;
				}
			}
			for (int a = 0; a < Segments; a++)
			{
				int i = first + 2 * a;
				indices[k++] = i;
				indices[k++] = i + 2;
				indices[k++] = i + 3;
				indices[k++] = i;
				indices[k++] = i + 3;
				indices[k++] = i + 1;
			}
		}
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = vertices;
		arrays[(int)Mesh.ArrayType.TexUV] = uv;
		arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
		arrays[(int)Mesh.ArrayType.Index] = indices;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		var material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
		Color c = Palette.KitChevron;
		material.SetShaderParameter(SnColor, new Vector3(c.R, c.G, c.B));
		mesh.SurfaceSetMaterial(0, material);
		Mesh = mesh;
		CastShadow = ShadowCastingSetting.Off;
	}
}
