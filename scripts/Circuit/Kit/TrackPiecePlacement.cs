using Godot;

namespace Vectory.Circuit;

// Una colocación de una pieza en un circuito (spec docs/circuito-kit-base.md, 5.2): una entrada de TrackDefinition.Pieces.
// Continuas: solo PieceId y Side. Por tramos: Spans (inicio, fin en m de s). Puntuales: At y lo demás.
[GlobalClass]
public partial class TrackPiecePlacement : Resource
{
	[Export] public string PieceId = "";
	[Export] public KitSide Side = KitSide.Both;
	[Export] public Vector2[] Spans = System.Array.Empty<Vector2>();
	[Export] public float At = 0f;          // puntual: s (m sobre el eje)
	[Export] public float Lateral = 0f;     // puntual: m desde el eje (+ a la derecha de la marcha)
	[Export] public float Height = 0f;      // puntual: m sobre la pista
	[Export] public bool Vertical = false;  // puntual: solo gira en planta (torres y postes); si no, sigue el peralte

	public KitPlacementInput ToInput()
	{
		var spans = new System.Numerics.Vector2[Spans?.Length ?? 0];
		for (int i = 0; i < spans.Length; i++)
			spans[i] = new System.Numerics.Vector2(Spans[i].X, Spans[i].Y);
		return new KitPlacementInput
		{
			PieceId = PieceId, Side = Side, Spans = spans, At = At, Lateral = Lateral, Height = Height, Vertical = Vertical
		};
	}
}
