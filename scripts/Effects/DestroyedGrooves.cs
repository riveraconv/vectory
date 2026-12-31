using System;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;

namespace Vectory.Effects;

// Un trozo de surco: de dónde a dónde, la normal del suelo, su medio ancho y cuándo nació
public readonly record struct Groove(Vector3 From, Vector3 To, Vector3 Up, float HalfWidth, float Time);

// Los surcos que abre la chatarra al arrastrarse (spec docs/naves-13-destruccion.md, 7): hasta dos a la vez, donde toca. Al rojo
// al nacer, como las marcas del trompo (SpinMarkField.Glow), y una cicatriz negra que tarda en irse. Un número fijo de trozos: el
// más viejo se reutiliza. Lógica pura: quien dibuja es DestroyedMarks.
public sealed class DestroyedGrooves
{
	public const float Life = 90f;              // s que dura la cicatriz…
	public const float ScarOpacity = 0.8f;      // …y su opacidad al nacer
	public const float Lift = 0.045f;           // m sobre la superficie
	private const float Spacing = 0.22f;        // m entre trozos
	private const float MaxLength = 1.3f;       // m: más lejos es otro punto de la nave, y el trazo se corta
	private const float WidthMin = 0.02f, WidthMax = 0.05f;   // medio ancho
	private const float MinSpeed = 1.5f;        // m/s

	private readonly Groove[] _pieces;
	private readonly Random _random;
	private readonly Vector3[] _last = new Vector3[2];
	private readonly bool[] _open = new bool[2];

	public DestroyedGrooves(int capacity, Random random)
	{
		_pieces = new Groove[Math.Max(1, capacity)];
		_random = random ?? throw new ArgumentNullException(nameof(random));
	}

	public int Capacity => _pieces.Length;

	// Trozos desde que existe: el n va en el hueco n % Capacity
	public int Added { get; private set; }
	public Groove this[int slot] => _pieces[slot];

	// Lo de un paso de la chatarra, ya dado
	public void Step(DestroyedBody body, float time)
	{
		for (int i = 0; i < body.ContactCount; i++)
		{
			ref readonly DestroyedContact c = ref body.Contact(i);
			bool floor = c.Touching && !c.Wall && c.Velocity.LengthSquared() > MinSpeed * MinSpeed;
			Trace(0, floor, c.Point, c.Normal, time);
			Trace(1, floor && c.HasFar, c.Far, c.Normal, time);
			if (floor && !c.HasFar)
				_open[1] = false;   // ya no toca en dos sitios: el siguiente segundo punto empieza otro surco
		}
	}

	private void Trace(int line, bool touching, Vector3 at, Vector3 up, float time)
	{
		if (!touching)
			return;   // rebota a saltos cortos: el trazo sigue si vuelve a tocar cerca
		at += up * Lift;
		if (!_open[line])
		{
			_open[line] = true;
			_last[line] = at;
			return;
		}
		float length = Vector3.Distance(at, _last[line]);
		if (length < Spacing)
			return;
		if (length < MaxLength)
			_pieces[Added++ % _pieces.Length] = new Groove(_last[line], at, up, WidthMin + (WidthMax - WidthMin) * _random.NextSingle(), time);
		_last[line] = at;
	}

	public static float ScarAt(float age) => age < 0f || age >= Life ? 0f : ScarOpacity * (1f - age / Life);
}

// La mancha quemada bajo la chatarra parada (spec docs/naves-13-destruccion.md, 7): una rejilla de puntos sobre la pista, con su
// peralte, su pendiente, sus curvas y sus pianos, desde el centro. Lógica pura.
public static class DestroyedScorch
{
	public const int Cells = 22;                // por lado
	public const int Points = Cells + 1;
	public const float Size = 11f;              // m; lo que se ve quemado, unos 9
	public const float Lift = 0.03f;            // m sobre la superficie
	private const float ShowTime = 2f;          // s que tarda en aparecer

	// Cuánto se ve, con la chatarra parada desde hace stopped segundos
	public static float Shown(float stopped) => RideMotion.SmoothStep(0f, ShowTime, stopped);

	// into: x, y, z desde origin y m hasta la barrera (negativo, detrás) de cada punto, por filas; de atrás adelante y de izquierda a derecha
	public static void Fill(TrackFrame frame, TrackVisualSurface kerbs, float barrierOffset, in DestroyedGround ground, Vector3 origin, Span<float> into)
	{
		for (int j = 0; j < Points; j++)
		{
			float distance = ground.Distance + Size * ((float)j / Cells - 0.5f);
			FramePoint f = frame.At(distance);
			for (int i = 0; i < Points; i++)
			{
				float lateral = ground.Lateral + Size * ((float)i / Cells - 0.5f);
				Vector3 at = f.PointAt(lateral, Lift + (kerbs?.Extra(f.Distance, lateral) ?? 0f)) - origin;
				int o = 4 * (j * Points + i);
				into[o] = at.X;
				into[o + 1] = at.Y;
				into[o + 2] = at.Z;
				into[o + 3] = barrierOffset - MathF.Abs(lateral);
			}
		}
	}
}
