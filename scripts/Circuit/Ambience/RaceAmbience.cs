using Godot;
using Vectory.Game;

namespace Vectory.Circuit;

// Entorno de la carrera con su ambientación (spec docs/circuito-luz-ambiente.md, 3 y 4): un Environment propio, distinto
// del de WorldStyle que usan el menú, el selector y el holograma. Cielo (ambience_sky.gdshader, fondo, reflejos y luz
// ambiente), sol o luna (DirectionalLight3D con sombras, fuera de los cascos), niebla de profundidad, exposición,
// tonemap y glow (el de WorldStyle × Glow de la ambientación; BLOOM de SETTINGS sigue mandando). Todo se fija una vez al
// montar (Build), antes de las sondas de reflejo y de la cuenta atrás; en carrera solo cambian valores (el túnel baja el
// sol, el ambiente y el cielo con TunnelEnvironment). El entorno va marcado (WorldStyle.MarkOwnLighting): los cascos no
// le pisan ni el cielo ni el ambiente.
// Las energías del .tres son las de la maqueta (three.js); aquí se pasan a Godot con las escalas de calibrado del grupo
// Ambientación, iguales para las 5. Hijo de Main.
public partial class RaceAmbience : Node3D
{
	public const string SkyShaderPath = "res://shaders/ambience_sky.gdshader";
	// LUT identidad (tools/make_atmosphere_luts.py --neutral): la de una ambientación sin LUT
	public const string NeutralLutPath = "res://circuits/ambience/lut/lut_neutral.png";

	private static readonly StringName SnSkyTop = "sky_top";
	private static readonly StringName SnSkyHorizon = "sky_horizon";
	private static readonly StringName SnSkyBottom = "sky_bottom";
	private static readonly StringName SnSunDirection = "sun_direction";
	private static readonly StringName SnSunColor = "sun_color";
	private static readonly StringName SnSunTint = "sun_tint";
	private static readonly StringName SnSunSize = "sun_size";
	private static readonly StringName SnSunGlow = "sun_glow";
	private static readonly StringName SnClouds = "clouds";
	private static readonly StringName SnCloudColor = "cloud_color";
	private static readonly StringName SnCloudSpeed = "cloud_speed";
	// Niebla de altura para los shaders en suma (spec docs/circuito-atmosfera.md, 6.2): altura en el mundo y densidad
	private static readonly StringName SnFogHeight = "vectory_fog_height";
	private static readonly StringName SnFogHeightDensity = "vectory_fog_height_density";
	// Postes de luz (spec docs/circuito-postes.md, 5.2): x PostLight, y PostBeam
	private static readonly StringName SnPosts = "vectory_posts";

	[ExportGroup("Ambientación")]
	// Tonemap de la carrera: ACES calibrado a la maqueta (visto bueno del usuario, 4.4). Linear es el render de antes
	[Export] public Godot.Environment.ToneMapper Tonemap = Godot.Environment.ToneMapper.Aces;
	[Export] public float ExposureScale = 1f;          // exposición = Exposure de la ambientación × esto
	// Con ACES, el de la maqueta: three.js divide la exposición entre 0,6 y no normaliza al blanco; el de Godot la
	// multiplica por 1,8 y divide por el blanco. Con exposición × (1 / 0,6) / 1,8 y blanco 16 salen iguales
	[Export] public float AcesExposureScale = 0.926f;
	[Export] public float AcesWhite = 16f;
	[Export] public float TonemapWhite = 1f;           // blanco del tonemap con Filmic
	// three.js divide entre π la luz difusa del sol y del hemisferio, y Godot no (spec 2.2): × 1/π
	[Export] public float SunEnergyScale = 1f / Mathf.Pi;      // energía del sol o la luna = SunEnergy × esto
	[Export] public float HemisphereScale = 1f / Mathf.Pi;     // hemisferio = AmbientEnergy × esto
	[Export] public float SkyAmbient = 1f;                     // luz ambiente del cielo (la IBL de la maqueta)
	[Export(PropertyHint.Range, "0,1,0.01")] public float AmbientGroundMix = 0.25f;   // color del hemisferio: arriba con esto de abajo
	[Export] public float SkyEnergy = 1f;              // cielo: fondo, reflejos y ambiente
	[Export] public float GlowScale = 1f;              // glow = el de WorldStyle × Glow de la ambientación × esto
	[Export] public float CloudSpeed = 0.004f;         // las nubes se desplazan vectory_time × esto
	[Export] public Sky.RadianceSizeEnum RadianceSize = Sky.RadianceSizeEnum.Size256;
	[Export] public Sky.ProcessModeEnum SkyProcessMode = Sky.ProcessModeEnum.Quality;   // se calcula una vez al montar

	[ExportSubgroup("Sombras del sol")]
	[Export] public bool SunShadows = true;
	[Export] public float ShadowMaxDistance = 300f;    // m: el corte lejano
	[Export(PropertyHint.Range, "0.01,0.99,0.01")] public float ShadowSplit1 = 0.15f;   // fin del primer corte (fracción)
	[Export] public float ShadowBias = 0.04f;
	[Export] public float ShadowNormalBias = 1.2f;
	[Export] public float ShadowBlur = 1f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float ShadowFadeStart = 0.8f;
	[Export] public bool ShadowBlendSplits = true;
	[Export(PropertyHint.Range, "0,1,0.01")] public float TunnelSunDrop = AmbienceLighting.DefaultTunnelSunDrop;   // sol dentro × (1 − esto · u)

	// Estrellas y lluvia (5.4), con los valores de la maqueta; los monta RaceWeather solo si la ambientación los lleva
	[ExportSubgroup("Lluvia y estrellas")]
	[Export] public int StarCount = StarField.DefaultCount;
	[Export] public float StarRadius = StarField.DefaultRadius;           // m: esfera alrededor de la cámara (Far 4000)
	[Export] public float StarSize = 1.6f;                                // px de lado, fijo en pantalla
	[Export] public int RainLowCount = RainField.DefaultLowCount;         // trazos con PARTICLES en LOW
	[Export] public int RainMediumCount = RainField.DefaultMediumCount;   // …en MEDIUM
	[Export] public int RainHighCount = RainField.DefaultHighCount;       // …en HIGH
	[Export(PropertyHint.Range, "0,1,0.01")] public float RainOpacity = 0.22f;   // en suma
	[Export] public float RainFallSpeed = RainField.DefaultFallSpeed;     // m/s
	[Export] public float RainStrokeLength = RainField.DefaultStrokeLength;   // m: alto del trazo
	[Export] public float RainDrag = RainField.DefaultDrag;               // s: inclinación del trazo × velocidad de tu nave

	// Escenografía (5.1 a 5.3), con los valores de la maqueta; la monta RaceScenery con el circuito ya montado
	[ExportSubgroup("Ciudad")]
	[Export] public float CityRadius = 2600f;          // m: disco alrededor del centro de la caja del circuito
	[Export] public int CityCount = 900;               // edificios que se buscan
	[Export] public float CityBoxMargin = 80f;         // m: caja en planta del trazado + esto (bajo ella, solo bajos)
	[Export] public float CityGroundDrop = 260f;       // m: suelo de la ciudad bajo la cota más baja del trazado
	[Export] public float CityClearance = 100f;        // m: bajo la caja, nada sube a menos de esto de la cota más baja
	[Export] public float CityGap = 6f;                // m: hueco mínimo entre edificios
	[Export] public int CitySectors = 8;               // porciones del disco (una MultiMesh por porción)
	[Export] public Vector2 WindowCell = new(3.4f, 3.8f);   // m: celda de una ventana (ancho, alto)
	[Export(PropertyHint.Range, "0,1,0.01")] public float WindowLitShare = 0.16f;   // ventanas encendidas
	[Export] public float WindowGain = 1.5f;           // ventanas = CityWindows de la ambientación × esto
	[Export] public Vector2 WindowAaRange = new(0.3f, 0.9f);   // fwidth de la celda: de nítido a la media
	[Export(PropertyHint.Range, "0,1,0.01")] public float WindowMeanGlass = 0.42f;   // media de lejos: cristal
	[Export(PropertyHint.Range, "0,1,0.01")] public float WindowMeanLight = 0.05f;   // …y luz
	[Export(PropertyHint.Range, "0,1,0.01")] public float GlassRoughness = 0.12f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float GlassMetallic = 0.6f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float ConcreteRoughness = 0.82f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float ConcreteMetallic = 0.1f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float MachineRoughness = 0.6f;   // máquinas de azotea y antenas
	[Export(PropertyHint.Range, "0,1,0.01")] public float MachineMetallic = 0.5f;
	[Export] public float NeonGain = 1.6f;             // neones = color × esto × CityNeons de la ambientación
	[Export] public float BeaconSize = 7f;             // m de lado
	[Export] public float BeaconGain = 3f;             // en suma
	[Export] public float BeaconBlinkSpeed = 3.2f;     // 0,15 + 0,85 · (0,5 + 0,5 · sin(esto · t))^6
	[Export(PropertyHint.Range, "0,1,0.01")] public float BeaconBlinkFloor = 0.15f;
	[Export] public float BeaconBlinkPower = 6f;

	[ExportSubgroup("Anclajes")]
	[Export] public float AnchorSpacing = AnchorField.DefaultSpacing;     // m de s entre líneas
	[Export] public float AnchorLength = AnchorField.DefaultLength;       // m que cuelgan
	[Export] public int AnchorSegments = AnchorField.DefaultSegments;
	[Export] public float AnchorTop = AnchorField.DefaultTop;             // m a lo largo de N desde la superficie
	[Export] public float AnchorFadePower = AnchorField.DefaultFadePower; // (1 − a)^esto
	[Export(PropertyHint.Range, "0,1,0.01")] public float AnchorPeak = 0.7f;   // cian arriba × esto

	[ExportSubgroup("Polvo")]
	[Export] public float DustSpacing = DustField.DefaultSpacing;         // m de s entre motas
	[Export] public float DustLateralMin = DustField.DefaultLateralMin;   // m del eje
	[Export] public float DustLateralMax = DustField.DefaultLateralMin + DustField.DefaultLateralRange;
	[Export] public float DustHeightMin = DustField.DefaultHeightMin;     // m respecto a la pista (en el marco)
	[Export] public float DustHeightMax = DustField.DefaultHeightMin + DustField.DefaultHeightRange;
	[Export] public float DustSize = 1.1f;                                // m de lado
	[Export(PropertyHint.Range, "0,1,0.01")] public float DustLow = DustField.DefaultLow;         // con PARTICLES en LOW
	[Export(PropertyHint.Range, "0,1,0.01")] public float DustMedium = DustField.DefaultMedium;   // …en MEDIUM
	[Export(PropertyHint.Range, "0,1,0.01")] public float DustHigh = DustField.DefaultHigh;       // …en HIGH

	// Atmósfera (spec docs/circuito-atmosfera.md, 3): arranca con la de la ambientación (Build) y, al cambiar un valor desde
	// el árbol remoto del editor, se aplica al momento (setter, nunca cada frame). La luz va en unidades de la maqueta, con
	// las escalas de Ambientación; el resto se guarda para el etalonaje, la viñeta, el grano y la niebla de altura.
	// No son [Export]: los declara _GetPropertyList solo con el juego en marcha (uso Editor, sin Storage), para que el
	// Inspector local no los enseñe ni la escena los guarde (el script no es [Tool]; antes Main.tscn se quedaba con ellos)
	public float LiveExposure { get => _live.Exposure; set { _live.Exposure = value; ApplyAtmosphere(); } }
	public float LiveAmbientEnergy { get => _live.AmbientEnergy; set { _live.AmbientEnergy = value; ApplyAtmosphere(); } }
	public float LiveSunEnergy { get => _live.SunEnergy; set { _live.SunEnergy = value; ApplyAtmosphere(); } }
	public float LiveGlow { get => _live.Glow; set { _live.Glow = value; ApplyAtmosphere(); } }
	public float LiveGradeContrast { get => _live.GradeContrast; set { _live.GradeContrast = value; ApplyAtmosphere(); } }
	public float LiveGradeSaturation { get => _live.GradeSaturation; set { _live.GradeSaturation = value; ApplyAtmosphere(); } }
	public float LiveGradeBrightness { get => _live.GradeBrightness; set { _live.GradeBrightness = value; ApplyAtmosphere(); } }
	public float LiveVignetteStrength { get => _live.VignetteStrength; set { _live.VignetteStrength = value; ApplyAtmosphere(); } }
	public float LiveVignetteSoftness { get => _live.VignetteSoftness; set { _live.VignetteSoftness = value; ApplyAtmosphere(); } }
	public float LiveGrainStrength { get => _live.GrainStrength; set { _live.GrainStrength = value; ApplyAtmosphere(); } }
	public float LiveGrainSize { get => _live.GrainSize; set { _live.GrainSize = value; ApplyAtmosphere(); } }
	public float LiveHeightFogHeight { get => _live.HeightFogHeight; set { _live.HeightFogHeight = value; ApplyAtmosphere(); } }
	public float LiveHeightFogDensity { get => _live.HeightFogDensity; set { _live.HeightFogDensity = value; ApplyAtmosphere(); } }

	// Postes de luz (spec docs/circuito-postes.md, 5.2)
	public float LivePostLight { get => _live.PostLight; set { _live.PostLight = value; ApplyAtmosphere(); } }
	public float LivePostBeam { get => _live.PostBeam; set { _live.PostBeam = value; ApplyAtmosphere(); } }

	// Cascos (spec docs/circuito-luz-naves.md, 2.5)
	public float LiveHullSun { get => _live.HullSun; set { _live.HullSun = value; ApplyAtmosphere(); } }
	public float LiveHullLights { get => _live.HullLights; set { _live.HullLights = value; ApplyAtmosphere(); } }

	private const string LiveGroup = "Atmósfera · ajuste en vivo";
	private static readonly StringName SnLiveExposure = "LiveExposure";
	private static readonly StringName SnLiveAmbientEnergy = "LiveAmbientEnergy";
	private static readonly StringName SnLiveSunEnergy = "LiveSunEnergy";
	private static readonly StringName SnLiveGlow = "LiveGlow";
	private static readonly StringName SnLiveGradeContrast = "LiveGradeContrast";
	private static readonly StringName SnLiveGradeSaturation = "LiveGradeSaturation";
	private static readonly StringName SnLiveGradeBrightness = "LiveGradeBrightness";
	private static readonly StringName SnLiveVignetteStrength = "LiveVignetteStrength";
	private static readonly StringName SnLiveVignetteSoftness = "LiveVignetteSoftness";
	private static readonly StringName SnLiveGrainStrength = "LiveGrainStrength";
	private static readonly StringName SnLiveGrainSize = "LiveGrainSize";
	private static readonly StringName SnLiveHeightFogHeight = "LiveHeightFogHeight";
	private static readonly StringName SnLiveHeightFogDensity = "LiveHeightFogDensity";
	private static readonly StringName SnLivePostLight = "LivePostLight";
	private static readonly StringName SnLivePostBeam = "LivePostBeam";
	private static readonly StringName SnLiveHullSun = "LiveHullSun";
	private static readonly StringName SnLiveHullLights = "LiveHullLights";

	public override Godot.Collections.Array<Godot.Collections.Dictionary> _GetPropertyList()
	{
		var list = new Godot.Collections.Array<Godot.Collections.Dictionary>
		{
			new() { { "name", LiveGroup }, { "type", (int)Variant.Type.Nil }, { "usage", (int)PropertyUsageFlags.Group }, { "hint_string", "" } }
		};
		list.Add(LiveProperty(SnLiveExposure, PropertyHint.None, ""));
		list.Add(LiveProperty(SnLiveAmbientEnergy, PropertyHint.None, ""));
		list.Add(LiveProperty(SnLiveSunEnergy, PropertyHint.None, ""));
		list.Add(LiveProperty(SnLiveGlow, PropertyHint.None, ""));
		list.Add(LiveProperty(SnLiveGradeContrast, PropertyHint.Range, "0.5,1.5,0.01"));
		list.Add(LiveProperty(SnLiveGradeSaturation, PropertyHint.Range, "0.5,1.5,0.01"));
		list.Add(LiveProperty(SnLiveGradeBrightness, PropertyHint.Range, "0.5,1.5,0.01"));
		list.Add(LiveProperty(SnLiveVignetteStrength, PropertyHint.Range, "0,0.8,0.01"));
		list.Add(LiveProperty(SnLiveVignetteSoftness, PropertyHint.Range, "0.2,1,0.01"));
		list.Add(LiveProperty(SnLiveGrainStrength, PropertyHint.Range, "0,0.15,0.001"));
		list.Add(LiveProperty(SnLiveGrainSize, PropertyHint.Range, "1,3,0.1"));
		list.Add(LiveProperty(SnLiveHeightFogHeight, PropertyHint.Range, "-200,0,1"));
		list.Add(LiveProperty(SnLiveHeightFogDensity, PropertyHint.Range, "0,0.1,0.001"));
		list.Add(LiveProperty(SnLivePostLight, PropertyHint.Range, "0,1.5,0.01"));
		list.Add(LiveProperty(SnLivePostBeam, PropertyHint.Range, "0,1,0.01"));
		list.Add(LiveProperty(SnLiveHullSun, PropertyHint.Range, "0,3,0.01"));
		list.Add(LiveProperty(SnLiveHullLights, PropertyHint.Range, "0,3,0.01"));
		return list;
	}

	private static Godot.Collections.Dictionary LiveProperty(StringName name, PropertyHint hint, string hintString)
	{
		return new Godot.Collections.Dictionary
		{
			{ "name", name }, { "type", (int)Variant.Type.Float }, { "hint", (int)hint },
			{ "hint_string", hintString }, { "usage", (int)PropertyUsageFlags.Editor }
		};
	}

	public override Variant _Get(StringName property)
	{
		if (property == SnLiveExposure) return LiveExposure;
		else if (property == SnLiveAmbientEnergy) return LiveAmbientEnergy;
		else if (property == SnLiveSunEnergy) return LiveSunEnergy;
		else if (property == SnLiveGlow) return LiveGlow;
		else if (property == SnLiveGradeContrast) return LiveGradeContrast;
		else if (property == SnLiveGradeSaturation) return LiveGradeSaturation;
		else if (property == SnLiveGradeBrightness) return LiveGradeBrightness;
		else if (property == SnLiveVignetteStrength) return LiveVignetteStrength;
		else if (property == SnLiveVignetteSoftness) return LiveVignetteSoftness;
		else if (property == SnLiveGrainStrength) return LiveGrainStrength;
		else if (property == SnLiveGrainSize) return LiveGrainSize;
		else if (property == SnLiveHeightFogHeight) return LiveHeightFogHeight;
		else if (property == SnLiveHeightFogDensity) return LiveHeightFogDensity;
		else if (property == SnLivePostLight) return LivePostLight;
		else if (property == SnLivePostBeam) return LivePostBeam;
		else if (property == SnLiveHullSun) return LiveHullSun;
		else if (property == SnLiveHullLights) return LiveHullLights;
		return default;
	}

	public override bool _Set(StringName property, Variant value)
	{
		if (property == SnLiveExposure) LiveExposure = value.AsSingle();
		else if (property == SnLiveAmbientEnergy) LiveAmbientEnergy = value.AsSingle();
		else if (property == SnLiveSunEnergy) LiveSunEnergy = value.AsSingle();
		else if (property == SnLiveGlow) LiveGlow = value.AsSingle();
		else if (property == SnLiveGradeContrast) LiveGradeContrast = value.AsSingle();
		else if (property == SnLiveGradeSaturation) LiveGradeSaturation = value.AsSingle();
		else if (property == SnLiveGradeBrightness) LiveGradeBrightness = value.AsSingle();
		else if (property == SnLiveVignetteStrength) LiveVignetteStrength = value.AsSingle();
		else if (property == SnLiveVignetteSoftness) LiveVignetteSoftness = value.AsSingle();
		else if (property == SnLiveGrainStrength) LiveGrainStrength = value.AsSingle();
		else if (property == SnLiveGrainSize) LiveGrainSize = value.AsSingle();
		else if (property == SnLiveHeightFogHeight) LiveHeightFogHeight = value.AsSingle();
		else if (property == SnLiveHeightFogDensity) LiveHeightFogDensity = value.AsSingle();
		else if (property == SnLivePostLight) LivePostLight = value.AsSingle();
		else if (property == SnLivePostBeam) LivePostBeam = value.AsSingle();
		else if (property == SnLiveHullSun) LiveHullSun = value.AsSingle();
		else if (property == SnLiveHullLights) LiveHullLights = value.AsSingle();
		else return false;
		return true;
	}

	private AtmosphereValues _live;
	private Vector3 _toSun = Vector3.Up;
	private Color _sunColor = Colors.White;
	private Color _hullSky = Colors.White;
	private Vectory.Ship.Player _hullPlayer;          // los cascos que siguen a la ambientación: el tuyo…
	private Vectory.Rivals.RivalField _hullRivals;    // …y los de los rivales (null, sin ellos)
	private string _ambienceId;   // null sin ambientación: no hay atmósfera que aplicar
	private float _lowestSurfaceY;   // cota más baja del trazado (Track.LowestSurfaceY): la base de la niebla de altura
	private Texture3D _ownLut;       // la LUT de la ambientación (la neutra si no lleva)
	private Godot.Environment _cockpitEnvironment;   // el de la cabina 3D que se ve, con el mismo etalonaje (5.3)
	private LightPostPool _postPool;   // las luces reales de los postes (null, un circuito sin ellos)
	private LightPosts _posts;         // y sus haces
	private Vectory.Effects.TunnelVisionView _screenView;   // la de la capa 1, con la viñeta y el grano (7)

	// La línea de F11 con los valores en vivo; null sin ambientación
	public string AtmosphereDumpLine() => _ambienceId == null ? null : _live.DumpLine(_ambienceId);

	// Sol o luna de la carrera (null sin ambientación)
	public DirectionalLight3D Sun { get; private set; }

	public WorldEnvironment World { get; private set; }

	// Estrellas y lluvia de la ambientación (null si no lleva ninguna)
	public RaceWeather Weather { get; private set; }

	// Ciudad, anclajes y polvo (null sin ambientación o sin circuito)
	public RaceScenery Scenery { get; private set; }

	// El entorno de la carrera con esa ambientación; sin ella (no se pudo cargar), el de WorldStyle de siempre.
	// lowestSurfaceY: la cota más baja del trazado (Track.LowestSurfaceY), de la que cuelga la niebla de altura (6.1)
	public WorldEnvironment Build(TrackAmbience a, float lowestSurfaceY)
	{
		if (a == null)
		{
			World = WorldStyle.CreateWorldEnvironment();
			AddChild(World);
			return World;
		}

		_live = AtmosphereOf(a);
		_ambienceId = a.Id;
		_lowestSurfaceY = lowestSurfaceY;
		_ownLut = a.ColorLut ?? GD.Load<Texture3D>(NeutralLutPath);

		System.Numerics.Vector3 d = AmbienceLighting.SunDirection(a.SunElevationDeg, a.SunAzimuthDeg);
		var toSun = new Vector3(d.X, d.Y, d.Z);
		_toSun = toSun;
		_sunColor = a.SunColor;
		// El color del hemisferio de arriba, con su canal más alto a 1: solo el tono, la energía va aparte
		float top = Mathf.Max(a.AmbientSky.R, Mathf.Max(a.AmbientSky.G, a.AmbientSky.B));
		_hullSky = top > 0f ? new Color(a.AmbientSky.R / top, a.AmbientSky.G / top, a.AmbientSky.B / top) : Colors.White;

		var material = new ShaderMaterial { Shader = GD.Load<Shader>(SkyShaderPath) };
		material.SetShaderParameter(SnSkyTop, a.SkyTop);
		material.SetShaderParameter(SnSkyHorizon, a.SkyHorizon);
		material.SetShaderParameter(SnSkyBottom, a.SkyBottom);
		material.SetShaderParameter(SnSunDirection, toSun);
		material.SetShaderParameter(SnSunColor, a.SunColor);
		material.SetShaderParameter(SnSunTint, AmbienceLighting.DiscTint(a.IsNight));
		material.SetShaderParameter(SnSunSize, a.SunDiscSize);
		material.SetShaderParameter(SnSunGlow, a.SunGlow);
		material.SetShaderParameter(SnClouds, a.Clouds);
		material.SetShaderParameter(SnCloudColor, a.CloudColor);
		material.SetShaderParameter(SnCloudSpeed, CloudSpeed);

		Godot.Environment env = WorldStyle.NewEnvironment();
		env.BackgroundMode = Godot.Environment.BGMode.Sky;
		env.BackgroundEnergyMultiplier = SkyEnergy;
		env.Sky = new Sky { SkyMaterial = material, RadianceSize = RadianceSize, ProcessMode = SkyProcessMode };
		env.ReflectedLightSource = Godot.Environment.ReflectionSource.Sky;
		env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
		// Color del hemisferio; la energía y la contribución del cielo, en SetAmbientEnergy (4.2)
		Color ambient = a.AmbientSky.SrgbToLinear().Lerp(a.AmbientGround.SrgbToLinear(), AmbientGroundMix).LinearToSrgb();
		env.AmbientLightColor = new Color(ambient.R, ambient.G, ambient.B);
		SetAmbientEnergy(env, _live.AmbientEnergy);

		// Niebla de profundidad, lineal como la de la maqueta, sin tocar el cielo (4.3)
		env.FogEnabled = true;
		env.FogMode = Godot.Environment.FogModeEnum.Depth;
		env.FogLightColor = a.FogColor;
		env.FogLightEnergy = 1f;
		env.FogDensity = 1f;
		env.FogDepthBegin = a.FogBegin;
		env.FogDepthEnd = Mathf.Max(a.FogEnd, a.FogBegin + 1f);
		env.FogDepthCurve = 1f;
		env.FogSkyAffect = 0f;
		env.FogSunScatter = 0f;
		env.FogAerialPerspective = 0f;
		// Niebla de altura (spec docs/circuito-atmosfera.md, 6.1): la de Godot, con el color de la de profundidad y también
		// en este modo: max(profundidad, 1 − exp(min(0, (y − altura) · densidad))). La pone ApplyAtmosphere
		SetHeightFog(env, _live.HeightFogHeight, _live.HeightFogDensity);
		// Postes de luz: antes de las sondas de reflejo, que capturan sus lentes
		SetPosts(_live.PostLight, _live.PostBeam);

		env.TonemapMode = Tonemap;
		bool aces = Tonemap == Godot.Environment.ToneMapper.Aces;
		env.TonemapExposure = TonemapExposureOf(_live.Exposure);
		env.TonemapWhite = aces ? AcesWhite : TonemapWhite;

		// Etalonaje (spec docs/circuito-atmosfera.md, 5.2): siempre puesto desde el montaje, después del tonemap. En carrera
		// solo cambian los Grade* (ajuste en vivo), nunca adjustment_enabled: sería otro shader
		env.AdjustmentEnabled = true;
		SetGrade(env, _ownLut, _live.GradeContrast, _live.GradeSaturation, _live.GradeBrightness);

		WorldStyle.Register(env, _live.Glow * GlowScale);
		WorldStyle.MarkOwnLighting(env);

		World = new WorldEnvironment { Name = "WorldEnvironment", Environment = env };
		AddChild(World);

		Sun = new DirectionalLight3D
		{
			Name = "Sun",
			LightColor = a.SunColor,
			LightEnergy = _live.SunEnergy * SunEnergyScale,
			// Pista, kit, túnel y lo que venga; los cascos y las cabinas siguen con su HullLightRig (3.2)
			LightCullMask = ~(Vectory.Ship.ShipHull3D.HullLayer | Vectory.Ship.ShipHull3D.RivalLayer) & 0xFFFFFu,
			ShadowEnabled = SunShadows,
			ShadowBias = ShadowBias,
			ShadowNormalBias = ShadowNormalBias,
			ShadowBlur = ShadowBlur,
			DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
			DirectionalShadowMaxDistance = ShadowMaxDistance,
			DirectionalShadowSplit1 = ShadowSplit1,
			DirectionalShadowBlendSplits = ShadowBlendSplits,
			DirectionalShadowFadeStart = ShadowFadeStart,
			SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly
		};
		Vector3 up = Mathf.Abs(toSun.Y) > 0.999f ? Vector3.Forward : Vector3.Up;
		Sun.Basis = Basis.LookingAt(-toSun, up);
		AddChild(Sun);

		BuildWeather(a);

		GD.Print($"[Race] Ambience environment: {a.Id} tonemap={Tonemap} exposure={env.TonemapExposure:F2} " +
			$"sun={Sun.LightEnergy:F2} ambient={env.AmbientLightEnergy:F2} " +
			$"lut={(a.ColorLut != null ? a.ColorLut.ResourcePath.GetFile() : "neutral")} " +
			$"heightfog={env.FogHeight:F1}/{env.FogHeightDensity:F3} lowest={lowestSurfaceY:F1}");
		return World;
	}

	// Los valores de la atmósfera de la ambientación, para arrancar el ajuste en vivo
	private static AtmosphereValues AtmosphereOf(TrackAmbience a) => new()
	{
		Exposure = a.Exposure,
		AmbientEnergy = a.AmbientEnergy,
		SunEnergy = a.SunEnergy,
		Glow = a.Glow,
		GradeContrast = a.GradeContrast,
		GradeSaturation = a.GradeSaturation,
		GradeBrightness = a.GradeBrightness,
		VignetteStrength = a.VignetteStrength,
		VignetteSoftness = a.VignetteSoftness,
		GrainStrength = a.GrainStrength,
		GrainSize = a.GrainSize,
		HeightFogHeight = a.HeightFogHeight,
		HeightFogDensity = a.HeightFogDensity,
		PostLight = a.PostLight,
		PostBeam = a.PostBeam,
		HullSun = a.HullSun,
		HullLights = a.HullLights
	};

	// Exposición de Godot para una de la maqueta (con ACES, la escala de calibrado)
	private float TonemapExposureOf(float exposure) =>
		exposure * ExposureScale * (Tonemap == Godot.Environment.ToneMapper.Aces ? AcesExposureScale : 1f);

	// LUT y retoques finos de Godot sobre ella (adjustment_contrast, _saturation, _brightness)
	private static void SetGrade(Godot.Environment env, Texture3D lut, float contrast, float saturation, float brightness)
	{
		env.AdjustmentColorCorrection = lut;
		env.AdjustmentContrast = contrast;
		env.AdjustmentSaturation = saturation;
		env.AdjustmentBrightness = brightness;
	}

	// Niebla de altura de Godot y la de los shaders en suma (vectory_fog_height*), con la misma altura en el mundo (cota
	// más baja del trazado + height) y densidad; 0, sin ella. Solo valores: nunca cambia de shader
	private void SetHeightFog(Godot.Environment env, float height, float density)
	{
		float y = AmbienceLighting.HeightFogWorldY(_lowestSurfaceY, height);
		float d = Mathf.Max(0f, density);
		env.FogHeight = y;
		env.FogHeightDensity = d;
		RenderingServer.GlobalShaderParameterSet(SnFogHeight, y);
		RenderingServer.GlobalShaderParameterSet(SnFogHeightDensity, d);
	}

	// Postes de luz: la lente, la luz pintada y el haz, por el global; sus luces reales, por LightPostPool. Sin haz
	// (PostBeam 0), sus conos no se dibujan: solo cambia al montar o con el ajuste en vivo
	private void SetPosts(float light, float beam)
	{
		RenderingServer.GlobalShaderParameterSet(SnPosts, new Vector2(light, beam));
		if (_postPool != null && IsInstanceValid(_postPool))
			_postPool.PostLight = light;
		if (_posts != null && IsInstanceValid(_posts))
			_posts.SetBeamsVisible(beam > 0f);
	}

	// Las luces reales de los postes siguen el PostLight del ajuste en vivo, y sus haces, el PostBeam. Al montar, nunca
	// cada frame
	public void SetLightPosts(LightPostPool pool, LightPosts posts)
	{
		if (_ambienceId == null || pool == null)
			return;
		_postPool = pool;
		_posts = posts;
		SetPosts(_live.PostLight, _live.PostBeam);
	}

	public override void _ExitTree()
	{
		// Al salir, sin niebla de altura (menú, selector y la próxima carrera)
		RenderingServer.GlobalShaderParameterSet(SnFogHeight, 0f);
		RenderingServer.GlobalShaderParameterSet(SnFogHeightDensity, 0f);
		RenderingServer.GlobalShaderParameterSet(SnPosts, Vector2.Zero);
	}

	// Godot mezcla color × energía y cielo × energía con la contribución del cielo: para tener cielo × SkyAmbient más
	// el hemisferio × AmbientEnergy × HemisphereScale, energía = la suma y contribución = cielo / energía (4.2)
	private void SetAmbientEnergy(Godot.Environment env, float ambientEnergy)
	{
		float hemisphere = Mathf.Max(0f, ambientEnergy * HemisphereScale);
		float energy = Mathf.Max(SkyAmbient + hemisphere, 1e-4f);
		env.AmbientLightEnergy = energy;
		env.AmbientLightSkyContribution = Mathf.Clamp(SkyAmbient / energy, 0f, 1f);
	}

	// Aplica la atmósfera del ajuste en vivo (al montar arranca con la de la ambientación): luz, etalonaje, viñeta y grano,
	// y niebla de altura. Al montar y al cambiar un valor en vivo; nunca cada frame. Dentro del túnel, TunnelEnvironment
	// toma el ambiente y el sol escritos aquí como su base nueva y los sigue bajando desde ellos
	public void ApplyAtmosphere()
	{
		Godot.Environment env = World?.Environment;
		if (_ambienceId == null || env == null || Sun == null || !IsInstanceValid(env) || !IsInstanceValid(Sun))
			return;
		AtmosphereValues v = _live;
		env.TonemapExposure = TonemapExposureOf(v.Exposure);
		SetAmbientEnergy(env, v.AmbientEnergy);
		Sun.LightEnergy = v.SunEnergy * SunEnergyScale;
		WorldStyle.SetScale(env, v.Glow * GlowScale);
		SetHeightFog(env, v.HeightFogHeight, v.HeightFogDensity);
		SetPosts(v.PostLight, v.PostBeam);
		ApplyHullLights();
		SetGrade(env, _ownLut, v.GradeContrast, v.GradeSaturation, v.GradeBrightness);
		if (_cockpitEnvironment != null && IsInstanceValid(_cockpitEnvironment))
			SetGrade(_cockpitEnvironment, _ownLut, v.GradeContrast, v.GradeSaturation, v.GradeBrightness);
		if (_screenView != null && IsInstanceValid(_screenView))
			_screenView.SetAtmosphere(v.VignetteStrength, v.VignetteSoftness, v.GrainStrength, v.GrainSize);
	}

	// Las naves de la carrera reciben el sol o la luna de la ambientación y la fuerza de sus luces propias (spec
	// docs/circuito-luz-naves.md, 2). Al montar (tu nave antes de crear los rivales, que toman sus luces de ella) y al
	// cambiar un valor en vivo, nunca cada frame. Sin ambientación, los cascos se quedan con sus luces de siempre
	public void SetShips(Vectory.Ship.Player player, Vectory.Rivals.RivalField rivals)
	{
		_hullPlayer = player;
		_hullRivals = rivals;
		ApplyHullLights();
	}

	private void ApplyHullLights()
	{
		if (_ambienceId == null || _hullPlayer == null || !IsInstanceValid(_hullPlayer))
			return;
		_hullPlayer.SetHullAmbience(_live.HullLights, new Vectory.Ship.HullSunLight(_toSun, _sunColor, _live.HullSun, _hullSky));
		if (_hullRivals != null && IsInstanceValid(_hullRivals))
			_hullRivals.SetHullLights(_hullPlayer.BuildHull3DSettings());
	}

	// La vista de la capa 1 (TunnelVisionView) recibe la viñeta y el grano de ApplyAtmosphere; FILM GRAIN lo aplica
	// ella al escribir el shader. Al montar, nunca cada frame. Sin ambientación no se toca: se queda sin viñeta ni grano
	public void SetScreenView(Vectory.Effects.TunnelVisionView view)
	{
		if (_ambienceId == null || view == _screenView)
			return;
		_screenView = view;
		if (view != null)
			ApplyAtmosphere();
	}

	// La cabina 3D lleva el mismo etalonaje que la carrera (spec docs/circuito-atmosfera.md, 5.3, opción A): su entorno
	// queda con adjustment_enabled para siempre (nunca se apaga: sería otro shader) y sigue lo que aplique
	// ApplyAtmosphere (la LUT de la ambientación y los Grade* en vivo). Solo uno, el de la cabina que se ve: al cambiar
	// de nave se suelta el anterior, que se queda parado con el último etalonaje y se pone al día si se vuelve a él.
	// Al montar y al cambiar de nave o de cámara, nunca cada frame. Sin ambientación, la cabina no se toca
	public void SetCockpitEnvironment(Godot.Environment env)
	{
		if (_ambienceId == null || env == _cockpitEnvironment)
			return;
		_cockpitEnvironment = env;
		if (env == null)
			return;
		env.AdjustmentEnabled = true;
		ApplyAtmosphere();
	}

	// Estrellas y lluvia (5.4), solo si la ambientación lleva alguna
	private void BuildWeather(TrackAmbience a)
	{
		if (a.Stars || a.Rain)
		{
			Weather = new RaceWeather
			{
				Name = "Weather",
				Stars = a.Stars,
				Rain = a.Rain,
				StarCount = StarCount,
				StarRadius = StarRadius,
				StarSize = StarSize,
				RainLow = RainLowCount,
				RainMedium = RainMediumCount,
				RainHigh = RainHighCount,
				RainOpacity = RainOpacity,
				RainFallSpeed = RainFallSpeed,
				RainStrokeLength = RainStrokeLength,
				RainDrag = RainDrag
			};
			AddChild(Weather);
		}
		GD.Print($"[Race] Weather: stars={Weather?.StarsDrawn ?? 0} rain={(Weather != null && Weather.HasRain ? "on" : "off")} " +
			$"count={Weather?.RainCount ?? 0}");
	}

	// Ciudad, anclajes y polvo (5.1 a 5.3), con el circuito ya montado: una vez, antes de la cuenta atrás
	public void BuildScenery(TrackAmbience a, Track track)
	{
		if (a == null || track == null || !track.IsBuilt || track.Frame == null)
			return;
		Scenery = new RaceScenery
		{
			Name = "Scenery",
			Ambience = a,
			Frame = track.Frame,
			SlabEdge = track.SlabEdge(),
			LowestY = track.LowestSurfaceY,
			Seed = CityGenerator.SeedFor(track.CircuitId, track.Definition?.CitySeed ?? 0),
			City = new CitySettings
			{
				Radius = CityRadius,
				Count = CityCount,
				BoxMargin = CityBoxMargin,
				GroundDrop = CityGroundDrop,
				Clearance = CityClearance,
				Gap = CityGap,
				Sectors = CitySectors
			},
			GlassRoughness = GlassRoughness,
			GlassMetallic = GlassMetallic,
			ConcreteRoughness = ConcreteRoughness,
			ConcreteMetallic = ConcreteMetallic,
			WindowCell = WindowCell,
			WindowLitShare = WindowLitShare,
			WindowGain = WindowGain,
			WindowAaRange = WindowAaRange,
			WindowMeanGlass = WindowMeanGlass,
			WindowMeanLight = WindowMeanLight,
			MachineRoughness = MachineRoughness,
			MachineMetallic = MachineMetallic,
			NeonGain = NeonGain,
			BeaconSize = BeaconSize,
			BeaconGain = BeaconGain,
			BeaconBlinkSpeed = BeaconBlinkSpeed,
			BeaconBlinkFloor = BeaconBlinkFloor,
			BeaconBlinkPower = BeaconBlinkPower,
			AnchorSpacing = AnchorSpacing,
			AnchorLength = AnchorLength,
			AnchorSegments = AnchorSegments,
			AnchorTop = AnchorTop,
			AnchorFadePower = AnchorFadePower,
			AnchorPeak = AnchorPeak,
			DustSpacing = DustSpacing,
			DustLateralMin = DustLateralMin,
			DustLateralMax = DustLateralMax,
			DustHeightMin = DustHeightMin,
			DustHeightMax = DustHeightMax,
			DustSize = DustSize,
			DustLow = DustLow,
			DustMedium = DustMedium,
			DustHigh = DustHigh
		};
		AddChild(Scenery);
		CityPlan plan = Scenery.Plan;
		GD.Print($"[Race] Scenery: buildings={plan?.Buildings.Count ?? 0} towers={plan?.Towers ?? 0} " +
			$"tiers={plan?.Tiers.Count ?? 0} roofs={plan?.Roofs.Count ?? 0} antennas={plan?.Antennas.Count ?? 0} " +
			$"neons={plan?.Neons.Count ?? 0} anchors={Scenery.AnchorLines} dust={Scenery.DustCount} " +
			$"drawn={Scenery.DustDrawn} seed={Scenery.Seed}");
	}
}
