using Godot;

namespace Vectory.Circuit;

// Ficha de una pieza del kit de circuito (spec docs/circuito-kit-base.md, 5.1): assets/track_kit/<pieza>/<id>.tres.
// Un .glb puede tener varios objetos (p. ej. la tira y el poste de kit_probe): cada ficha usa uno (Object). El anclaje,
// el semiancho de referencia y el largo de módulo salen del manifiesto, que los da por superficie.
[GlobalClass]
public partial class TrackPieceDef : Resource
{
	[Export] public string Id = "";                // nombre único (p. ej. barrier_panels)
	[Export(PropertyHint.File, "*.glb")] public string Glb = "";
	[Export(PropertyHint.File, "*.json")] public string Manifest = "";
	[Export] public KitPieceKind Kind = KitPieceKind.Continuous;
	[Export] public string Object = "";            // objeto del .glb (con papel module o point en el manifiesto)

	// Por cada material M_* del .glb, su material en Godot. Si falta, va uno provisional (ver TrackKitBuilder)
	[Export] public Godot.Collections.Dictionary<string, Material> Materials = new();

	// Visuales viejos de líneas que sustituye (KitVisuals: track_lines, barrier_lines_left, barrier_lines_right)
	[Export] public string[] Replaces = System.Array.Empty<string>();
}
