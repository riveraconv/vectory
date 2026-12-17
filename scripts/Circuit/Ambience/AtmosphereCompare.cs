namespace Vectory.Circuit;

public enum AtmosphereMode
{
	Current,   // la de 0.44.3: luz de AtmosphereBaseline, LUT neutra, sin viñeta, sin grano y sin niebla de altura
	New        // la del ajuste en vivo, con todas sus capas salvo la apagada
}

// Capa apagada en NUEVA, en el orden de Mayúsculas + F3
public enum AtmosphereLayer
{
	None,
	Exposure,    // exposición y ambiente: la luz de antes
	Lut,         // etalonaje: LUT neutra y Grade* a 1
	Vignette,
	Grain,
	HeightFog
}

// Lo que tiene que verse con el modo de comparar: los valores (luz incluida) y si va la LUT propia o la neutra
public readonly record struct AtmosphereShown(AtmosphereValues Values, bool OwnLut)
{
	// Sin modo de comparar: todo lo de la ambientación
	public static AtmosphereShown All(in AtmosphereValues values) => new(values, true);
}

// SOLO DE DEPURACIÓN (spec docs/circuito-atmosfera.md, 3): modo de comparar ACTUAL / NUEVA, sin Godot. F3 alterna, y al
// volver a NUEVA no hay ninguna capa apagada; Mayúsculas + F3, solo en NUEVA, apaga una capa cada vez:
// ninguna → sin exposición y ambiente → sin LUT → sin viñeta → sin grano → sin niebla de altura → ninguna.
// Se borra al cerrar la spec, junto con F3 (etapa 5).
public sealed class AtmosphereCompare
{
	public AtmosphereMode Mode { get; private set; } = AtmosphereMode.New;
	public AtmosphereLayer Off { get; private set; } = AtmosphereLayer.None;

	// F3
	public void Toggle()
	{
		Mode = Mode == AtmosphereMode.New ? AtmosphereMode.Current : AtmosphereMode.New;
		Off = AtmosphereLayer.None;
	}

	// Mayúsculas + F3: false (y nada cambia) en ACTUAL
	public bool NextLayer()
	{
		if (Mode != AtmosphereMode.New)
			return false;
		Off = Off == AtmosphereLayer.HeightFog ? AtmosphereLayer.None : Off + 1;
		return true;
	}

	public string Text => Mode == AtmosphereMode.Current ? "ATMOSPHERE: CURRENT" : Off switch
	{
		AtmosphereLayer.Exposure => "ATMOSPHERE: NEW · NO EXPOSURE",
		AtmosphereLayer.Lut => "ATMOSPHERE: NEW · NO LUT",
		AtmosphereLayer.Vignette => "ATMOSPHERE: NEW · NO VIGNETTE",
		AtmosphereLayer.Grain => "ATMOSPHERE: NEW · NO GRAIN",
		AtmosphereLayer.HeightFog => "ATMOSPHERE: NEW · NO HEIGHT FOG",
		_ => "ATMOSPHERE: NEW"
	};

	// Los valores que tocan con los de la ambientación (los del ajuste en vivo) y su luz de antes; sin ella (una
	// ambientación que no está en AtmosphereBaseline), la luz se queda en la nueva
	public AtmosphereShown Resolve(in AtmosphereValues live, AtmosphereLight? baseline)
	{
		bool current = Mode == AtmosphereMode.Current;
		AtmosphereValues v = live;
		if ((current || Off == AtmosphereLayer.Exposure) && baseline is AtmosphereLight before)
			v = v.WithLight(before);
		bool ownLut = !(current || Off == AtmosphereLayer.Lut);
		if (!ownLut)
		{
			v.GradeContrast = 1f;
			v.GradeSaturation = 1f;
			v.GradeBrightness = 1f;
		}
		if (current || Off == AtmosphereLayer.Vignette)
			v.VignetteStrength = 0f;
		if (current || Off == AtmosphereLayer.Grain)
			v.GrainStrength = 0f;
		if (current || Off == AtmosphereLayer.HeightFog)
			v.HeightFogDensity = 0f;
		return new AtmosphereShown(v, ownLut);
	}
}
