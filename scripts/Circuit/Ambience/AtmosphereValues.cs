using System.Globalization;

namespace Vectory.Circuit;

// Valores de la atmósfera de una ambientación (spec docs/circuito-atmosfera.md, 2.1), sin Godot: los de TrackAmbience o
// los del ajuste en vivo de RaceAmbience. La luz va en las unidades de la maqueta; RaceAmbience le aplica sus escalas.
public struct AtmosphereValues
{
	public float Exposure;
	public float AmbientEnergy;
	public float SunEnergy;
	public float Glow;
	public float GradeContrast;
	public float GradeSaturation;
	public float GradeBrightness;
	public float VignetteStrength;
	public float VignetteSoftness;
	public float GrainStrength;
	public float GrainSize;           // px de pantalla
	public float HeightFogHeight;     // m respecto a la cota más baja del trazado
	public float HeightFogDensity;
	public float PostLight;           // postes de luz (spec docs/circuito-postes.md, 5.2)
	public float PostBeam;
	public float HullSun;             // sol de los cascos y sus luces propias (spec docs/circuito-luz-naves.md, 2.5)
	public float HullLights;

	// La línea de F11 (3), con punto decimal, para pasarla al .tres
	public readonly string DumpLine(string id)
	{
		CultureInfo c = CultureInfo.InvariantCulture;
		return string.Create(c,
			$"[Atmosphere] {id} exposure {Exposure:F2} ambient {AmbientEnergy:F2} sun {SunEnergy:F2} glow {Glow:F2} " +
			$"contrast {GradeContrast:F2} saturation {GradeSaturation:F2} brightness {GradeBrightness:F2} " +
			$"vignette {VignetteStrength:F2} softness {VignetteSoftness:F2} grain {GrainStrength:F3} grainsize {GrainSize:F1} " +
			$"fogheight {HeightFogHeight:F0} fogdensity {HeightFogDensity:F3} " +
			$"postlight {PostLight:F2} postbeam {PostBeam:F2} hullsun {HullSun:F2} hulllights {HullLights:F2}");
	}
}
