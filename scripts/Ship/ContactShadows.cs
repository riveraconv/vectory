using Godot;
using Vectory.Circuit;

namespace Vectory.Ship;

// Las sombras de contacto de la carrera (spec docs/circuito-luz-naves.md, 4): un plano oscuro por nave, tu nave y los
// rivales, pegado a la pista bajo ella, con la silueta de su casco 3D (hull_*_shadow.png y su medida, del manifiesto).
// Creados al montar; en carrera solo se mueven y cambian de opacidad. Cuánto se ven y cómo crecen, lo dice ContactShadow
// (puro). Sin casco 3D, sin sombra.
public partial class ContactShadows : Node3D
{
	private const string ShaderPath = "res://shaders/contact_shadow.gdshader";
	private const float Gap = 0.025f;   // m sobre la superficie
	// Después de los charcos de los postes y antes de los haces, las llamas, el humo y las chispas (LightPosts)
	private const float Sorting = -150000f;

	private const float DestroyedScale = 0.85f;   // la chatarra, doblada, ocupa menos que su silueta sana (naves-13-destruccion)

	private static readonly StringName SnOpacity = "opacity";
	private static readonly StringName SnSilhouette = "silhouette";

	private sealed class Slot
	{
		public MeshInstance3D Node;
		public ShaderMaterial Material;
		public HullManifestShadow Shape;   // la que lleva puesta: otra nave (F10), otra silueta
		public bool HasTexture;
		public float Written = -1f;
	}

	private Slot[] _slots;
	private Track _track;
	private bool _night;

	public void Setup(Track track, bool night, int ships)
	{
		_track = track;
		_night = night;
		var shader = GD.Load<Shader>(ShaderPath);
		ArrayMesh quad = Quad();
		_slots = new Slot[ships];
		for (int i = 0; i < ships; i++)
		{
			var material = new ShaderMaterial { Shader = shader };
			var node = new MeshInstance3D
			{
				Name = $"Shadow{i}",
				Mesh = quad,
				MaterialOverride = material,
				// Capa que no ven las sondas de reflejo: se quedarían con la sombra de la parrilla
				Layers = RaceWeather.Layer,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				SortingOffset = Sorting,
				Visible = false
			};
			AddChild(node);
			_slots[i] = new Slot { Node = node, Material = material };
		}
	}

	// Cada frame. visible: false en cabina (la tuya) y sin pista debajo
	public void SetShip(int index, Spaceship ship, in SurfacePoint surface, bool visible)
	{
		Slot slot = _slots[index];
		HullManifestShadow shape = visible ? ship.ShadowShape : null;
		ContactShadow rules = _track.HullShadow;
		float opacity = 0f;
		float h = surface.Height - Track.ShipHover;
		if (shape != null && UseShape(slot, shape, ship))
			opacity = rules.OpacityAt(h, _night);
		bool shown = opacity > 0.002f;
		if (slot.Node.Visible != shown)
			slot.Node.Visible = shown;
		if (!shown)
			return;
		if (opacity != slot.Written)
		{
			slot.Written = opacity;
			slot.Node.SetInstanceShaderParameter(SnOpacity, opacity);
		}

		Transform3D hull = ship.DrawnTransform;
		FramePoint frame = surface.Frame;
		Vector3 normal = G(frame.Normal);
		Vector3 forward = -hull.Basis.Z;
		forward -= normal * forward.Dot(normal);
		// De punta (la nave destruida, dando tumbos) no hay rumbo: a lo largo de la pista
		forward = forward.LengthSquared() > 1e-4f ? forward.Normalized() : G(frame.Tangent);
		Vector3 right = forward.Cross(normal);
		// El punto del suelo justo debajo de la nave, tal como está dibujada: el de la superficie puede ser del paso anterior
		Vector3 ground = G(frame.PointAt(surface.Lateral, 0f));
		Vector3 at = hull.Origin;
		at.Y = ground.Y - ((at.X - ground.X) * normal.X + (at.Z - ground.Z) * normal.Z) / normal.Y;

		float scale = rules.ScaleAt(h) * (ship.Destroyed ? DestroyedScale : 1f);
		float width = shape.Size[0] * scale, length = shape.Size[1] * scale;
		at += (right * shape.Center[0] - forward * shape.Center[1]) * scale;
		float lift = ContactShadow.KerbLift(_track.VisualSurface, frame.Distance, surface.Lateral, width, length,
			forward.Dot(G(frame.Tangent)), forward.Dot(G(frame.Right)));
		slot.Node.GlobalTransform = new Transform3D(new Basis(right * width, normal, -forward * length), at + normal * (Gap + lift));
	}

	private static bool UseShape(Slot slot, HullManifestShadow shape, Spaceship ship)
	{
		if (slot.Shape == shape)
			return slot.HasTexture;
		slot.Shape = shape;
		string folder = ship.ShadowFolder;
		var texture = shape.Size.Length == 2 && shape.Center.Length == 2 ? GD.Load<Texture2D>(folder.PathJoin(shape.Image)) : null;
		if (texture == null)
			GD.PushWarning($"[Ship] No contact shadow silhouette: {folder.PathJoin(shape.Image)}");
		slot.Material.SetShaderParameter(SnSilhouette, texture);
		slot.HasTexture = texture != null;
		return slot.HasTexture;
	}

	// 1 × 1 m en XZ. La fila 0 de la silueta es la del morro (−Z)
	private static ArrayMesh Quad()
	{
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[] { new(-0.5f, 0f, -0.5f), new(0.5f, 0f, -0.5f), new(0.5f, 0f, 0.5f), new(-0.5f, 0f, 0.5f) };
		arrays[(int)Mesh.ArrayType.TexUV] = new Vector2[] { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f) };
		arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		return mesh;
	}

	private static Vector3 G(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
}
