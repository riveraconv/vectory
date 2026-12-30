using System.Collections.Generic;
using Godot;
using Vectory.Radar;

namespace Vectory.Ship;

// Cabina de la nave en primera persona: la cámara del mundo y la cabina 3D del perfil visual (Cockpit3DView), que va fija
// en pantalla mientras el mundo se ladea, vibra o se abre con el boost.
// Es independiente de la nave exterior (Spaceship): Player decide cuál de las dos se ve.
// La cabina y el encuadre salen del perfil visual de la nave (ShipDefinition).
public partial class Cockpit : Node3D
{
	private Cockpit3DView _view3D;   // la de la nave actual
	private readonly Dictionary<Cockpit3DProfile, Cockpit3DView> _views3D = new();
	private int _glassLevel;
	private int _glassSeed;
	private CockpitViewRules _rules;
	private RadarSweep _radarSweep;
	private MinimapPath _minimapPath;
	private float _minimapWindowRadius;
	private IReadOnlyList<RaceShip> _radarShips;

	// Número de luces de la cabina: cada una puede parpadear por su cuenta con los daños
	public int EdgeCount => _view3D.FlickerCount;

	public Camera3D Camera { get; private set; }

	// Copia del morro del casco de la cabina actual (spec docs/cabinas-3d-4-morros.md): la pinta el casco 3D
	public HullNoseCopy NoseCopy => _view3D?.NoseCopy;

	// Entorno de la cabina 3D actual, para el etalonaje de la carrera (spec docs/circuito-atmosfera.md, 5.3). Cambia
	// con SetVisual: cada nave tiene su cabina
	public Godot.Environment Environment3D => _view3D?.SceneEnvironment;

	// Perfil visual de la nave. Se asigna al crear el nodo.
	public ShipVisualProfile Visual { get; set; } = ShipDefinitions.Default.Visual;

	// Ajustes iniciales de la cabina 3D. Se asignan al crear el nodo.
	public Cockpit3DSettings Settings3D { get; set; }

	// Si las pantallas de la cabina llevan el HUD de conducción y el radar (y el HUD de pantalla no)
	public bool Screens3DShowHud => Visual.Cockpit3D.Layout.ScreensShowHud;

	private Vector3 CameraPosition => ShipLineMesh.ToGodot(Visual.Cockpit.Eye);
	private float BaseFov => Visual.Cockpit.Fov;
	// La misma en la cámara del mundo y en la de la cabina 3D, o el morro no casa con la pista
	private float Pitch => Visual.Cockpit.PitchRadians;

	// Sacudida por impacto y efectos de cámara (inclinación, vibración, empuje y FOV del boost)
	private Vector2 _shakeOffset;
	private float _shakeRoll;
	private float _bank;
	private Vector2 _vibration;
	private float _push;
	private float _fovExtra;
	private float _ridePitch;        // movimiento en marcha (CockpitRide): rad y m
	private float _rideBack;
	private Vector3 _crash;          // golpes (CrashCamera): cabeceo, giro de la cabeza e inclinación (rad)…
	private Vector3 _crashShift;     // …y desplazamiento (m, en los ejes de la nave)
	private Vector3 _idleOffset;     // idle de la nave (spec docs/naves-7-idle.md, 4.7): la parte que se nota dentro
	private Vector3 _idleRotation;
	private AirLinesView _airLines;

	public override void _Ready()
	{
		// Cámara de cabina (primera persona). La de tercera persona la gestiona Player.
		Camera = new Camera3D
		{
			Name = "Camera3D",
			Position = CameraPosition,
			Rotation = new Vector3(Pitch, 0f, 0f),
			Fov = BaseFov
		};
		AddChild(Camera);
		_airLines = new AirLinesView { Name = "AirLines", Position = CameraPosition };
		AddChild(_airLines);

		EnsureCockpit();
		ApplyRules(CockpitViewRules.For(CameraView.Chase, Screens3DShowHud));
	}

	// Cambia de cabina y de encuadre en plena carrera (panel de ajuste). Después hay que volver a pasar el parpadeo y
	// las reglas de la vista.
	public void SetVisual(ShipVisualProfile visual)
	{
		if (visual == Visual)
			return;
		Visual = visual;
		EnsureCockpit();
		ApplyCamera();
		if (_airLines != null)
			_airLines.Position = CameraPosition;
	}

	// Crea lo que necesite la cabina actual. Una cabina 3D por nave: no se destruye al cambiar de nave, se queda parada,
	// sin dibujarse, para no dar un tirón al volver.
	private void EnsureCockpit()
	{
		if (_views3D.TryGetValue(Visual.Cockpit3D, out _view3D))
			return;
		_view3D = new Cockpit3DView { Name = "Cockpit3DView_" + Visual.Cockpit3D.Style };
		_view3D.Setup(Visual.Cockpit3D, Settings3D, Pitch);
		_views3D[Visual.Cockpit3D] = _view3D;
		AddChild(_view3D);
		if (_radarSweep != null)
			_view3D.SetRadar(_radarSweep, _minimapPath, _minimapWindowRadius, _radarShips);
		_view3D.SetGlassDamage(_glassLevel, _glassSeed);
	}

	// Sacudida de la cámara de cabina (desplazamiento en el plano de la vista, en m, y giro sobre la vista, en rad)
	public void SetShake(Vector2 offset, float roll)
	{
		_shakeOffset = offset;
		_shakeRoll = roll;
		ApplyCamera();
	}

	// Efectos de cámara (spec docs/camara.md): inclinación en curva (rad), vibración (m, en el plano de la vista),
	// empuje hacia atrás (m) y FOV extra (grados) del boost
	public void SetEffects(float bank, Vector2 vibration, float push, float fovExtra)
	{
		_bank = bank;
		_vibration = vibration;
		_push = push;
		_fovExtra = fovExtra;
		ApplyCamera();
	}

	// Movimiento en marcha (spec docs/naves-8-movimiento.md, 4.2): cabeceo (rad) y tirón (m). Se aplica con SetEffects.
	public void SetRide(float pitch, float back)
	{
		_ridePitch = pitch;
		_rideBack = back;
	}

	// Golpes (spec docs/naves-12-choques.md, 9.1 y 9.2): en rad, y shift, en m y en los ejes de la nave. Se aplica con SetEffects.
	public void SetCrash(float pitch, float turn, float roll, Vector3 shift)
	{
		_crashShift = shift;
		_crash = new Vector3(pitch, turn, roll);
	}

	// Idle de la nave: desplazamiento (m) y giro (rad) de la vista, encima de lo demás. Va en cada frame, no en cada paso.
	public void SetIdle(Vector3 offset, Vector3 rotation)
	{
		if (offset == _idleOffset && rotation == _idleRotation)
			return;
		_idleOffset = offset;
		_idleRotation = rotation;
		PlaceCamera();
	}

	private void ApplyCamera()
	{
		PlaceCamera();
		Camera.Fov = BaseFov + _fovExtra;
	}

	private void PlaceCamera()
	{
		Vector2 offset = _shakeOffset + _vibration;
		Camera.Position = CameraPosition + new Vector3(offset.X, offset.Y, _push + _rideBack) + _idleOffset + _crashShift;
		Camera.Rotation = new Vector3(Pitch + _ridePitch, 0f, _shakeRoll + _bank) + _idleRotation + _crash;
	}

	// Líneas de aire del rebufo (spec docs/rivales-4-personalidades.md, 4.2): solo en la vista de cabina
	public void UpdateAirLines(float strength, float speed, float time, in AirLineSettings settings) =>
		_airLines?.UpdateLines(_rules.Cockpit3D, strength, speed, time, settings);

	// Movimiento propio de la cámara de la cabina 3D y sus ajustes
	public void Update3D(in CockpitCameraPose pose, in Cockpit3DSettings settings)
	{
		Settings3D = settings;
		if (_view3D == null || !_view3D.IsNodeReady())
			return;
		_view3D.SetCameraPose(pose);
		_view3D.Apply(settings);
	}

	// Qué se enseña en la vista actual
	public void ApplyRules(in CockpitViewRules rules)
	{
		_rules = rules;
		foreach (Cockpit3DView view in _views3D.Values)
			view.SetShown(rules.Cockpit3D && view == _view3D);
	}

	// Radar y minimapa de las pantallas de la cabina 3D: los de la carrera, solo cambian el tamaño y la paleta
	public void SetRadar(RadarSweep sweep, MinimapPath path, float windowRadius, IReadOnlyList<RaceShip> ships)
	{
		_radarSweep = sweep;
		_minimapPath = path;
		_minimapWindowRadius = windowRadius;
		_radarShips = ships;
		foreach (Cockpit3DView view in _views3D.Values)
			view.SetRadar(sweep, path, windowRadius, ships);
	}

	public void SetMinimapPose(System.Numerics.Vector2 self, System.Numerics.Vector2 planForward)
	{
		_view3D?.SetMinimapPose(self, planForward);
	}

	public void UpdateHud(in CockpitHudInput input, in CockpitLightSettings light, float dt)
	{
		_view3D.UpdateHud(input, light, dt);
	}

	// Luz de las chispas de un choque, por lado (spec docs/efectos-1-choques.md, 14)
	public void SetCrashLight(float left, float right, float energy, float tint, float front, float rear, float endEnergy)
	{
		_view3D?.SetCrashLight(left, right, energy, tint, front, rear, endEnergy);
	}

	// Las luces de la pista que se notan dentro (spec docs/circuito-luz-naves.md, 5), en el mundo de la carrera
	public void SetTrackLights(CockpitMirrorLight[] lights) => _view3D?.SetTrackLights(lights, Camera.GlobalTransform.AffineInverse());

	// Daños: grietas y manchas en el cristal de todas las cabinas (también las que no se ven, por F10)
	public void SetGlassDamage(int level, int seed)
	{
		_glassLevel = level;
		_glassSeed = seed;
		foreach (Cockpit3DView view in _views3D.Values)
			view.SetGlassDamage(level, seed);
	}

	// Daños: las luces apagadas del parpadeo bajan (Cockpit3DView)
	public void ShowEdgeFlicker(EdgeFlicker flicker)
	{
		_view3D.ShowEdgeFlicker(flicker);
	}
}
