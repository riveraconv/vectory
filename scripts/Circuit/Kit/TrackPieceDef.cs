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

	// Visuales viejos de líneas que sustituye (KitVisuals: track_lines, barrier_lines_*, curve_chevrons_*)
	[Export] public string[] Replaces = System.Array.Empty<string>();

	// Spec docs/circuito-suelo-pianos-barrera.md:
	// Suelo al que pertenece la pieza: solo se monta si es el sorteado (Random = no es un suelo: se monta siempre)
	[Export] public FloorStyle Floor = FloorStyle.Random;
	// Ajuste de ambiente de un suelo (spec circuito-suelo-pianos-barrera, 3.4): humedad global y fuerza de las sondas de
	// reflejo con él montado; −1, sin ajuste
	[Export] public float Wetness = -1f;
	[Export] public float ProbeIntensity = -1f;
	// Colocada sin Spans, sus tramos los calcula este planificador (pianos: KerbPlanner)
	[Export] public KitSpanPlanner Planner = KitSpanPlanner.None;
	// Lleva los chevrons holográficos de los avisos de curva en los lados que cubre (spec circuito-suelo-pianos-barrera, 15.1)
	[Export] public bool CurveHolograms = false;
	// Material cuya máscara A recibe el tramo de cresta (CrestStripe): 1 en naranja, 0 fuera
	[Export] public string CrestMaterial = "";
	// Fuera de TrackKitBuilder.RealLitLayer: sin reflejos de las sondas (la barrera; la luz de su labio la pintan los
	// shaders)
	[Export] public bool PaintedLightsOnly = false;

	// Spec docs/circuito-meta-salida.md, 7: se coloca sola (meta, checkpoints o puestos de parrilla), sin ir en Pieces
	[Export] public KitAutoPlace AutoPlace = KitAutoPlace.None;
	// Spec docs/circuito-postes.md, 4.3: objeto del .glb con la base de un poste de luz, que se inclina con la pista
	// mientras Object sigue vertical. Vacío = la pieza es de un solo objeto (el pórtico)
	[Export] public string BaseObject = "";
	// Spec docs/circuito-tunel-wipeout.md, 5.3: sus puntos L_* son las luces del túnel (TunnelLightLayout), que TrackLightPool
	// enciende cuando tu nave está en su tramo
	[Export] public bool TunnelLights = false;

	// Spec docs/circuito-cresta.md, 9: pieza holográfica sin .glb ni manifiesto, con su escena propia. TrackKitBuilder no
	// la monta: la pone el nodo que la lleva (CrestBands)
	[Export(PropertyHint.File, "*.tscn")] public string Scene = "";

	public bool IsScenePiece => !string.IsNullOrEmpty(Scene);
}
