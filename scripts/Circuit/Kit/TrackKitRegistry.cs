using System.Collections.Generic;
using Godot;

namespace Vectory.Circuit;

// Las fichas de las piezas del kit (spec docs/circuito-kit-base.md, 5.1), por Id: todas las TrackPieceDef de
// assets/track_kit/ y sus carpetas. Una ficha que apunta a algo que no existe se avisa en consola y no entra.
public sealed class TrackKitRegistry
{
	public const string Root = "res://assets/track_kit";

	private readonly Dictionary<string, TrackPieceDef> _defs = new();

	public IReadOnlyDictionary<string, TrackPieceDef> Defs => _defs;

	public TrackPieceDef Find(string id) => id != null && _defs.TryGetValue(id, out TrackPieceDef def) ? def : null;

	public KitPieceKind? KindOf(string id) => Find(id)?.Kind;

	public static TrackKitRegistry Load(string root = Root)
	{
		var registry = new TrackKitRegistry();
		registry.Scan(root);
		return registry;
	}

	private void Scan(string folder)
	{
		using DirAccess dir = DirAccess.Open(folder);
		if (dir == null)
			return;
		foreach (string sub in dir.GetDirectories())
			Scan($"{folder}/{sub}");
		foreach (string file in dir.GetFiles())
		{
			// En el juego exportado los .tres pueden llegar como .tres.remap
			string name = file.EndsWith(".remap") ? file[..^".remap".Length] : file;
			if (!name.EndsWith(".tres"))
				continue;
			if (ResourceLoader.Load($"{folder}/{name}") is not TrackPieceDef def)
				continue;
			if (string.IsNullOrEmpty(def.Id) || _defs.ContainsKey(def.Id))
			{
				GD.PushWarning($"TrackKit: {folder}/{name}: empty or repeated Id '{def.Id}'; ignored");
				continue;
			}
			if (def.IsScenePiece)
			{
				if (!ResourceLoader.Exists(def.Scene))
				{
					GD.PushWarning($"TrackKit: piece '{def.Id}': missing {def.Scene}; ignored");
					continue;
				}
			}
			else if (!ResourceLoader.Exists(def.Glb) || !FileAccess.FileExists(def.Manifest))
			{
				GD.PushWarning($"TrackKit: piece '{def.Id}': missing {def.Glb} or {def.Manifest}; ignored");
				continue;
			}
			_defs[def.Id] = def;
		}
	}
}
