using Godot;

namespace Vectory.Circuit;

// Una ambientación de carrera (spec docs/circuito-luz-ambiente.md, 2.1): cielo, sol o luna, nubes, luz ambiente,
// niebla, exposición, luces de la pista, ciudad, polvo, estrellas, lluvia y suelo mojado.
// Hay un .tres por ambientación en res://circuits/ambience/ (AmbienceCatalog.PathOf). Los colores son datos de la
// ambientación (sRGB, de la maqueta), como el trazado de un circuito: no salen de Palette.
// Las energías son las de la maqueta (three.js) y se calibran en Godot al montar el entorno de carrera.
[GlobalClass]
public partial class TrackAmbience : Resource
{
	[ExportGroup("Identidad")]
	[Export] public string Id = "";               // n1, n2, d1, d2, d3 (AmbienceCatalog)
	[Export] public string Name = "";             // nombre visible, en inglés
	[Export] public bool IsNight = false;         // mitad del sorteo

	[ExportGroup("Cielo")]
	[Export] public Color SkyTop = new(0f, 0f, 0f);
	[Export] public Color SkyHorizon = new(0f, 0f, 0f);
	[Export] public Color SkyBottom = new(0f, 0f, 0f);

	[ExportGroup("Sol o luna")]
	[Export(PropertyHint.Range, "0,90,0.1")] public float SunElevationDeg = 45f;
	[Export(PropertyHint.Range, "0,360,0.1")] public float SunAzimuthDeg = 0f;
	[Export] public Color SunColor = new(1f, 1f, 1f);
	[Export] public float SunEnergy = 1f;
	[Export] public float SunDiscSize = 1f;       // tamaño del disco en el cielo
	[Export] public float SunGlow = 1f;           // fuerza del halo

	[ExportGroup("Nubes")]
	[Export(PropertyHint.Range, "0,1,0.01")] public float Clouds = 0f;
	[Export] public Color CloudColor = new(1f, 1f, 1f);

	[ExportGroup("Luz ambiente")]
	[Export] public Color AmbientSky = new(0f, 0f, 0f);      // hemisferio de arriba
	[Export] public Color AmbientGround = new(0f, 0f, 0f);   // hemisferio de abajo
	[Export] public float AmbientEnergy = 1f;

	[ExportGroup("Niebla")]
	[Export] public Color FogColor = new(0f, 0f, 0f);
	[Export] public float FogBegin = 100f;        // m
	[Export] public float FogEnd = 2000f;         // m
	// Dentro del túnel la niebla baja como el cielo (TunnelEnvironment). Con la niebla muy cerrada (d1), si solo bajara el
	// cielo, la ciudad vista por la boca quedaría más clara que el fondo, como invertida (decisión del usuario: solo en d1)
	[Export] public bool TunnelFogFollowsSky = false;

	[ExportGroup("Exposición")]
	[Export] public float Exposure = 1f;
	[Export] public float Glow = 1f;

	[ExportGroup("Luces")]
	[Export] public float TrackLights = 1f;       // multiplicador de las luces de la pista (emisión y luces reales)
	// Postes de luz (spec docs/circuito-postes.md, 5.2), aparte de TrackLights: de día se ven casi apagados
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float PostLight = 1f;   // su lente, su luz real y su charco
	[Export(PropertyHint.Range, "0,1,0.01")] public float PostBeam = 0f;      // su haz
	[Export] public float CityWindows = 1f;       // ventanas encendidas de la ciudad
	[Export] public float CityNeons = 1f;         // neones de la ciudad
	// Hormigón de la ciudad × esto. Solo de Godot (no está en la maqueta): calibrado contra ella en la etapa 4, porque
	// de día en d2 y d3 las fachadas salían mucho más claras (en d3, también por el sol × 3)
	[Export(PropertyHint.Range, "0,1,0.01")] public float CityConcrete = 1f;
	// Resplandor de la ciudad de noche (emisión en todas las fachadas con el tono medio de las ventanas). Solo de Godot:
	// imita el halo del bloom de la maqueta, que en el juego no se puede abrir sin tocar la pista (etapa 4)
	[Export] public float CityGlow = 0f;
	// Sol o luna de los cascos (spec docs/circuito-luz-naves.md, 2.1): energía de Godot de su luz principal, que en carrera
	// va fija en el mundo con la dirección y el color de esta ambientación. La de la pista no les da: con el sol bajo, la
	// barrera los dejaría a la sombra casi toda la vuelta
	[Export] public float HullSun = 0.75f;
	// Contraluz y relleno propios de los cascos (HullLightRig) × esto, para que con este cielo y este ambiente no se apaguen ni se
	// quemen respecto a antes de las ambientaciones. Solo de Godot (no está en la maqueta); lo fino, en circuito-luz-naves
	[Export] public float HullLights = 1f;

	[ExportGroup("Polvo de luz")]
	[Export] public Color DustColor = new(1f, 1f, 1f);
	[Export(PropertyHint.Range, "0,1,0.01")] public float DustOpacity = 0f;

	[ExportGroup("Rastro")]
	// Polvo que levantan las naves en Wipeout HD (spec docs/naves-10-rastro.md, 6.4). Con lluvia no sale
	[Export] public Color DustTrailColor = new(0.556863f, 0.596078f, 0.682353f);

	[ExportGroup("Clima")]
	[Export] public bool Stars = false;
	[Export] public bool Rain = false;
	[Export] public bool Wet = false;

	// Capa de atmósfera (spec docs/circuito-atmosfera.md, 2.1). La luz son Exposure, AmbientEnergy, SunEnergy y Glow, de
	// arriba; esto va encima: etalonaje, viñeta, grano y niebla de altura
	[ExportGroup("Atmósfera")]
	[Export] public Texture3D ColorLut;           // LUT de 32 × 32 × 32 (sección 5); sin ella, la neutra
	// Retoques finos de Godot sobre la LUT (adjustment_contrast, _saturation, _brightness); 1 = todo en la LUT
	[Export(PropertyHint.Range, "0.5,1.5,0.01")] public float GradeContrast = 1f;
	[Export(PropertyHint.Range, "0.5,1.5,0.01")] public float GradeSaturation = 1f;
	[Export(PropertyHint.Range, "0.5,1.5,0.01")] public float GradeBrightness = 1f;
	[Export(PropertyHint.Range, "0,0.8,0.01")] public float VignetteStrength = 0f;
	[Export(PropertyHint.Range, "0.2,1,0.01")] public float VignetteSoftness = 0.55f;
	[Export(PropertyHint.Range, "0,0.15,0.001")] public float GrainStrength = 0f;
	[Export(PropertyHint.Range, "1,3,0.1")] public float GrainSize = 1.5f;        // px de pantalla
	[Export(PropertyHint.Range, "-200,0,1")] public float HeightFogHeight = -50f;  // m respecto a la cota más baja del trazado
	[Export(PropertyHint.Range, "0,0.1,0.001")] public float HeightFogDensity = 0f;   // 0 = sin niebla de altura
}
