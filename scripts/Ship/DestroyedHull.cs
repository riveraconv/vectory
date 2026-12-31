using System.Collections.Generic;
using Godot;
using Vectory.Core;

namespace Vectory.Ship;

// Casco roto de una nave (spec docs/naves-13-destruccion.md, 4.4): carga su modelo y su manifiesto y le pone los shaders de
// shaders/hull_destroyed/ con los materiales del casco sano, así lleva la misma pintura, con marcas o sin ellas. Lo coloca y
// lo enseña Spaceship. Los primeros frames se dibuja encogido a un punto, para que sus shaders se compilen al cargar; después
// queda oculto y no cuesta nada. Las luces que lo iluminan son las del casco sano. El modelo se lee una vez aunque lo lleven varias
// naves de la carrera: comparten las mallas, y cada una tiene sus materiales, con su pintura.
public partial class DestroyedHull : Node3D
{
	private const int WarmFrames = 10;

	private static readonly StringName SnShown = "shown";
	private static readonly StringName SnHeat = "heat";
	private static readonly Aabb Everywhere = new(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f));

	// Los modelos de esta carrera, mientras se monta: solo el primero de cada uno compila sus shaders
	private static readonly Dictionary<string, (PackedScene Scene, DestroyedHullManifest Manifest)> Models = new();

	private sealed record Piece(MeshInstance3D Mesh, ShaderMaterial Material, DestroyedHullMesh Data, string Source);

	private readonly List<Piece> _pieces = new();
	private ShaderMaterial[] _hot = System.Array.Empty<ShaderMaterial>();   // los que van al rojo
	private DestroyedHullManifest _manifest;
	private bool _active, _shown;
	private int _warmed;
	private float _age, _visibleTo;

	// El casco sano del que copia los materiales
	public ShipHull3D Hull { get; private set; }

	// Sus puntos extremos: con ellos choca la chatarra
	public IReadOnlyList<System.Numerics.Vector3> Extremes => _manifest.Extremes;

	// Los focos de su fuego. Una lista nueva cada vez: solo al cargar
	public IReadOnlyList<System.Numerics.Vector3> Fire => _manifest.Fire;

	// Con la carrera ya montada: las naves guardan lo suyo
	public static void ForgetModels() => Models.Clear();

	// El roto de este casco, ya cargado; null si la nave no lo tiene o no se puede leer. visibleTo: m desde los que ya no se dibuja
	// (0: siempre)
	public static DestroyedHull For(ShipHull3D hull, float visibleTo = 0f)
	{
		ShipHull3DProfile profile = hull.Profile;
		if (!profile.HasDestroyedHull || !hull.IsLoaded)
			return null;
		bool first = !Models.TryGetValue(profile.DestroyedModelPath, out var model);
		if (first)
		{
			model.Scene = ResourceLoader.Exists(profile.DestroyedModelPath) ? GD.Load<PackedScene>(profile.DestroyedModelPath) : null;
			model.Manifest = DestroyedHullManifest.Parse(FileAccess.GetFileAsString(profile.DestroyedManifestPath));
			if (model.Scene == null || model.Manifest == null)
			{
				GD.PushError($"[Hull3D] Cannot load {profile.DestroyedModelPath} or {profile.DestroyedManifestPath}");
				return null;
			}
			Models[profile.DestroyedModelPath] = model;
		}
		var destroyed = new DestroyedHull { Name = "DestroyedHull", Hull = hull, _manifest = model.Manifest, _warmed = first ? 0 : WarmFrames,
			_visibleTo = visibleTo };
		destroyed.Build(model.Scene.Instantiate());
		return destroyed;
	}

	private void Build(Node model)
	{
		AddChild(model);
		var meshes = new Dictionary<string, MeshInstance3D>();
		Collect(model, meshes);
		var hot = new List<ShaderMaterial>();
		foreach (DestroyedHullMesh data in _manifest.Meshes)
		{
			if (!meshes.Remove(data.Name, out MeshInstance3D mesh))
			{
				GD.PushError($"[Hull3D] Missing destroyed hull piece: {data.Name}");
				continue;
			}
			var material = new ShaderMaterial { Shader = ShaderFor(data.Kind) };
			SetColors(material);
			if (data.Kind == DestroyedPieceKind.Decal)
				material.RenderPriority = 1;   // por encima del cristal, como en el casco sano
			mesh.Layers = Hull.Layer;
			// Lo que va pegado encima de la chapa no añade sombra a la suya
			mesh.CastShadow = data.Kind is DestroyedPieceKind.Glass or DestroyedPieceKind.Decal or DestroyedPieceKind.Livery
				or DestroyedPieceKind.Overlay ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
			mesh.VisibilityRangeEnd = _visibleTo;
			if (_warmed < WarmFrames)
				mesh.CustomAabb = Everywhere;   // mientras se compila, se dibuja mire donde mire la cámara
			string source = data.HasOwnMaterial ? null : _manifest.SourcePiece(data.Name, Hull.Manifest);
			var piece = new Piece(mesh, material, data, source);
			if (data.HasOwnMaterial && mesh.Mesh.SurfaceGetMaterial(0) is StandardMaterial3D own)
				Copy(own, null, default, piece);
			mesh.SetSurfaceOverrideMaterial(0, material);
			_pieces.Add(piece);
			if (data.Kind is DestroyedPieceKind.Skin or DestroyedPieceKind.Livery or DestroyedPieceKind.Decal
				or DestroyedPieceKind.Overlay or DestroyedPieceKind.Skeleton)
				hot.Add(material);
		}
		// Lo que no está en el manifiesto no lleva su shader: se vería entero encima del casco sano
		foreach (MeshInstance3D unknown in meshes.Values)
		{
			GD.PushError($"[Hull3D] Destroyed hull piece not in the manifest: {unknown.Name}");
			unknown.Visible = false;
		}
		_hot = hot.ToArray();
		SetSize(0f);
		CopyPaint();
		Hull.PaintChanged += CopyPaint;
		Visible = _warmed < WarmFrames;
	}

	private static void Collect(Node node, Dictionary<string, MeshInstance3D> meshes)
	{
		if (node is MeshInstance3D mesh)
			meshes[mesh.Name] = mesh;
		foreach (Node child in node.GetChildren())
			Collect(child, meshes);
	}

	// Ya compilado y entero: ningún proceso por frame
	public override void _Ready() => SetProcess(_active || _warmed < WarmFrames);

	public override void _ExitTree()
	{
		if (Hull != null)
			Hull.PaintChanged -= CopyPaint;
	}

	// ---------------------------------------------------------------
	// Enseñarlo
	// ---------------------------------------------------------------

	// La nave se acaba de romper (los bordes, al rojo vivo) o vuelve a estar sana. Sana, no hace nada en cada frame
	public void SetActive(bool active)
	{
		_active = active;
		_age = 0f;
		SetProcess(active || _warmed < WarmFrames);
	}

	public void SetShown(bool shown)
	{
		if (shown == _shown)
			return;
		_shown = shown;
		SetSize(shown ? 1f : 0f);
		foreach (Piece piece in _pieces)
			piece.Mesh.CustomAabb = shown || _warmed >= WarmFrames ? default : Everywhere;
		Visible = shown || _warmed < WarmFrames;
	}

	// 0: encogido a un punto
	private void SetSize(float size)
	{
		foreach (Piece piece in _pieces)
			piece.Material.SetShaderParameter(SnShown, size);
	}

	public override void _Process(double delta)
	{
		if (_warmed < WarmFrames && ++_warmed == WarmFrames && !_shown)
		{
			foreach (Piece piece in _pieces)
				piece.Mesh.CustomAabb = default;
			Visible = false;
			SetProcess(_active);
		}
		// En cabina no se ve, pero se sigue enfriando
		_age += (float)delta;
		if (!_shown)
			return;
		var heat = new Vector2(DestroyedHeat.Shown(_age), _age);
		for (int i = 0; i < _hot.Length; i++)
			_hot[i].SetShaderParameter(SnHeat, heat);
	}

	// ---------------------------------------------------------------
	// Materiales
	// ---------------------------------------------------------------

	private static readonly Dictionary<string, Shader> Shaders = new();

	private static Shader ShaderFor(DestroyedPieceKind kind)
	{
		string name = kind switch
		{
			DestroyedPieceKind.Skin or DestroyedPieceKind.Livery or DestroyedPieceKind.Overlay => "burnt_skin",
			DestroyedPieceKind.Decal => "burnt_decal",
			DestroyedPieceKind.Glass => "burnt_glass",
			DestroyedPieceKind.Skeleton => "burnt_skeleton",
			_ => "burnt_part"
		};
		if (!Shaders.TryGetValue(name, out Shader shader))
			Shaders[name] = shader = GD.Load<Shader>($"res://shaders/hull_destroyed/{name}.gdshader");
		return shader;
	}

	private static void SetColors(ShaderMaterial material)
	{
		material.SetShaderParameter("soot_color", Raw(Palette.BurntSoot));
		material.SetShaderParameter("soot_light_color", Raw(Palette.BurntSootLight));
		material.SetShaderParameter("ash_color", Raw(Palette.BurntAsh));
		material.SetShaderParameter("rust_color", Raw(Palette.BurntRust));
		material.SetShaderParameter("scratch_color", Raw(Palette.BurntScratch));
		material.SetShaderParameter("inside_color", Raw(Palette.BurntInside));
		material.SetShaderParameter("edge_color", Raw(Palette.BurntEdge));
		material.SetShaderParameter("crack_color", Raw(Palette.BurntCrack));
		material.SetShaderParameter("hot_color", Raw(Palette.BurntHot));
	}

	private static Vector3 Raw(Color c) => new(c.R, c.G, c.B);

	// La pintura que lleva ahora el casco sano. Al cargar, y si cambia (F5) o llega el dibujo de una calca: no cada frame
	private void CopyPaint()
	{
		bool livery = Hull.LiveryVisible;
		foreach (Piece piece in _pieces)
		{
			if (_manifest.NeedsLivery(piece.Data.Name))
				piece.Mesh.Visible = livery;
			if (piece.Data.HasOwnMaterial)
				continue;
			StandardMaterial3D other = null;
			Aabb where = default;
			StandardMaterial3D source = piece.Source != null ? Hull.PieceMaterial(piece.Source)
				: Hull.MaterialNamed(piece.Data.Material, out other, out where);
			if (source == null)
				GD.PushError($"[Hull3D] The hull has no material for the destroyed piece {piece.Data.Name} ({piece.Data.Material})");
			else
				Copy(source, other, where, piece);
		}
	}

	// Los datos de un material del casco sano al del roto. other: el de otras piezas con el mismo material, dentro de where
	private void Copy(StandardMaterial3D source, StandardMaterial3D other, Aabb where, Piece piece)
	{
		ShaderMaterial m = piece.Material;
		bool glass = piece.Data.Kind == DestroyedPieceKind.Glass;
		m.SetShaderParameter("albedo", glass ? Palette.BurntGlass : source.AlbedoColor);
		m.SetShaderParameter("albedo_texture", source.AlbedoTexture);
		m.SetShaderParameter("roughness_texture", source.RoughnessTexture);
		m.SetShaderParameter("roughness_channel", Channel(source.RoughnessTextureChannel));
		m.SetShaderParameter("normal_texture", source.NormalEnabled ? source.NormalTexture : null);
		m.SetShaderParameter("normal_scale", source.NormalScale);
		m.SetShaderParameter("uv_scale", new Vector2(source.Uv1Scale.X, source.Uv1Scale.Y));
		m.SetShaderParameter("specular", source.MetallicSpecular);
		Vector4 finish = Finish(source);
		if (glass)
			finish.Y = 0.25f;   // ahumado: refleja borroso
		m.SetShaderParameter("finish", finish);
		m.SetShaderParameter("iridescence", Hull.IridescenceOf(source));
		if (other == null)
		{
			m.SetShaderParameter("other_min", Vector3.One);   // caja vacía
			m.SetShaderParameter("other_max", -Vector3.One);
			return;
		}
		where = where.Grow(0.005f);
		m.SetShaderParameter("other_min", where.Position);
		m.SetShaderParameter("other_max", where.End);
		m.SetShaderParameter("other_albedo", other.AlbedoColor);
		m.SetShaderParameter("other_finish", Finish(other));
		m.SetShaderParameter("other_iridescence", Hull.IridescenceOf(other));
	}

	private static Vector4 Finish(StandardMaterial3D m) =>
		new(m.Metallic, m.Roughness, m.ClearcoatEnabled ? m.Clearcoat : 0f, m.ClearcoatRoughness);

	private static Vector4 Channel(BaseMaterial3D.TextureChannel channel) => channel switch
	{
		BaseMaterial3D.TextureChannel.Red => new Vector4(1f, 0f, 0f, 0f),
		BaseMaterial3D.TextureChannel.Green => new Vector4(0f, 1f, 0f, 0f),
		BaseMaterial3D.TextureChannel.Blue => new Vector4(0f, 0f, 1f, 0f),
		BaseMaterial3D.TextureChannel.Alpha => new Vector4(0f, 0f, 0f, 1f),
		_ => new Vector4(1f / 3f, 1f / 3f, 1f / 3f, 0f)
	};
}
