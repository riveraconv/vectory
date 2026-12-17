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

	public AtmosphereLight Light => new(Exposure, AmbientEnergy, SunEnergy, Glow);

	// Los mismos con otra luz
	public AtmosphereValues WithLight(AtmosphereLight light)
	{
		AtmosphereValues v = this;
		v.Exposure = light.Exposure;
		v.AmbientEnergy = light.AmbientEnergy;
		v.SunEnergy = light.SunEnergy;
		v.Glow = light.Glow;
		return v;
	}

	// La línea de F11 (3), con punto decimal, para pasarla al .tres
	public readonly string DumpLine(string id)
	{
		CultureInfo c = CultureInfo.InvariantCulture;
		return string.Create(c,
			$"[Atmosphere] {id} exposure {Exposure:F2} ambient {AmbientEnergy:F2} sun {SunEnergy:F2} glow {Glow:F2} " +
			$"contrast {GradeContrast:F2} saturation {GradeSaturation:F2} brightness {GradeBrightness:F2} " +
			$"vignette {VignetteStrength:F2} softness {VignetteSoftness:F2} grain {GrainStrength:F3} grainsize {GrainSize:F1} " +
			$"fogheight {HeightFogHeight:F0} fogdensity {HeightFogDensity:F3}");
	}
}

// La luz de una ambientación, en unidades de la maqueta
public readonly record struct AtmosphereLight(float Exposure, float AmbientEnergy, float SunEnergy, float Glow);
