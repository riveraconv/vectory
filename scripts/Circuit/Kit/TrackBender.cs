using System;
using System.Numerics;

namespace Vectory.Circuit;

// Cómo se dobla una pieza colocada en s0 (spec docs/circuito-kit-base.md, 2.2 y 2.3)
public readonly struct KitBend
{
	public readonly float S0;           // s de la z = 0 de la pieza
	public readonly float ZScale;       // Lm / M: la z se estira para que quepa un número entero de módulos
	public readonly KitAnchor Anchor;
	public readonly float HalfWidth;    // medio ancho de la pista (anclaje Borde)
	public readonly float XScale;       // escala de la x con anclaje Eje: (medio ancho + margen) / (R + margen)
	public readonly float Side;         // +1 lado derecho, −1 izquierdo (reflejo)
	public readonly bool TunnelUv2;     // UV2 = (s − Uv2Start, UV.x), la del túnel; si no, UV2 = (s, x')
	public readonly float Uv2Start;
	public readonly bool FixWinding;    // invierte el orden de los triángulos donde el doblado los da la vuelta

	private KitBend(float s0, float zScale, KitAnchor anchor, float halfWidth, float xScale, float side,
		bool tunnelUv2, float uv2Start, bool fixWinding)
	{
		S0 = s0;
		ZScale = zScale;
		Anchor = anchor;
		HalfWidth = halfWidth;
		XScale = xScale;
		Side = side;
		TunnelUv2 = tunnelUv2;
		Uv2Start = uv2Start;
		FixWinding = fixWinding;
	}

	// Una pieza del kit en un lado (+1 derecho, −1 izquierdo)
	public static KitBend Kit(float s0, float zScale, KitAnchor anchor, float halfWidth, float xScale, float side) =>
		new(s0, zScale, anchor, halfWidth, xScale, side, false, 0f, true);

	// El túnel, como siempre: Eje sin reflejo, UV2 desde su entrada y los triángulos tal cual (va con cull_disabled)
	public static KitBend Tunnel(float s0, float zScale, float xScale, float tunnelStart) =>
		new(s0, zScale, KitAnchor.Axis, 0f, xScale, 1f, true, tunnelStart, false);
}

// Dobla las piezas por el marco de la pista (spec docs/circuito-kit-base.md, 2.3), sin Godot: por cada vértice (x, y, z),
// con s = s0 + z · ZScale y el marco en s, mundo = P(s) + B(s) · x' + N(s) · y, donde x' es la x tras el anclaje y el
// lado. Las normales se giran con el mismo marco (con la inversa de las escalas).
//
// Orientación: los ejes de las piezas (x derecha, y arriba, z adelante) son zurdos y el mundo de Godot es diestro, así
// que llevar (x, y, z) a (B, N, T) refleja la pieza: las normales llegan bien pero el orden de los triángulos queda al
// revés. Con FixWinding se invierte en el lado derecho; en el izquierdo el reflejo de la x ya lo compensa.
public static class TrackBender
{
	// Escala de la x con anclaje Eje (2.2): (medio ancho + margen) / (R + margen)
	public static float AxisScale(float halfWidth, float referenceHalfWidth, float margin)
	{
		float reference = referenceHalfWidth + margin;
		return reference > 0f ? (halfWidth + margin) / reference : 1f;
	}

	// x' de una x de la pieza
	public static float Lateral(float x, in KitBend b) =>
		b.Anchor == KitAnchor.Edge ? b.Side * (b.HalfWidth + x) : b.Side * (x * b.XScale);

	public static void Bend(KitSurface piece, in KitBend b, Func<float, FramePoint> frame, KitMeshData output)
	{
		int baseIndex = output.Positions.Count;
		float xNormal = b.Anchor == KitAnchor.Axis ? b.XScale : 1f;
		for (int i = 0; i < piece.Positions.Length; i++)
		{
			Vector3 p = piece.Positions[i];
			float s = b.S0 + p.Z * b.ZScale;
			FramePoint f = frame(s);
			float x = Lateral(p.X, b);
			output.Positions.Add(f.Position + f.Right * x + f.Normal * p.Y);

			// La normal con la inversa traspuesta de la escala (y el reflejo), girada con el mismo marco
			Vector3 n = i < piece.Normals.Length ? piece.Normals[i] : Vector3.UnitY;
			var scaled = new Vector3(b.Side * (n.X / xNormal), n.Y, b.ZScale > 0f ? n.Z / b.ZScale : n.Z);
			Vector3 world = f.Right * scaled.X + f.Normal * scaled.Y + f.Tangent * scaled.Z;
			float length = world.Length();
			output.Normals.Add(length > 1e-6f ? world / length : f.Normal);

			Vector2 uv = i < piece.Uvs.Length ? piece.Uvs[i] : Vector2.Zero;
			output.Uvs.Add(uv);
			output.Uvs2.Add(b.TunnelUv2 ? new Vector2(s - b.Uv2Start, uv.X) : new Vector2(s, x));
			output.Colors.Add(i < piece.Colors.Length ? piece.Colors[i] : Vector4.Zero);
			output.S.Add(s);
		}

		bool reverse = b.FixWinding && b.Side > 0f;
		int[] idx = piece.Indices;
		if (!reverse)
		{
			for (int k = 0; k < idx.Length; k++)
				output.Indices.Add(idx[k] + baseIndex);
			return;
		}
		for (int k = 0; k + 2 < idx.Length; k += 3)
		{
			output.Indices.Add(idx[k] + baseIndex);
			output.Indices.Add(idx[k + 2] + baseIndex);
			output.Indices.Add(idx[k + 1] + baseIndex);
		}
	}

	// Lado de un punto de luz de una pieza continua o por tramos: el del punto ya doblado (el signo de su x'), no el de la
	// colocación. Con una pieza de un solo lado es el mismo; con una de sección entera (el túnel), cada mitad el suyo
	public static int LightSide(float x, in KitBend b) => Lateral(x, b) >= 0f ? 1 : -1;

	// Un punto suelto de una pieza continua o por tramos (un L_* o un FX_*), con el mismo doblado que sus vértices
	public static Vector3 BendPoint(Vector3 p, in KitBend b, Func<float, FramePoint> frame, out float s)
	{
		s = b.S0 + p.Z * b.ZScale;
		FramePoint f = frame(s);
		return f.Position + f.Right * Lateral(p.X, b) + f.Normal * p.Y;
	}

	// Superficie de una pieza puntual según el lado de la colocación: la del lado derecho (y Ambos) se carga reflejada
	// (MirrorX) para colocarla con PointFrame, que es una rotación, y queda con +x hacia fuera por la derecha; la del
	// izquierdo va tal cual y queda reflejada, con +x hacia fuera por la izquierda (la baliza del túnel, spec
	// circuito-tunel-wipeout, 3.7: "el izquierdo lo refleja el kit")
	public static KitSurface PointSurface(KitSurface piece, bool left) => left ? piece : piece.MirrorX();

	// Dónde queda un punto (px, py, pz) de la pieza puntual sin reflejar, con el marco de PointFrame y el lado
	public static Vector3 PointLocal(Vector3 p, Vector3 origin, Vector3 x, Vector3 y, Vector3 z, bool left) =>
		origin + x * (left ? p.X : -p.X) + y * p.Y + z * p.Z;

	// Una pieza puntual (2.3), cargada ya reflejada (KitSurface.MirrorX): origen P(s) + B · lateral + N · altura y base
	// (−B, N, T), una rotación sin reflejo, así un punto (x, y, z) de la pieza queda en origen + B·x + N·y + T·z.
	// Vertical: solo gira en planta (torres y postes): base con la derecha y la tangente en planta y la vertical.
	public static void PointFrame(in FramePoint f, float lateral, float height, bool vertical, out Vector3 origin,
		out Vector3 x, out Vector3 y, out Vector3 z)
	{
		if (vertical)
		{
			origin = f.Position + f.PlanRight * lateral + Vector3.UnitY * height;
			x = -f.PlanRight;
			y = Vector3.UnitY;
			z = f.PlanTangent;
			return;
		}
		origin = f.Position + f.Right * lateral + f.Normal * height;
		x = -f.Right;
		y = f.Normal;
		z = f.Tangent;
	}
}
