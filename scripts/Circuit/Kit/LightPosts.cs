using System.Collections.Generic;
using Godot;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Postes de luz de un circuito (spec docs/circuito-postes.md, 4.5 y 7), hijo de Track: los del tipo elegido, con
// MultiMesh por lado y trozo de ChunkLength m de s, uno para el poste y otro para su base. Se monta una vez; nada por
// frame. El reparto y la colocación salen de LightPostLayout.
public partial class LightPosts : Node3D
{
	// Capa propia de los postes (la alumbran sus focos, LightPostPool), además de la de las luces reales y las sondas (TrackKitBuilder.RealLitLayer): no
	// comparten la 1 ni la 2 con el resto del kit para poder quitarlos de la sombra de sus propios focos (5.3)
	public const uint PostLayer = 1u << 15;   // la 16

	private const float ChunkLength = 400f;

	// def: la ficha del tipo. False si su pieza no se puede cargar (TrackKitBuilder ya avisa)
	public bool Build(Track track, TrackPieceDef def, PostStyle style, IReadOnlyList<LightPostSpot> spots)
	{
		bool hasBase = !string.IsNullOrEmpty(def.BaseObject);
		// Las mallas de la derecha y la izquierda, primero las del poste. El pórtico cruza la pista: una sola
		var wanted = new List<(string Object, bool Left)> { (def.Object, false) };
		if (style != PostStyle.Gantry)
			wanted.Add((def.Object, true));
		if (hasBase)
		{
			wanted.Add((def.BaseObject, false));
			wanted.Add((def.BaseObject, true));
		}
		ArrayMesh[] meshes = TrackKitBuilder.PointMeshes(track, def, wanted);
		if (meshes == null)
			return false;

		var groups = new SortedDictionary<(int Chunk, bool Left), List<LightPostSpot>>();
		foreach (LightPostSpot spot in spots)
		{
			(int, bool) key = (TrackChunker.ChunkOf(spot.S, track.LapLength, ChunkLength), spot.Side == KitSide.Left);
			if (!groups.TryGetValue(key, out List<LightPostSpot> list))
				groups[key] = list = new List<LightPostSpot>();
			list.Add(spot);
		}

		float halfWidth = track.TrackWidth * 0.5f;
		foreach (KeyValuePair<(int Chunk, bool Left), List<LightPostSpot>> group in groups)
		{
			int mesh = group.Key.Left ? 1 : 0;
			string suffix = $"{group.Key.Chunk}_{(group.Key.Left ? "L" : "R")}";
			AddGroup($"Posts_{suffix}", meshes[mesh], group.Value,
				spot => LightPostLayout.PostFrame(track.Frame.At(spot.S), style, spot.Side, halfWidth));
			if (hasBase)
			{
				AddGroup($"Bases_{suffix}", meshes[mesh + 2], group.Value,
					spot => LightPostLayout.BaseFrame(track.Frame.At(spot.S), spot.Side, halfWidth));
			}
		}
		return true;
	}

	private void AddGroup(string name, ArrayMesh mesh, List<LightPostSpot> spots, System.Func<LightPostSpot, LightPostFrame> frame)
	{
		var multi = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = mesh,
			InstanceCount = spots.Count
		};
		Aabb box = mesh.GetAabb();
		Aabb bounds = default;
		for (int i = 0; i < spots.Count; i++)
		{
			LightPostFrame f = frame(spots[i]);
			var transform = new Transform3D(new Basis(G(f.X), G(f.Y), G(f.Z)), G(f.Origin));
			multi.SetInstanceTransform(i, transform);
			bounds = i == 0 ? transform * box : bounds.Merge(transform * box);
		}
		// La caja de todos, para el descarte por cámara y por la sombra del sol
		multi.CustomAabb = bounds;
		AddChild(new MultiMeshInstance3D { Name = name, Multimesh = multi, Layers = PostLayer | TrackKitBuilder.RealLitLayer });
	}

	private static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);
}
