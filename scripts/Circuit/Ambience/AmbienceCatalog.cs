using System;
using System.Collections.Generic;

namespace Vectory.Circuit;

// Lo que se elige en la fila CONDITIONS de SELECT CIRCUIT (spec docs/circuito-luz-ambiente.md, 2.4), en su orden
public enum AmbienceChoice { Random, Day, Sunset, Night, Haze, Rain }

// Las 5 ambientaciones del juego (spec docs/circuito-luz-ambiente.md, 2): sus ids, en qué mitad del sorteo va cada una,
// dónde está su .tres y el mapa de cada opción de CONDITIONS a su id. Lógica pura, sin Godot.
public static class AmbienceCatalog
{
	public const string ClearNight = "n1";
	public const string RainNight = "n2";
	public const string AmberHaze = "d1";
	public const string ClearDay = "d2";
	public const string Sunset = "d3";

	public const string Folder = "res://circuits/ambience/";

	// La opción de la primera vez (decisión del usuario: NIGHT, no RANDOM)
	public const AmbienceChoice DefaultChoice = AmbienceChoice.Night;

	// Todas, en el orden de la spec (noches y luego días)
	public static readonly IReadOnlyList<string> Ids = new[] { ClearNight, RainNight, AmberHaze, ClearDay, Sunset };

	// Las opciones de CONDITIONS, en el orden en que se recorren (con vuelta)
	public static readonly IReadOnlyList<AmbienceChoice> Choices = new[]
	{
		AmbienceChoice.Random, AmbienceChoice.Day, AmbienceChoice.Sunset,
		AmbienceChoice.Night, AmbienceChoice.Haze, AmbienceChoice.Rain
	};

	public static bool IsKnown(string id) => id != null && IndexOf(id) >= 0;

	// Mitad del sorteo: n1 y n2 son de noche; d1, d2 y d3 de día
	public static bool IsNight(string id) => id == ClearNight || id == RainNight;

	// Archivo del recurso TrackAmbience de cada id; null si el id no existe
	public static string PathOf(string id) => id switch
	{
		ClearNight => Folder + "n1_clear_night.tres",
		RainNight => Folder + "n2_rain_night.tres",
		AmberHaze => Folder + "d1_amber_haze.tres",
		ClearDay => Folder + "d2_clear_day.tres",
		Sunset => Folder + "d3_sunset.tres",
		_ => null
	};

	// Id de la ambientación de cada opción; null con RANDOM
	public static string IdOf(AmbienceChoice choice) => choice switch
	{
		AmbienceChoice.Day => ClearDay,
		AmbienceChoice.Sunset => Sunset,
		AmbienceChoice.Night => ClearNight,
		AmbienceChoice.Haze => AmberHaze,
		AmbienceChoice.Rain => RainNight,
		_ => null
	};

	// Texto de cada opción en el menú y en settings.json
	public static string NameOf(AmbienceChoice choice) => choice switch
	{
		AmbienceChoice.Day => "DAY",
		AmbienceChoice.Sunset => "SUNSET",
		AmbienceChoice.Night => "NIGHT",
		AmbienceChoice.Haze => "HAZE",
		AmbienceChoice.Rain => "RAIN",
		_ => "RANDOM"
	};

	// La opción de un texto de NameOf; false si no es ninguna
	public static bool TryParse(string name, out AmbienceChoice choice)
	{
		foreach (AmbienceChoice c in Choices)
		{
			if (string.Equals(NameOf(c), name, StringComparison.Ordinal))
			{
				choice = c;
				return true;
			}
		}
		choice = AmbienceChoice.Random;
		return false;
	}

	// Las permitidas en un circuito (TrackDefinition.Ambiences), en el orden del catálogo y sin repetir. Vacía o sin
	// ningún id conocido = las 5; los ids desconocidos se ignoran.
	public static IReadOnlyList<string> Allowed(IReadOnlyList<string> circuitAmbiences)
	{
		if (circuitAmbiences == null || circuitAmbiences.Count == 0)
			return Ids;

		var allowed = new List<string>();
		foreach (string id in Ids)
		{
			for (int i = 0; i < circuitAmbiences.Count; i++)
			{
				if (circuitAmbiences[i] == id)
				{
					allowed.Add(id);
					break;
				}
			}
		}
		return allowed.Count > 0 ? allowed : Ids;
	}

	// Si una opción se puede elegir en un circuito: RANDOM siempre; las demás, si su id está permitido
	public static bool IsAvailable(AmbienceChoice choice, IReadOnlyList<string> allowed)
	{
		string id = IdOf(choice);
		if (id == null)
			return true;
		for (int i = 0; i < allowed.Count; i++)
		{
			if (allowed[i] == id)
				return true;
		}
		return false;
	}

	private static int IndexOf(string id)
	{
		for (int i = 0; i < Ids.Count; i++)
		{
			if (Ids[i] == id)
				return i;
		}
		return -1;
	}
}
