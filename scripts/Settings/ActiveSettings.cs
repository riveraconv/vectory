namespace Vectory.Settings;

// Los multiplicadores de SETTINGS que lee el juego en cada paso (spec docs/settings.md, 4). La base sigue saliendo del
// Inspector y esto solo la multiplica: con todo al 100 % el juego se ve exactamente igual que antes. Los pone
// SettingsService al cargar y con cada cambio. Lógica pura: solo datos.
public static class ActiveSettings
{
	public static float Bloom { get; set; } = 1f;          // glow de todas las escenas y de la cabina 3D
	public static float TunnelVision { get; set; } = 1f;   // intensidad de la visión túnel
	public static bool SpeedLines { get; set; } = true;    // líneas de aire del rebufo (y las de velocidad, cuando existan)
	public static float SpeedFov { get; set; } = 1f;       // FOV extra por velocidad y del boost
	public static float CockpitShake { get; set; } = 1f;   // vibración por velocidad y boost (no la sacudida por golpes)
	public static float Particles { get; set; } = 1f;      // chispas y humo de los choques: 0,25 / 0,5 / 1
	public static int ParticlesLevel { get; set; } = 2;    // 0 LOW, 1 MEDIUM, 2 HIGH (en LOW, menos muestras en el túnel)
	public static bool FilmGrain { get; set; } = true;     // grano de la atmósfera en carrera

	// Fracción de PARTICLES (spec docs/efectos-1-choques.md, 7): LOW 25 %, MEDIUM 50 %, HIGH 100 %
	public static float ParticlesFraction(int level) => level switch { 0 => 0.25f, 1 => 0.5f, _ => 1f };

	public static void From(SettingsModel model)
	{
		Bloom = model.Bloom;
		TunnelVision = model.TunnelVision;
		SpeedLines = model.SpeedLines;
		SpeedFov = model.SpeedFov;
		CockpitShake = model.CockpitShake;
		Particles = ParticlesFraction(model.Particles);
		ParticlesLevel = model.Particles;
		FilmGrain = model.FilmGrain;
	}

	// Fuerza del grano que recibe el shader (spec docs/circuito-atmosfera.md, 7.2): la de la ambientación con FILM GRAIN
	// en ON, 0 en OFF
	public static float GrainStrength(float ambience) => GrainStrength(ambience, FilmGrain);

	public static float GrainStrength(float ambience, bool filmGrain) => filmGrain ? ambience : 0f;

	// FOV con el extra por velocidad multiplicado: de baseFov a baseFov + (maxFov − baseFov) × SpeedFov
	public static float ScaledMaxFov(float baseFov, float maxFov) => baseFov + (maxFov - baseFov) * SpeedFov;
}
