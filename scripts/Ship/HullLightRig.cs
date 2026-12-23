using Godot;

namespace Vectory.Ship;

// Sol o luna de los cascos: hacia dónde está (unitario, en el mundo), color y energía de Godot. Sky: el color del cielo de
// la ambientación, el que toma en carrera el contraluz
public readonly record struct HullSunLight(Vector3 ToSun, Color Color, float Energy, Color Sky);

// Las tres luces direccionales de los cascos 3D (principal con sombra, contraluz y relleno, las del prototipo), que solo
// tocan una capa visual y solo proyectan la sombra de esa capa. Cada casco del jugador y del holograma lleva las suyas;
// los rivales comparten un solo juego en su propia capa (spec docs/rivales-1-parrilla.md), porque Godot tiene un tope de
// luces direccionales y, en la misma capa, las de cada casco iluminarían todos los demás.
//
// En carrera la principal hace de sol o de luna (Hull3DSettings.Sun, spec docs/circuito-luz-naves.md, 2.1): fija en el
// mundo, con la dirección y el color de la ambientación, así la luz recorre el casco al girar. Sigue tocando solo los
// cascos y con su sombra de siempre: ni la barrera ni la ciudad se la quitan. El contraluz deja su naranja, que sin nada
// ámbar alrededor parecía un sol: va con el color del cielo, sin brillos, y se apaga en el túnel con el sol.
public partial class HullLightRig : Node3D
{
	private const float ShadowMaxDistance = 40f;

	// Desde dónde llegan (hacia el centro de la nave) y color
	private static readonly Vector3 KeySource = new(4f, 10f, -5f);
	private static readonly Vector3 RimSource = new(-6f, 2.5f, 9f);
	private static readonly Vector3 FillSource = new(8f, 3f, 2f);
	private static readonly Color KeyColor = Color.FromHtml("#FFF1E0");
	private static readonly Color RimColor = Color.FromHtml("#FF9D50");
	private static readonly Color FillColor = Color.FromHtml("#5F8CFF");

	private DirectionalLight3D _key;
	private DirectionalLight3D _rim;
	private DirectionalLight3D _fill;
	private Hull3DSettings _settings = new();
	private float _sunFactor = 1f;
	private bool _sunny;   // la principal hace de sol

	// Capa visual que iluminan (y cuya sombra proyectan)
	public uint Layer { get; set; } = ShipHull3D.HullLayer;

	// Colgadas de su padre (giran con la nave) o fijas en el mundo, giradas media vuelta (holograma). Antes de _Ready.
	public bool FollowParent { get; set; } = true;

	// Con Hull3DSettings.LightScale (la ambientación de la carrera); la copia del morro en la cabina, sin él. Antes de _Ready.
	public bool UseLightScale { get; set; } = true;

	public override void _Ready()
	{
		_key = NewLight("Key", KeySource, KeyColor, true);
		_rim = NewLight("Rim", RimSource, RimColor, false);
		_fill = NewLight("Fill", FillSource, FillColor, false);
		Apply(_settings);
	}

	public void Apply(Hull3DSettings settings)
	{
		_settings = settings;
		if (_key == null)
			return;
		float scale = UseLightScale ? settings.LightScale : 1f;
		if (UseLightScale && settings.Sun is HullSunLight sun)
			ApplySun(sun);
		else
		{
			if (_sunny)
				PlaceOwnKey();
			_key.LightEnergy = settings.KeyEnergy * scale;
		}
		_rim.LightEnergy = settings.RimEnergy * scale * (_sunny ? _sunFactor : 1f);
		_fill.LightEnergy = settings.FillEnergy * scale;
	}

	// Dentro del túnel el sol se apaga como el de la pista. Cada frame: solo escribe si cambia
	public void SetSunFactor(float factor)
	{
		if (factor == _sunFactor)
			return;
		_sunFactor = factor;
		if (_sunny && _settings.Sun is HullSunLight sun)
		{
			_key.LightEnergy = sun.Energy * factor;
			_rim.LightEnergy = _settings.RimEnergy * _settings.LightScale * factor;
		}
	}

	private void ApplySun(HullSunLight sun)
	{
		_sunny = true;
		_key.TopLevel = true;
		Vector3 up = Mathf.Abs(sun.ToSun.Y) > 0.999f ? Vector3.Forward : Vector3.Up;
		_key.GlobalTransform = new Transform3D(Basis.LookingAt(-sun.ToSun, up), Vector3.Zero);
		_key.LightColor = sun.Color;
		_key.LightEnergy = sun.Energy * _sunFactor;
		_rim.LightColor = sun.Sky;
		_rim.LightSpecular = 0f;
	}

	// La principal y el contraluz, otra vez como los crea NewLight
	private void PlaceOwnKey()
	{
		_sunny = false;
		_key.TopLevel = !FollowParent;
		_key.Transform = Transform3D.Identity.LookingAt(-SourceOf(KeySource), Vector3.Up);
		_key.LightColor = KeyColor;
		_rim.LightColor = RimColor;
		_rim.LightSpecular = _key.LightSpecular;
	}

	private DirectionalLight3D NewLight(string name, Vector3 source, Color color, bool shadow)
	{
		var light = new DirectionalLight3D
		{
			Name = name,
			LightColor = color,
			LightCullMask = Layer,
			ShadowCasterMask = Layer,
			ShadowEnabled = shadow,
			ShadowBlur = 1.5f,
			DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
			DirectionalShadowMaxDistance = ShadowMaxDistance
		};
		// Fijas en el mundo: no siguen el giro de la nave. La cámara del holograma mira hacia −Z, así que el juego de luces
		// del prototipo se gira media vuelta para que la principal llegue del lado de la cámara
		light.TopLevel = !FollowParent;
		AddChild(light);
		// Mira desde la fuente hacia el centro, en el espacio de la nave (o del mundo, si no la sigue)
		light.Transform = Transform3D.Identity.LookingAt(-SourceOf(source), Vector3.Up);
		return light;
	}

	private Vector3 SourceOf(Vector3 source) => FollowParent ? source : new Vector3(-source.X, source.Y, -source.Z);
}
