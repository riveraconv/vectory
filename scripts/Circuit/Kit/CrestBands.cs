using System.Collections.Generic;
using Godot;
using Vectory.Core;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Señales de cresta del kit (spec docs/circuito-cresta.md, 3 y 4): una escena crest_chevron_band por colocación, en el
// labio, con el marco de la pista (gira en planta y se ladea con el peralte, sin inclinarse con la pendiente). Sin
// colisión: solo dibuja. Cada franja lleva su seguidilla (CrestBandModel) con tu distancia al labio, y su destello y su
// onda cuando la cruza una nave (Cross, desde Track.CrossKitCrest); van al shader como parámetros de instancia. El reloj es el de los elementos de la pista: en pausa se congela. Las reglas de la
// colocación están en CrestBandLayout.
public partial class CrestBands : Node3D
{
	private static readonly StringName SnBandColor = "band_color";
	private static readonly StringName SnWarmWhite = "warm_white";
	private static readonly StringName SnCellWidth = "cell_width";
	private static readonly StringName SnRowHeight = "row_height";
	private static readonly StringName SnRowGap = "row_gap";
	private static readonly StringName SnStroke = "stroke";
	private static readonly StringName SnPulseWidth = "pulse_width";
	private static readonly StringName SnBrightness = "brightness";
	private static readonly StringName SnPhase = "phase";
	private static readonly StringName SnFlash = "flash";
	private static readonly StringName SnRippleRadius = "ripple_radius";
	private static readonly StringName SnRippleFade = "ripple_fade";
	private static readonly StringName SnRippleX = "ripple_x";
	private static readonly StringName SnRippleWidth = "ripple_width";

	// Ajustes (los pone Track, grupo Cresta del Inspector)
	public float Bottom = CrestBandLayout.Bottom;
	public float CellWidth = CrestBandLayout.CellWidth;
	public float RowHeight = 0.72f;
	public float RowGap = 0.12f;
	public float Stroke = 0.12f;
	public float PulseWidth = 0.09f;
	public float Brightness = 1f;
	public float RateFar = CrestBandModel.DefaultRateFar;
	public float RateNear = CrestBandModel.DefaultRateNear;
	public float NearDistance = CrestBandModel.DefaultNearDistance;
	public float FlashDuration = CrestBandModel.DefaultFlashDuration;
	public float RippleDuration = CrestBandModel.DefaultRippleDuration;
	public float RippleSpeed = CrestBandModel.DefaultRippleSpeed;
	public float RippleWidth = 2.2f;

	private Track _track;
	private float _lapLength;
	private float[] _lips = System.Array.Empty<float>();
	private bool[] _reacting = System.Array.Empty<bool>();   // con destello u onda el fotograma anterior
	private CrestBandModel[] _models = System.Array.Empty<CrestBandModel>();
	private MeshInstance3D[] _layers = System.Array.Empty<MeshInstance3D>();   // 2 por franja, en orden
	private float _playerS;
	private bool _hasPlayer;
	private float _lastTime;
	private bool _hasTime;

	public void Build(Track track, IReadOnlyList<KitPlacement> placements, TrackPieceDef def)
	{
		var scene = def != null ? GD.Load<PackedScene>(def.Scene) : null;
		if (scene == null || placements.Count == 0)
			return;
		_track = track;
		_lapLength = track.LapLength;
		_lips = new float[placements.Count];
		_models = new CrestBandModel[placements.Count];
		_reacting = new bool[placements.Count];
		var layers = new List<MeshInstance3D>();
		bool shared = false;
		for (int i = 0; i < placements.Count; i++)
		{
			KitPlacement p = placements[i];
			FramePoint f = track.Frame.At(p.At);
			CrestBandLayout.Orientation(f, out NVec3 right, out NVec3 up, out NVec3 forward);
			var band = scene.Instantiate<Node3D>();
			band.Name = $"CrestBand{i}";
			// Godot mira hacia −Z: z de la pieza = −adelante
			band.Transform = new Transform3D(new Basis(G(right), G(up), -G(forward)), G(f.Position));
			AddChild(band);
			_lips[i] = p.At;
			_models[i] = new CrestBandModel
			{
				RateFar = RateFar, RateNear = RateNear, NearDistance = NearDistance, FlashDuration = FlashDuration,
				RippleDuration = RippleDuration, RippleSpeed = RippleSpeed
			};
			foreach (Node child in band.GetChildren())
			{
				if (child is not MeshInstance3D mesh)
					continue;
				layers.Add(mesh);
				// La malla y el material son de la escena, compartidos por todas: se ajustan una vez
				if (!shared)
					Setup(mesh);
				mesh.Position = new Vector3(0f, Bottom + Height * 0.5f, mesh.Position.Z);
			}
			shared = true;
		}
		_layers = layers.ToArray();
	}

	private float Height => 2f * RowHeight + RowGap;

	private void Setup(MeshInstance3D mesh)
	{
		if (mesh.Mesh is QuadMesh quad)
			quad.Size = new Vector2(CrestBandLayout.Width, Height);
		if (mesh.MaterialOverride is not ShaderMaterial m)
			return;
		m.SetShaderParameter(SnBandColor, Rgb(Palette.KitCrestBand));
		m.SetShaderParameter(SnWarmWhite, Rgb(Palette.KitCrestBandWhite));
		m.SetShaderParameter(SnCellWidth, CellWidth);
		m.SetShaderParameter(SnRowHeight, RowHeight);
		m.SetShaderParameter(SnRowGap, RowGap);
		m.SetShaderParameter(SnStroke, Stroke);
		m.SetShaderParameter(SnPulseWidth, PulseWidth);
		m.SetShaderParameter(SnBrightness, Brightness);
		m.SetShaderParameter(SnRippleWidth, RippleWidth);
	}

	// Una nave cruza la franja "band" por "lateral" (m, + a la derecha)
	public void Cross(int band, float lateral)
	{
		if (band >= 0 && band < _models.Length)
			_models[band].Cross(lateral);
	}

	// Tu nave: su s sobre la vuelta (la pasa Track con SetKitShip)
	public void SetPlayer(float s)
	{
		_playerS = s;
		_hasPlayer = true;
	}

	public override void _Process(double delta)
	{
		if (_track?.Elements == null || _models.Length == 0)
			return;
		float time = _track.Elements.Time;
		float dt = _hasTime ? time - _lastTime : 0f;
		_lastTime = time;
		_hasTime = true;
		for (int i = 0; i < _models.Length; i++)
		{
			float ahead = _hasPlayer ? CrestBandModel.AheadDistance(_playerS, _lips[i], _lapLength) : _lapLength;
			CrestBandModel model = _models[i];
			model.Advance(dt, ahead);
			// Destello y onda solo mientras duran (y una vez más, a 0, al acabar)
			bool reacting = model.Flash > 0f || model.RippleActive;
			bool upload = reacting || _reacting[i];
			_reacting[i] = reacting;
			for (int k = 2 * i; k < 2 * i + 2 && k < _layers.Length; k++)
			{
				MeshInstance3D layer = _layers[k];
				layer.SetInstanceShaderParameter(SnPhase, model.Phase);
				if (!upload)
					continue;
				layer.SetInstanceShaderParameter(SnFlash, model.Flash);
				layer.SetInstanceShaderParameter(SnRippleRadius, model.RippleRadius);
				layer.SetInstanceShaderParameter(SnRippleFade, model.RippleFade);
				layer.SetInstanceShaderParameter(SnRippleX, model.CrossX);
			}
		}
	}

	private static Vector3 Rgb(Color c) => new(c.R, c.G, c.B);

	private static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);
}
