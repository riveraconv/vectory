using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Tipos comunes del kit de circuito (spec docs/circuito-kit-base.md, 2). Puros: sin Godot.

// Tipo de pieza (2): continua (toda la vuelta), por tramos o puntual
public enum KitPieceKind
{
	Continuous,
	Spans,
	Point
}

// Cómo se lee la x de la pieza (2.2): Eje (x · escala, de lado a lado) o Borde (± medio ancho + x, sin escalar)
public enum KitAnchor
{
	Axis,
	Edge
}

// Lado de una colocación (2.2). Las piezas se modelan para el derecho; el izquierdo es su reflejo
public enum KitSide
{
	Right,
	Left,
	Both
}

// Estilo de suelo del circuito (5.3): Random sortea uno de los dos al montar la carrera
public enum FloorStyle
{
	Random,
	WetComposite,
	WipeoutHD
}

// Planificador de los tramos de una pieza por tramos colocada sin Spans (spec docs/circuito-suelo-pianos-barrera.md, 5.2)
public enum KitSpanPlanner
{
	None,
	Kerbs
}

// Piezas que se colocan solas con los datos del circuito, sin ir en Pieces (spec docs/circuito-meta-salida.md, 7): la
// meta (s = 0), un pórtico por checkpoint y una por puesto de parrilla; una franja por cresta (spec
// docs/circuito-cresta.md, 3.1); y los túneles (spec docs/circuito-tunel-wipeout.md, 4.2): la pieza por tramos en la
// lista Tunnels y las puntuales en las balizas de aproximación (TunnelBeaconLayout). Los postes de luz (spec
// docs/circuito-postes.md, 4.1) no pasan por las colocaciones del kit: los reparte LightPostLayout y los monta LightPosts
public enum KitAutoPlace
{
	None,
	Finish,
	Checkpoints,
	GridSlots,
	Crests,
	Tunnels,
	LightPosts
}

public static class KitSides
{
	public static bool Covers(KitSide side, KitSide which) => side == KitSide.Both || side == which;

	public static bool Overlap(KitSide a, KitSide b) => a == KitSide.Both || b == KitSide.Both || a == b;
}

// Una superficie (un material) de una pieza, en sus coordenadas (3.2): x lateral (+x a la derecha de la marcha; con
// anclaje Borde, desde el borde hacia fuera), y altura, z a lo largo de s. Colors = máscara (R desgaste, G suciedad,
// B luz incrustada, A libre). Los triángulos van con el criterio de Godot (horario visto desde delante).
public class KitSurface
{
	public Vector3[] Positions = Array.Empty<Vector3>();
	public Vector3[] Normals = Array.Empty<Vector3>();
	public Vector2[] Uvs = Array.Empty<Vector2>();
	public Vector4[] Colors = Array.Empty<Vector4>();
	public int[] Indices = Array.Empty<int>();

	// La misma superficie reflejada en x (normales incluidas) con el orden de sus triángulos invertido, para que siga
	// mirando hacia fuera. Las puntuales se cargan así una vez y se colocan con una rotación sin reflejo (2.3).
	public KitSurface MirrorX()
	{
		var m = new KitSurface
		{
			Positions = new Vector3[Positions.Length],
			Normals = new Vector3[Normals.Length],
			Uvs = (Vector2[])Uvs.Clone(),
			Colors = (Vector4[])Colors.Clone(),
			Indices = new int[Indices.Length]
		};
		for (int i = 0; i < Positions.Length; i++)
			m.Positions[i] = new Vector3(-Positions[i].X, Positions[i].Y, Positions[i].Z);
		for (int i = 0; i < Normals.Length; i++)
			m.Normals[i] = new Vector3(-Normals[i].X, Normals[i].Y, Normals[i].Z);
		for (int t = 0; t + 2 < Indices.Length; t += 3)
		{
			m.Indices[t] = Indices[t];
			m.Indices[t + 1] = Indices[t + 2];
			m.Indices[t + 2] = Indices[t + 1];
		}
		return m;
	}
}

// Lo doblado para un material: lo que pasa a una ArrayMesh. S es la s (m sobre el eje) de cada vértice, para los trozos
public class KitMeshData
{
	public readonly List<Vector3> Positions = new();
	public readonly List<Vector3> Normals = new();
	public readonly List<Vector2> Uvs = new();
	public readonly List<Vector2> Uvs2 = new();
	public readonly List<Vector4> Colors = new();
	public readonly List<float> S = new();
	public readonly List<int> Indices = new();
}
