namespace Vectory.Circuit;

// SOLO DE DEPURACIÓN (spec docs/circuito-atmosfera.md, 3): la luz de cada ambientación en 0.44.3, la columna «hoy» de la
// tabla 2.2, para el modo ACTUAL de F3 (AtmosphereCompare). Se borra al cerrar la spec, junto con F3 (etapa 5).
public static class AtmosphereBaseline
{
	public static bool TryGet(string id, out AtmosphereLight light)
	{
		switch (id)
		{
			case AmbienceCatalog.ClearNight: light = new AtmosphereLight(1.05f, 0.40f, 0.35f, 0.95f); return true;
			case AmbienceCatalog.RainNight: light = new AtmosphereLight(1.10f, 0.32f, 0.08f, 1.15f); return true;
			case AmbienceCatalog.AmberHaze: light = new AtmosphereLight(0.85f, 0.70f, 2.4f, 0.45f); return true;
			case AmbienceCatalog.ClearDay: light = new AtmosphereLight(1.00f, 0.90f, 3.4f, 0.22f); return true;
			case AmbienceCatalog.Sunset: light = new AtmosphereLight(1.00f, 0.50f, 6.6f, 0.80f); return true;
			default: light = default; return false;
		}
	}
}
