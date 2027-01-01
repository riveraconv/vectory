using Godot;
using Vectory.Circuit;
using Vectory.Core;
using NVector3 = System.Numerics.Vector3;

namespace Vectory.Effects;

// Depuración (F9, WAKE ZONES): los círculos donde pueden saltar las explosiones de la pista (spec docs/naves-10-rastro.md, 10).
// Main solo lo crea en compilaciones de depuración; apagado no dibuja nada.
public partial class BurstZoneView : MeshInstance3D
{
	private const int Sides = 32;
	private const float Height = 0.1f;   // m sobre la pista

	// Dura hasta cerrar el juego; no se guarda
	public static bool Shown { get; set; }

	public Track Track { get; set; }
	public BurstZones Zones { get; set; }

	public override void _Ready()
	{
		TopLevel = true;
		CastShadow = ShadowCastingSetting.Off;
		Visible = false;
		if (Track?.Frame == null || Zones == null || Zones.Count == 0)
			return;
		var lines = new ImmediateMesh();
		lines.SurfaceBegin(Mesh.PrimitiveType.Lines, new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = Palette.BurstZone,
			NoDepthTest = true
		});
		for (int i = 0; i < Zones.Count; i++)
			for (int k = 0; k < Sides; k++)
			{
				lines.SurfaceAddVertex(Point(Zones[i], k));
				lines.SurfaceAddVertex(Point(Zones[i], k + 1));
			}
		lines.SurfaceEnd();
		Mesh = lines;
	}

	public override void _Process(double delta)
	{
		if (Visible != Shown)
			Visible = Shown;
	}

	private Vector3 Point(in BurstZone zone, int corner)
	{
		float angle = Mathf.Tau * corner / Sides;
		NVector3 p = Track.Frame.At(zone.Distance + Mathf.Cos(angle) * zone.Radius).PointAt(zone.Lateral + Mathf.Sin(angle) * zone.Radius, Height);
		return new Vector3(p.X, p.Y, p.Z);
	}
}
