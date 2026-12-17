using System;
using System.Collections.Generic;
using Godot;
using Vectory.Core;
using Vectory.Settings;

namespace Vectory.Game;

// Aspecto común de las escenas 3D (menú, selector, holograma...): fondo oscuro y glow.
// Así todas las líneas brillan igual en todas las pantallas. BLOOM de SETTINGS multiplica el glow de todos los entornos
// registrados aquí, también los que ya están en pantalla (ApplyBloom); a 0 %, sin glow. La carrera tiene su propio
// entorno (RaceAmbience, spec docs/circuito-luz-ambiente.md, 4.1), registrado con la escala de glow de su ambientación y
// marcado con MarkOwnLighting: pone su propio cielo y su luz ambiente, y los cascos no se los pisan.
public static class WorldStyle
{
	public const float GlowIntensity = 1.0f;

	private static readonly StringName SnOwnLighting = "vectory_own_lighting";

	private static readonly List<(WeakReference<Godot.Environment> Env, float Scale)> Created = new();

	public static WorldEnvironment CreateWorldEnvironment()
	{
		Godot.Environment env = NewEnvironment();
		Register(env, 1f);
		return new WorldEnvironment { Name = "WorldEnvironment", Environment = env };
	}

	// El entorno de siempre, con el glow de ahora y sin registrar (no sigue los cambios de BLOOM)
	public static Godot.Environment NewEnvironment()
	{
		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Color,
			BackgroundColor = Palette.Background,
			GlowBloom = 0.15f,
			GlowHdrThreshold = 0.8f
		};
		SetGlow(env, 1f);
		return env;
	}

	// Sigue los cambios de BLOOM, con su glow × scale
	public static void Register(Godot.Environment env, float scale)
	{
		if (env == null)
			return;
		SetGlow(env, scale);
		Created.Add((new WeakReference<Godot.Environment>(env), scale));
	}

	// Otra escala de glow para un entorno ya registrado (el ajuste en vivo de la atmósfera); BLOOM sigue mandando
	public static void SetScale(Godot.Environment env, float scale)
	{
		if (env == null)
			return;
		for (int i = Created.Count - 1; i >= 0; i--)
		{
			if (Created[i].Env.TryGetTarget(out Godot.Environment registered) && registered == env)
			{
				Created[i] = (Created[i].Env, scale);
				SetGlow(env, scale);
				return;
			}
		}
	}

	// El entorno pone su propio cielo y su luz ambiente (la carrera con su ambientación)
	public static void MarkOwnLighting(Godot.Environment env) => env?.SetMeta(SnOwnLighting, true);

	public static bool HasOwnLighting(Godot.Environment env) => env != null && env.HasMeta(SnOwnLighting);

	// El BLOOM de ahora en los entornos que sigan vivos
	public static void ApplyBloom()
	{
		for (int i = Created.Count - 1; i >= 0; i--)
		{
			if (Created[i].Env.TryGetTarget(out Godot.Environment env) && GodotObject.IsInstanceValid(env))
				SetGlow(env, Created[i].Scale);
			else
				Created.RemoveAt(i);
		}
	}

	private static void SetGlow(Godot.Environment env, float scale)
	{
		float intensity = GlowIntensity * ActiveSettings.Bloom * scale;
		env.GlowEnabled = intensity > 0f;
		env.GlowIntensity = intensity;
	}
}
