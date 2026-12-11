using System;
using System.Numerics;

namespace Vectory.Circuit;

// Cuentas de la luz de una ambientación (spec docs/circuito-luz-ambiente.md, 3 y 4.5), sin Godot. Las usa RaceAmbience al
// montar la carrera y Track para las luces de la pista.
//
//   Dirección del sol o la luna (hacia el astro, y arriba): (cos e · sin a, sin e, cos e · cos a), la de la maqueta.
//   Color del disco en el cielo: el del astro × 0,6 de noche y × 1,2 de día (la maqueta).
//   Luces reales de la pista: energía × TrackLights^1,5.
//   Humedad: con lluvia (Wet), 1 en los dos suelos; si no, la del suelo.
//   Sol dentro del túnel: × (1 − 0,95 · u).
public static class AmbienceLighting
{
	public const float NightDiscTint = 0.6f;
	public const float DayDiscTint = 1.2f;
	public const float RealLightExponent = 1.5f;
	public const float DefaultTunnelSunDrop = 0.95f;

	public static Vector3 SunDirection(float elevationDeg, float azimuthDeg)
	{
		double e = Math.Clamp(elevationDeg, -90f, 90f) * Math.PI / 180.0;
		double a = azimuthDeg * Math.PI / 180.0;
		return new Vector3((float)(Math.Cos(e) * Math.Sin(a)), (float)Math.Sin(e), (float)(Math.Cos(e) * Math.Cos(a)));
	}

	public static float DiscTint(bool night) => night ? NightDiscTint : DayDiscTint;

	// Factor de la energía de las luces reales (y de su brillo pintado) para un TrackLights; sin luces de pista, 0
	public static float RealLightScale(float trackLights) =>
		trackLights <= 0f ? 0f : MathF.Pow(trackLights, RealLightExponent);

	public static float Wetness(bool wet, float floorWetness) => wet ? 1f : Math.Clamp(floorWetness, 0f, 1f);

	// Sol o luna dentro del túnel, con u (0–1) de TunnelAmbient.Inside
	public static float TunnelSun(float u, float drop = DefaultTunnelSunDrop) => TunnelAmbient.Factor(u, drop);
}
