using Godot;
using Vectory.Circuit;
using Vectory.Core;
using Vectory.Rivals;

namespace Vectory.Ship;

// Depuración (F9, HULL SHAPES): los contornos con los que choca cada nave, sobre el casco y a la altura de su centro: la
// envolvente contra el muro, las piezas entre naves y una cruz en el punto que toca la barrera (spec docs/naves-9-colision.md,
// 7). Se ven a través de todo. Main solo lo crea en compilaciones de depuración; apagado no dibuja nada.
public partial class HullShapeView : MeshInstance3D
{
	private const float CrossSize = 0.4f;

	// Dura hasta cerrar el juego; no se guarda
	public static bool Shown { get; set; }

	public Player Player { get; set; }
	public RivalField Rivals { get; set; }

	private readonly ImmediateMesh _lines = new();
	private readonly StandardMaterial3D _material = new()
	{
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		VertexColorUseAsAlbedo = true,
		NoDepthTest = true
	};

	public override void _Ready()
	{
		TopLevel = true;
		CastShadow = ShadowCastingSetting.Off;
		Mesh = _lines;
		Visible = false;
	}

	public override void _Process(double delta)
	{
		Visible = Shown && Player != null;
		if (!Visible)
			return;
		_lines.ClearSurfaces();
		_lines.SurfaceBegin(Mesh.PrimitiveType.Lines, _material);
		Draw(Player.GlobalTransform, Player.ExteriorProfile.CollisionShape, Player.LastBarrierTouch);
		if (Rivals != null)
		{
			for (int i = 0; i < Rivals.Ships.Count; i++)
			{
				RivalShip ship = Rivals.Ships[i];
				Draw(ship.GlobalTransform, ship.Car.Ship.Visual.CollisionShape, ship.Car.LastTouch);
			}
		}
		_lines.SurfaceEnd();
	}

	private void Draw(Transform3D ship, HullShape shape, in BarrierTouch touch)
	{
		for (int i = 0; i < shape.Parts.Length; i++)
			Outline(ship, shape.Parts[i], Palette.HullShapePart);
		Outline(ship, shape.Envelope, Palette.HullShapeEnvelope);
		if (!touch.Contact || !touch.OnHull)
			return;
		System.Numerics.Vector2 p = touch.HullPoint;
		Line(ship, new(p.X - CrossSize, p.Y), new(p.X + CrossSize, p.Y), Palette.HullShapeContact);
		Line(ship, new(p.X, p.Y - CrossSize), new(p.X, p.Y + CrossSize), Palette.HullShapeContact);
	}

	private void Outline(Transform3D ship, System.Numerics.Vector2[] points, Color color)
	{
		for (int i = 0; i < points.Length; i++)
			Line(ship, points[i], points[(i + 1) % points.Length], color);
	}

	private void Line(Transform3D ship, System.Numerics.Vector2 a, System.Numerics.Vector2 b, Color color)
	{
		_lines.SurfaceSetColor(color);
		_lines.SurfaceAddVertex(ship * new Vector3(a.X, 0f, -a.Y));
		_lines.SurfaceSetColor(color);
		_lines.SurfaceAddVertex(ship * new Vector3(b.X, 0f, -b.Y));
	}
}
