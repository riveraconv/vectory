using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// La pista bajo la chatarra en un paso: el punto de la superficie más cercano a su centro, los ejes de la superficie en él y
// Bend, lo que se curva a lo largo de la marcha (m por m², en el mundo): con una nave de 7 m, en una cresta o en una curva el
// plano solo no basta
public readonly record struct DestroyedGround(float Distance, float Lateral, Vector3 Origin, Vector3 Normal, Vector3 Right,
	Vector3 Along, Vector3 Bend);

// Suelo y muros para la caída (spec docs/naves-13-destruccion.md, 5.2). Cada consulta parte de la anterior, así es local y
// barata: la chatarra se mueve menos de medio metro por paso. Lógica pura.
public sealed class DestroyedTrack
{
	private const float Span = 3f;       // m a cada lado para medir la inclinación y la curva
	private const float Close = 1e-4f;   // m
	private const int MaxSteps = 6;

	private readonly TrackFrame _frame;
	private readonly TrackVisualSurface _kerbs;

	// kerbs: los pianos, que levantan hasta 13 cm (null, sin ellos)
	public DestroyedTrack(TrackFrame frame, float barrierOffset, TrackVisualSurface kerbs = null)
	{
		_frame = frame ?? throw new ArgumentNullException(nameof(frame));
		BarrierOffset = barrierOffset;
		_kerbs = kerbs;
	}

	// Lo que el piano levanta el suelo en un punto
	public float Extra(float distance, float lateral) => _kerbs?.Extra(distance, lateral) ?? 0f;

	public float BarrierOffset { get; }   // del eje a cada barrera, sin límite de altura

	// Para empezar: mira toda la pista
	public float DistanceAt(Vector3 position) => _frame.SurfaceUnder(position.X, position.Z, position.Y).Distance;

	public DestroyedGround Locate(Vector3 position, float hint)
	{
		FramePoint f = _frame.At(hint);
		for (int i = 0; i < MaxSteps; i++)
		{
			float ds = Vector3.Dot(position - f.Position, f.Tangent) / MathF.Sqrt(1f + f.Slope * f.Slope);
			if (MathF.Abs(ds) < Close)
				break;
			f = _frame.At(f.Distance + ds);
		}
		float lateral = Vector3.Dot(position - f.Position, f.Right);
		Vector3 origin = f.PointAt(lateral, 0f);
		Vector3 ahead = _frame.At(f.Distance + Span).PointAt(lateral, 0f), behind = _frame.At(f.Distance - Span).PointAt(lateral, 0f);
		Vector3 chord = ahead - behind;
		float half = chord.Length() * 0.5f;
		Vector3 along = chord / (2f * half);
		Vector3 normal = Vector3.Normalize(Vector3.Cross(f.Right, along));
		return new DestroyedGround(f.Distance, lateral, origin, normal, Vector3.Cross(along, normal), along,
			(ahead + behind - origin * 2f) / (half * half));
	}
}
