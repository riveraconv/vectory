using System.Collections.Generic;
using Godot;
using Vectory.Core;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Señales de cresta del kit (spec docs/circuito-cresta.md, 3): una escena crest_chevron_band por colocación, en el labio,
// con el marco de la pista (gira en planta y se ladea con el peralte, sin inclinarse con la pendiente). Sin colisión:
// solo dibuja. Las reglas de la colocación están en CrestBandLayout.
public partial class CrestBands : Node3D
{
	private static readonly StringName SnBandColor = "band_color";

	public void Build(TrackFrame frame, IReadOnlyList<KitPlacement> placements, TrackPieceDef def)
	{
		var scene = def != null ? GD.Load<PackedScene>(def.Scene) : null;
		if (scene == null || placements.Count == 0)
			return;
		int index = 0;
		foreach (KitPlacement p in placements)
		{
			FramePoint f = frame.At(p.At);
			CrestBandLayout.Orientation(f, out NVec3 right, out NVec3 up, out NVec3 forward);
			var band = scene.Instantiate<Node3D>();
			band.Name = $"CrestBand{index++}";
			// Godot mira hacia −Z: z de la pieza = −adelante
			band.Transform = new Transform3D(new Basis(G(right), G(up), -G(forward)), G(f.Position));
			AddChild(band);
			SetColor(band);
		}
	}

	// Color de la paleta en el material de las capas (todas las capas comparten el de la escena)
	private static void SetColor(Node node)
	{
		Color c = Palette.KitCrestBand;
		foreach (Node child in node.GetChildren())
		{
			if (child is MeshInstance3D mesh && mesh.MaterialOverride is ShaderMaterial m)
				m.SetShaderParameter(SnBandColor, new Vector3(c.R, c.G, c.B));
		}
	}

	private static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);
}
