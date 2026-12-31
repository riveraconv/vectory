using Godot;
using Vectory.Effects;

namespace Vectory.Ship;

// Nave wireframe de VECTORY (solo el aspecto exterior; la cabina vive en Cockpit). Dibuja el casco de su perfil
// visual: la geometría está en la definición de cada nave (ShipDefinition), no aquí.
public partial class Spaceship : Node3D
{
	private MeshInstance3D _meshInstance;
	private EdgeFlickerMaterial _flickerMaterial;
	private ShipHull3D _hull3D;
	private bool _exteriorVisible = true;
	private Transform3D _idle = Transform3D.Identity;
	private Hull3DSettings _hullSettings = new();

	// Perfil visual de la nave. Se asigna al crear el nodo; después de _Ready, con SetVisual.
	public ShipVisualProfile Visual { get; set; } = ShipDefinitions.Default.Visual;

	// Con casco 3D en el perfil, se dibuja ese en lugar del wireframe. Solo la nave del jugador lo pide: el fantasma,
	// el menú y las naves de prueba siguen con el wireframe (spec docs/cascos-3d-1-vector.md, 4.7). Antes de _Ready.
	public bool Use3DHull { get; set; }

	// Las luces del casco 3D giran con la nave (carrera) o quedan fijas en el mundo (holograma del selector)
	public bool Hull3DLightsFollowShip { get; set; } = true;

	// Capa del casco 3D y si lleva sus propias luces: los rivales van en ShipHull3D.RivalLayer, con un juego de luces
	// común (HullLightRig). Antes de _Ready.
	public uint Hull3DLayer { get; set; } = ShipHull3D.HullLayer;
	public bool Hull3DOwnLights { get; set; } = true;
	// Holograma: luces del casco realzadas y fijas (spec docs/efectos-8-luces.md, 11)
	public bool Hull3DStaticLights { get; set; }

	// Pintura (por estilo de casco: combinación de su catálogo) y daño del casco 3D: se guardan para volver a ponerlos
	// si F10 lo rehace
	private readonly System.Collections.Generic.Dictionary<HullStyle, int> _hullPaints = new();
	private int _hullDamage;
	private System.Numerics.Vector4 _hullWear;
	private HullNoseCopy _noseCopy;   // copia del morro de la cabina del jugador; null en rivales, fantasma y menú
	private bool _hullTimeTrial;
	private int _wireEdgeCount;

	// Llamas de las toberas (spec docs/efectos-6-toberas.md): solo si la nave las pide (carrera, fantasma y menú; el
	// holograma y las naves de prueba, no)
	private ThrusterFlames _thrusters;
	private Transform3D _thrusterOffset = Transform3D.Identity;
	private ThrusterFxSettings _thrusterSettings;
	private float _thrusterPhase;
	private bool _thrusterFull;

	// Estelas de las puntas de las alas (spec docs/efectos-7-estelas.md): solo en carrera, tú y los rivales
	private WingTrails _trails;
	private WingTrailSettings _trailSettings;
	private WingTrailColors _trailColors;

	// Luces de la nave (spec docs/efectos-8-luces.md): solo en carrera, tú y los rivales. Las del casco van en él; la luz
	// en pista y los faros, aquí (en cabina el casco va oculto)
	private ShipLightSettings _lightSettings;
	private int _lightSeed;
	private ShipWorldLights _worldLights;
	// De dónde cuelgan la luz en pista, los focos y las manchas de los faros: un nodo del cuerpo de la nave, para que no se
	// muevan con el casco (spec docs/naves-8-movimiento.md, 5.3). null: de la propia Spaceship. Antes de _Ready
	public Node3D LightMount { get; set; }
	private bool _highBeams;
	private HullLights _worldLightsSource;

	// Thrusters de sustentación (spec docs/naves-7-idle.md, 5): solo en carrera, tú y los rivales, con casco 3D y bocas
	private LiftThrusters _liftThrusters;
	private bool _liftEnabled;
	private float _liftPhase;

	// Casco roto (spec docs/naves-13-destruccion.md, 4 y 17.5): solo en RACE
	private DestroyedHull _destroyedHull;
	private bool _destroyedEnabled;
	private float _destroyedVisibleTo;

	// Destruida: su casco roto en lugar del sano, sin llamas, luces ni estelas
	public bool Destroyed { get; private set; }

	// Los focos del fuego de la chatarra: los del casco roto o, si la nave no lo tiene, los del humo del sano, en su piel. Al montar
	// la carrera, después de EnableDestroyedHull
	public System.Numerics.Vector3[] DestroyedFire()
	{
		if (_destroyedHull != null && _destroyedHull.Fire.Count > 0)
			return new System.Collections.Generic.List<System.Numerics.Vector3>(_destroyedHull.Fire).ToArray();
		DamageSmokeFoci f = Visual.SmokeFoci;
		return new[] { f.Smoke - System.Numerics.Vector3.UnitY * f.SkinGaps.X, f.Smoke2 - System.Numerics.Vector3.UnitY * f.SkinGaps.Y,
			f.Smoke3 - System.Numerics.Vector3.UnitY * f.SkinGaps.Z };
	}

	// Los puntos extremos con los que choca la chatarra: los del casco roto o, si la nave no lo tiene, los del sano. Al montar la
	// carrera, después de EnableDestroyedHull
	public System.Collections.Generic.IReadOnlyList<System.Numerics.Vector3> DestroyedExtremes
	{
		get
		{
			if (_destroyedHull != null)
				return _destroyedHull.Extremes;
			var points = new System.Collections.Generic.List<System.Numerics.Vector3>(Visual.RideExtremes);
			if (Visual.RolledExtremes != null)
				points.AddRange(Visual.RolledExtremes);
			return points;
		}
	}

	// La y de la pista en los ejes de la nave: la altura de vuelo, hacia abajo (spec docs/efectos-8-luces.md, 7.4)
	public float TrackY { get; set; } = -2f;

	// Número de aristas que pueden parpadear por su cuenta con los daños: las líneas del wireframe o, con casco 3D,
	// sus luces (14 en VECTOR, 9 en BLADE)
	public int EdgeCount => _hull3D != null ? _hull3D.FlickerLightCount : _wireEdgeCount;

	public bool HasHull3D => _hull3D != null;

	// Idle (spec docs/naves-7-idle.md, 4): mueve el casco y sus llamas dentro de la nave. Las luces en pista, los focos y las
	// manchas de los faros se quedan quietas: si se mueven a la vez que el casco, Godot rehace en cada frame qué luz toca a cada
	// pieza y la parrilla cuesta más de 2 ms (historial).
	public void SetIdle(in IdlePose pose)
	{
		_idle = new Transform3D(Basis.FromEuler(new Vector3(pose.Pitch, pose.Yaw, pose.Roll)), new Vector3(pose.Lateral, pose.Rise, 0f));
		ApplyIdle();
	}

	private void ApplyIdle()
	{
		if (_meshInstance != null)
			_meshInstance.Transform = _idle;
		if (_hull3D != null)
			_hull3D.Transform = _idle;
		if (_destroyedHull != null)
			_destroyedHull.Transform = _idle;
		if (_thrusters != null)
			_thrusters.Transform = _thrusterOffset * _idle;
		if (_liftThrusters != null)
			_liftThrusters.Transform = _idle;
	}

	// Dónde van las toberas dentro de la nave, además del idle. En cabina solo se ven los chorros del retro, que tienen que ir
	// con la vista y no con lo que se mueve el casco (Player)
	public void SetThrusterOffset(in Transform3D offset)
	{
		if (offset == _thrusterOffset)
			return;
		_thrusterOffset = offset;
		if (_thrusters != null)
			_thrusters.Transform = _thrusterOffset * _idle;
	}

	// Lo que flota el casco dentro de la nave
	public Transform3D IdleTransform => _idle;

	// El casco tal como está dibujado, en el mundo: la nave más su idle
	public Transform3D DrawnTransform => GlobalTransform * _idle;

	public override void _Ready()
	{
		_meshInstance = new MeshInstance3D { Name = "MeshInstance3D", Mesh = BuildMesh() };
		AddChild(_meshInstance);
		if (_thrusterSettings != null)
			CreateThrusters();
		if (_trailSettings != null)
			CreateTrails();
		RebuildHull3D();
	}

	// Enciende las llamas de las toberas, con sus ajustes y un desfase de tiempo propio; full: con diamantes, calor y luz
	// (carrera), si no solo la llama (fantasma y menú). Antes o después de _Ready.
	public void EnableThrusters(ThrusterFxSettings settings, float phase, bool full = true)
	{
		_thrusterSettings = settings ?? ThrusterFxSettings.Default;
		_thrusterPhase = phase;
		_thrusterFull = full;
		if (_meshInstance != null && _thrusters == null)
		{
			CreateThrusters();
			_thrusters.Hull = _hull3D;
			ApplyVisibility();
		}
	}

	private void CreateThrusters()
	{
		_thrusters = new ThrusterFlames { Name = "Thrusters" };
		_thrusters.Setup(_thrusterSettings, Visual.Thrusters, _thrusterPhase, _thrusterFull, Hull3DLayer);
		AddChild(_thrusters);
		if (_lightSettings != null)
			_hull3D?.EnableLights(_lightSettings, _thrusters);
	}

	// Enciende los thrusters de sustentación, con un desfase de tiempo propio. Antes de _Ready.
	public void EnableLift(float phase)
	{
		_liftEnabled = true;
		_liftPhase = phase;
	}

	// Las bocas del casco actual. La luz y el calor cuelgan de la nave, no del idle: quietos no cuestan
	private void RebuildLift()
	{
		if (!_liftEnabled || (_liftThrusters == null && !(LiftMouths?.Count > 0)))
			return;
		if (_liftThrusters == null)
		{
			_liftThrusters = new LiftThrusters(Hull3DLayer, TrackY, _liftPhase, _thrusterSettings);
			AddChild(_liftThrusters);
			AddChild(_liftThrusters.Light);
			AddChild(_liftThrusters.Heat);
		}
		_liftThrusters.SetHull(_hull3D, LiftMouths, Visual.Idle.FlameWith(Visual.Thrusters.Colors));
	}

	// Cada frame, con las bocas ya movidas (LiftState.Update)
	public void ShowLift(LiftState state, in LiftView view, float dt) => _liftThrusters?.Show(state, view, dt);

	// Enciende las luces de la nave en su casco 3D (realce, halos, freno, giro, faros y daño). seed: elige sus
	// luces muertas con daño 3, siempre las mismas. Antes o después de _Ready.
	// highBeams: con largas (la tuya)
	public void EnableLights(ShipLightSettings settings, int seed = 0, bool highBeams = false)
	{
		_highBeams = highBeams;
		_lightSettings = settings ?? ShipLightSettings.Default;
		_lightSeed = seed;
		if (_hull3D != null)
			_hull3D.LightSeed = seed;
		_hull3D?.EnableLights(_lightSettings, _thrusters);
		RebuildWorldLights();
	}

	// Luz en pista y faros de las luces del casco actual (otro casco con F10: otros)
	private void RebuildWorldLights()
	{
		HullLights source = _hull3D?.Lights;
		if (source == _worldLightsSource)
			return;
		_worldLights?.Beams.QueueFree();
		_worldLights?.QueueFree();
		_worldLights = null;
		_worldLightsSource = source;
		if (source == null || _hull3D.Manifest == null)
			return;
		_worldLights = new ShipWorldLights { Name = "WorldLights", CockpitView = !_exteriorVisible };
		AddChild(_worldLights.Beams);
		(LightMount ?? this).AddChild(_worldLights);
		_worldLights.Setup(source, _lightSettings, _hull3D.Manifest, _hull3D.Profile.Style, TrackY, _highBeams);
	}

	// Lo que la nave sabe de la carrera, para sus luces (altura, parrilla, atravesable, TIME TRIAL)
	public void FeedLightContext(in ShipLightContext context) => _hull3D?.Lights?.SetContext(context);

	// Chispas pendientes del parpadeo con daño de sus luces, en el mundo (las suelta Main)
	public int LightSparkCount => Destroyed ? 0 : _hull3D?.Lights?.SparkCount ?? 0;
	public Vector3 LightSparkAt(int i) => _hull3D.Lights.SparkAt(i);
	public void ClearLightSparks() => _hull3D?.Lights?.ClearSparks();

	// Enciende las estelas de las alas, con sus ajustes y la pareja de colores de la nave. Antes de _Ready.
	public void EnableTrails(WingTrailSettings settings, WingTrailColors colors)
	{
		_trailSettings = settings ?? WingTrailSettings.Default;
		_trailColors = colors;
	}

	// Otra pareja de colores, con la estela ya puesta o antes de montarla
	public void SetTrailColors(WingTrailColors colors)
	{
		_trailColors = colors;
		_trails?.SetColors(colors);
	}

	private void CreateTrails()
	{
		_trails = new WingTrails { Name = "WingTrails", Ship = this, Thrusters = _thrusters };
		_trails.Setup(_trailSettings, _trailColors, Visual.TrailTip);
		AddChild(_trails);
	}

	// Movimiento de la nave en este paso de física, para la carga de sus estelas
	public void FeedTrails(float dt, in WingTrailMotion motion) => _trails?.Move(dt, motion);

	// Recolocación: sin estela
	public void ResetTrails() => _trails?.ResetState();

	// Lo que hace la nave en este paso, para sus toberas
	public void FeedThrusters(in ThrusterInput input)
	{
		_thrusters?.Feed(input);
		_hull3D?.Lights?.Feed(input);
	}

	// Recolocación: las toberas, al ralentí al momento
	public void ResetThrusters()
	{
		_thrusters?.ResetState();
		_hull3D?.Lights?.ResetState();
	}

	// Intensidad de las llamas (el fantasma: su transparencia)
	public void SetThrusterOpacity(float opacity)
	{
		if (_thrusters != null)
			_thrusters.Opacity = opacity;
	}

	public void SetHull3DSettings(Hull3DSettings settings)
	{
		_hullSettings = settings;
		_hull3D?.ApplySettings(settings);
	}

	public void SetHullSunFactor(float factor) => _hull3D?.SetSunFactor(factor);

	// Pintura de los cascos 3D de un estilo: una combinación de su catálogo (HullPaints). Se aplica si el casco actual es
	// de ese estilo; si no, se guarda para cuando lo sea.
	public void SetHullPaint(HullStyle style, int combination)
	{
		_hullPaints[style] = combination;
		if (_hull3D != null && _hull3D.Profile.Style == style)
			_hull3D.SetPaint(combination);
	}

	// Combinación puesta para un estilo, o la de por defecto si no se ha puesto ninguna
	public int HullPaint(HullStyle style) =>
		_hullPaints.TryGetValue(style, out int index) && index >= 0 ? HullPaints.Step(style, index, 0) : HullPaints.DefaultIndex(style);

	// Rozaduras acumuladas del casco 3D (izquierda, derecha, morro, popa; spec docs/efectos-5-danos-casco.md)
	public void SetHullWear(System.Numerics.Vector4 wear)
	{
		_hullWear = wear;
		_hull3D?.SetWear(wear);
	}

	// Daño visible del casco 3D: hollín y grietas según el nivel (en TIME TRIAL, nada)
	public void SetHullDamage(int level, bool timeTrial)
	{
		_hullDamage = level;
		_hullTimeTrial = timeTrial;
		_hull3D?.SetDamage(level, timeTrial);
	}

	// Bocas de sustentación del casco 3D actual (spec docs/naves-7-idle.md, 2.3); null sin casco 3D
	public System.Collections.Generic.IReadOnlyList<HullManifestLift> LiftMouths => _hull3D?.Manifest?.Lift;

	// Silueta para la sombra de contacto (spec docs/circuito-luz-naves.md, 4) y la carpeta de su imagen; sin casco 3D, null
	public HullManifestShadow ShadowShape => _hull3D?.Manifest?.Shadow;
	public string ShadowFolder => _hull3D?.Profile.ManifestPath.GetBaseDir();

	// Tiempo de la nave para la anticolisión
	public void UpdateHullEffects(float time)
	{
		_hull3D?.UpdateEffects(time);
	}

	// Copia del morro de la cabina (spec docs/cabinas-3d-4-morros.md, 4.2): la pinta el casco 3D, si es de este casco
	public void SetNoseCopy(HullNoseCopy copy)
	{
		_noseCopy = copy;
		_hull3D?.SetNoseCopy(copy);
	}

	// Balizas del techo del casco 3D (HAMMER): intensidad de la ámbar y de la roja; sin balizas no hace nada
	public void SetHullBeacons(float boost, float damage)
	{
		_hull3D?.SetBeacons(boost, damage);
	}

	// Carga el casco roto de la nave y compila sus shaders: enseñarlo luego no da un tirón. Al montar la carrera, después de
	// _Ready. visibleTo: m a la cámara desde los que no se dibuja (0: siempre)
	public void EnableDestroyedHull(float visibleTo = 0f)
	{
		_destroyedVisibleTo = visibleTo;
		_destroyedEnabled = true;
		RebuildDestroyedHull();
		ApplyIdle();
	}

	// Pone el casco roto en lugar del sano, o al revés
	public void SetDestroyed(bool destroyed)
	{
		if (destroyed == Destroyed)
			return;
		Destroyed = destroyed;
		_destroyedHull?.SetActive(destroyed);
		_hull3D?.Lights?.ClearSparks();
		ResetTrails();
		ApplyDestroyed();
		ApplyVisibility();
	}

	// El roto del casco actual (otro con F10)
	private void RebuildDestroyedHull()
	{
		if (!_destroyedEnabled || (_destroyedHull != null && _destroyedHull.Hull == _hull3D))
			return;
		_destroyedHull?.QueueFree();
		_destroyedHull = null;
		if (_hull3D == null)
			return;
		_destroyedHull = DestroyedHull.For(_hull3D, _destroyedVisibleTo);
		if (_destroyedHull == null)
		{
			GD.Print("[Race] This ship has no destroyed hull: it keeps the healthy one, unlit");
			return;
		}
		AddChild(_destroyedHull);
		if (Destroyed)
			_destroyedHull.SetActive(true);
	}

	private void ApplyDestroyed()
	{
		// Las bocas de sustentación dejan sus gargantas en reposo antes de que el casco se apague
		if (_liftThrusters != null && Destroyed)
			_liftThrusters.Off = true;
		_hull3D?.SetOff(Destroyed, Destroyed && _destroyedHull != null);
		if (_liftThrusters != null && !Destroyed)
			_liftThrusters.Off = false;
	}

	// Pone o quita el casco 3D según el perfil actual; el wireframe se oculta mientras haya uno
	private void RebuildHull3D()
	{
		ShipHull3DProfile profile = Use3DHull ? Visual.Hull3D : null;
		if (_hull3D != null && _hull3D.Profile != profile)
		{
			_hull3D.QueueFree();
			_hull3D = null;
		}
		if (profile != null && _hull3D == null)
		{
			_hull3D = new ShipHull3D
			{
				Name = "Hull3D",
				Profile = profile,
				LightsFollowShip = Hull3DLightsFollowShip,
				Layer = Hull3DLayer,
				OwnLights = Hull3DOwnLights,
				StaticLights = Hull3DStaticLights
			};
			_hull3D.ApplySettings(_hullSettings);
			_hull3D.SetPaint(_hullPaints.TryGetValue(profile.Style, out int paint) ? paint : -1);
			_hull3D.SetNoseCopy(_noseCopy);
			AddChild(_hull3D);
			_hull3D.SetDamage(_hullDamage, _hullTimeTrial);
			_hull3D.SetWear(_hullWear);
			_hull3D.LightSeed = _lightSeed;
			if (_lightSettings != null)
				_hull3D.EnableLights(_lightSettings, _thrusters);
		}
		RebuildLift();
		if (_lightSettings != null)
			RebuildWorldLights();
		_hull3D?.SetDamageShape(Visual.SmokeFoci, Visual.CollisionHalfWidth, Visual.CollisionFront, Visual.CollisionBack);
		if (_thrusters != null)
			_thrusters.Hull = _hull3D;
		RebuildDestroyedHull();
		if (Destroyed)
			ApplyDestroyed();
		ApplyIdle();
		ApplyVisibility();
	}

	private void ApplyVisibility()
	{
		_meshInstance.Visible = _exteriorVisible && _hull3D == null;
		if (_hull3D != null)
			_hull3D.Visible = _exteriorVisible;
		if (_thrusters != null)
		{
			// en cabina solo se ven los chorros del retro, y solo en carrera (spec docs/efectos-8-luces.md v1.2)
			_thrusters.CockpitView = !_exteriorVisible;
			_thrusters.Visible = (_exteriorVisible || _thrusterFull) && !Destroyed;
		}
		if (_liftThrusters != null)
			_liftThrusters.Exterior = _exteriorVisible;
		if (_trails != null)
			_trails.Visible = _exteriorVisible && !Destroyed;
		if (_worldLights != null)
		{
			_worldLights.CockpitView = !_exteriorVisible;
			_worldLights.Visible = !Destroyed;
			_worldLights.Beams.Visible = !Destroyed;
		}
		_destroyedHull?.SetShown(Destroyed && _exteriorVisible);
	}

	// Cambia la nave dibujada. Con el mismo perfil no rehace nada. El material sustituido sigue puesto; el de parpadeo
	// se quita porque está hecho para las aristas del casco anterior: hay que volver a llamar a ShowEdgeFlicker.
	public void SetVisual(ShipVisualProfile visual)
	{
		if (visual == Visual)
			return;
		Visual = visual;
		_meshInstance.Mesh = BuildMesh();
		_thrusters?.SetShape(visual.Thrusters);
		_trails?.SetTip(visual.TrailTip);
		if (_flickerMaterial != null)
		{
			_flickerMaterial = null;
			_meshInstance.SetSurfaceOverrideMaterial(0, null);
		}
		RebuildHull3D();
	}

	// La nave exterior solo se ve en tercera persona (en cabina, el casco 3D tampoco: ni él ni sus luces)
	public void SetExteriorVisible(bool visible)
	{
		_exteriorVisible = visible;
		ApplyVisibility();
	}

	// Sustituye el material de todas las líneas (la nave fantasma lo pinta de un solo color translúcido).
	// null vuelve a los colores normales. Solo después de _Ready (al estar ya en el árbol).
	public void SetMaterialOverride(Material material)
	{
		_meshInstance.MaterialOverride = material;
	}

	// Daños: las aristas apagadas del parpadeo bajan a dimOpacity. La primera llamada cambia el material
	// de la nave por el de parpadeo; sin llamarla (menú, fantasma) la nave conserva su material de siempre.
	public void ShowEdgeFlicker(EdgeFlicker flicker, float dimOpacity)
	{
		// Con casco 3D titilan sus luces (bajan al 20 %, spec docs/cascos-3d-1-vector.md, 6.5)
		if (_hull3D != null)
		{
			_hull3D.ShowLightFlicker(flicker);
			return;
		}
		if (_flickerMaterial == null)
		{
			_flickerMaterial = new EdgeFlickerMaterial(EdgeCount);
			_meshInstance.SetSurfaceOverrideMaterial(0, _flickerMaterial.Material);
		}
		_flickerMaterial.SetDimOpacity(dimOpacity);
		_flickerMaterial.Apply(flicker);
	}

	private ArrayMesh BuildMesh()
	{
		ArrayMesh mesh = ShipLineMesh.Build(Visual.BuildHull(), out int edgeCount);
		_wireEdgeCount = edgeCount;
		return mesh;
	}
}
