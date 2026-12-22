using Godot;

namespace Vectory.Circuit;

// Datos de un circuito concreto: lo que cambia de un circuito a otro.
// Cada circuito es un archivo .tres con este recurso; Track.cs lo lee y genera la pista.
//
// Reglas para un circuito nuevo:
// - Los puntos de control se miden sobre la imagen del circuito, en píxeles,
//   en sentido horario visto desde arriba.
// - El PRIMER punto es la línea de salida/meta.
// - Detrás de la meta (los últimos puntos) tiene que haber recta suficiente
//   para la parrilla (unos 70 m con los valores por defecto).
[GlobalClass]
public partial class TrackDefinition : Resource
{
	// Identificador estable del circuito (p. ej. "circuit_01"): con él se guardan los récords,
	// así renombrar el archivo o el nombre visible no los pierde. Sin Id no se guardan récords.
	[Export] public string Id = "";

	[Export] public string DisplayName = "Circuito";

	// Circuito de pruebas (etiqueta TEST en SELECT CIRCUIT). CircuitCatalog.IncludeTestCircuits los oculta todos.
	[Export] public bool IsTest = false;

	// RACE sin final (vueltas libres, también los rivales): para probar con calma en los circuitos de pruebas
	[Export] public bool EndlessRace = false;

	// Puntos de control en píxeles de la imagen, en sentido horario visto desde arriba,
	// empezando en la línea de salida/meta.
	[Export] public Vector2[] ControlPoints = System.Array.Empty<Vector2>();

	// Conversión de píxeles de la imagen a metros
	[Export] public float MetersPerPixel = 1.4f;

	// Píxel de la imagen que corresponde al origen del mundo
	[Export] public Vector2 ImageCenter = Vector2.Zero;

	// Sentido de carrera (false = el mismo circuito al revés, manteniendo la salida)
	[Export] public bool Clockwise = true;

	// Ancho de la pista en metros
	[Export] public float TrackWidth = 28f;

	// Número de checkpoints repartidos por el circuito (sin contar la meta)
	[Export] public int CheckpointCount = 5;

	// Pista 3D (spec docs/pista-3d.md, 2.1). Claves (distancia sobre el eje en planta en m desde la meta, valor),
	// en orden y dentro de la vuelta; entre ellas se interpola de forma suave y cerrada. Vacías = pista plana.
	// Altura en m respecto a la meta.
	[Export] public Vector2[] ElevationKeys = System.Array.Empty<Vector2>();

	// Peralte en grados: positivo = el borde derecho más alto que el izquierdo, en el sentido de la marcha
	[Export] public Vector2[] BankKeys = System.Array.Empty<Vector2>();

	// Elementos del circuito (spec docs/elementos-circuito.md). Distancias en m sobre el eje en planta desde la meta.
	// Túneles: (inicio, fin) de cada uno. Vacío = sin túneles.
	[Export] public Vector2[] Tunnels = System.Array.Empty<Vector2>();

	// Avisos de curva (chevrons): (inicio, fin) de cada curva técnica. El lado sale solo de la curvatura del eje.
	[Export] public Vector2[] CurveWarnings = System.Array.Empty<Vector2>();

	// Señales de cresta: la distancia de lo alto de cada cresta que se quiera señalizar
	[Export] public float[] CrestWarnings = System.Array.Empty<float>();

	// Piezas del kit de circuito (spec docs/circuito-kit-base.md, 5.2). Solo visuales: no entran en la firma.
	// Vacío = ningún cambio.
	[Export] public Godot.Collections.Array<TrackPiecePlacement> Pieces = new();

	// Suelo (5.3): Random sortea A o B una vez al montar la carrera; los otros lo fijan
	[Export] public FloorStyle FloorStyle = FloorStyle.Random;

	// Ambientaciones (spec docs/circuito-luz-ambiente.md, 2.3): ids permitidos en este circuito (AmbienceCatalog:
	// n1, n2, d1, d2, d3). Vacío = las 5. Solo visual: no entra en la firma.
	[Export] public string[] Ambiences = System.Array.Empty<string>();

	// Semilla de la ciudad (spec 5.1); 0 = la de por defecto (el hash del Id)
	[Export] public int CitySeed = 0;

	// Postes de luz (spec docs/circuito-postes.md, 4.1): el tipo de este circuito y los tramos (inicio, fin) sin postes,
	// en m desde la meta; con el fin antes que el inicio, el tramo la cruza. Solo visual: no entra en la firma.
	[Export] public PostStyle PostStyle = PostStyle.Mast;
	[Export] public Vector2[] PostExclusions = System.Array.Empty<Vector2>();

	// Comprueba que los datos permiten generar un circuito
	public bool IsValid(out string error)
	{
		if (ControlPoints == null || ControlPoints.Length < 4)
		{
			error = "hacen falta al menos 4 puntos de control";
			return false;
		}
		if (MetersPerPixel <= 0f)
		{
			error = "MetersPerPixel debe ser mayor que 0";
			return false;
		}
		if (TrackWidth <= 0f)
		{
			error = "TrackWidth debe ser mayor que 0";
			return false;
		}
		if (CheckpointCount < 0)
		{
			error = "CheckpointCount no puede ser negativo";
			return false;
		}

		error = null;
		return true;
	}
}
