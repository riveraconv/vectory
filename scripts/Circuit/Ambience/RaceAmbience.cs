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

	// Sol o luna de la carrera (null sin ambientación)
	public DirectionalLight3D Sun { get; private set; }

	public WorldEnvironment World { get; private set; }

	// Estrellas y lluvia de la ambientación (null si no lleva ninguna)
	public RaceWeather Weather { get; private set; }

	// El entorno de la carrera con esa ambientación; sin ella (no se pudo cargar), el de WorldStyle de siempre
	public WorldEnvironment Build(TrackAmbience a)
	{
		if (a == null)
		{
			World = WorldStyle.CreateWorldEnvironment();
			AddChild(World);
			return World;
		}

		System.Numerics.Vector3 d = AmbienceLighting.SunDirection(a.SunElevationDeg, a.SunAzimuthDeg);
		var toSun = new Vector3(d.X, d.Y, d.Z);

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
		// Godot mezcla color × energía y cielo × energía con la contribución del cielo: para tener cielo × SkyAmbient más
		// el hemisferio × AmbientEnergy × HemisphereScale, energía = la suma y contribución = cielo / energía (4.2)
		Color ambient = a.AmbientSky.SrgbToLinear().Lerp(a.AmbientGround.SrgbToLinear(), AmbientGroundMix).LinearToSrgb();
		env.AmbientLightColor = new Color(ambient.R, ambient.G, ambient.B);
		float hemisphere = Mathf.Max(0f, a.AmbientEnergy * HemisphereScale);
		float energy = Mathf.Max(SkyAmbient + hemisphere, 1e-4f);
		env.AmbientLightEnergy = energy;
		env.AmbientLightSkyContribution = Mathf.Clamp(SkyAmbient / energy, 0f, 1f);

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

		env.TonemapMode = Tonemap;
		bool aces = Tonemap == Godot.Environment.ToneMapper.Aces;
		env.TonemapExposure = a.Exposure * ExposureScale * (aces ? AcesExposureScale : 1f);
		env.TonemapWhite = aces ? AcesWhite : TonemapWhite;

		WorldStyle.Register(env, a.Glow * GlowScale);
		WorldStyle.MarkOwnLighting(env);

		World = new WorldEnvironment { Name = "WorldEnvironment", Environment = env };
		AddChild(World);

		Sun = new DirectionalLight3D
		{
			Name = "Sun",
			LightColor = a.SunColor,
			LightEnergy = a.SunEnergy * SunEnergyScale,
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
			$"sun={Sun.LightEnergy:F2} ambient={env.AmbientLightEnergy:F2}");
		return World;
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
}
