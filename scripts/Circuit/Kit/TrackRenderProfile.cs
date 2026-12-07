using Godot;

namespace Vectory.Circuit;

// Perfil de render de la carrera para las piezas con luz del kit (spec docs/circuito-kit-base.md, 4.3). Track lo aplica
// al WorldEnvironment de carrera al montarla; cada opción va por separado (Inspector ahora, SETTINGS más adelante). El
// glow no se toca (el de WorldStyle) y no hay tonemap: la carrera sigue sin él.
[GlobalClass]
public partial class TrackRenderProfile : Resource
{
	[Export] public bool Ssr = true;
	[Export] public bool Ssao = true;
	[Export] public bool Ssil = true;

	// Montada pero apagada: se enciende y se ajusta con docs/escenografia.md
	[Export] public bool VolumetricFog = false;
	[Export] public float VolumetricFogDensity = 0.01f;

	[ExportGroup("ReflectionProbes")]
	[Export] public bool ReflectionProbes = true;
	[Export] public float ProbeSpacing = 250f;                         // m de s
	[Export] public float ProbeHeight = 6f;                            // m sobre el eje
	[Export] public Vector3 ProbeSize = new(60f, 30f, 260f);           // ancho, alto y largo (a lo largo de la pista)

	public void Apply(Environment env)
	{
		if (env == null)
			return;
		env.SsrEnabled = Ssr;
		env.SsaoEnabled = Ssao;
		env.SsilEnabled = Ssil;
		env.VolumetricFogEnabled = VolumetricFog;
		env.VolumetricFogDensity = VolumetricFogDensity;
	}
}
