using System;
using System.Collections.Generic;

namespace Vectory.Circuit;

// Sorteo de la ambientación con RANDOM (spec docs/circuito-luz-ambiente.md, 2.3). Lógica pura, sin Godot.
//
//   Primero noche o día al 50 %, y luego una de esa mitad con la misma probabilidad.
//   Si una mitad queda vacía, sale de la otra. Lista vacía = las 5.
public static class AmbiencePicker
{
	// allowed: ids permitidos (AmbienceCatalog.Allowed); los desconocidos se ignoran
	public static string Pick(Random random, IReadOnlyList<string> allowed)
	{
		if (random == null)
			throw new ArgumentNullException(nameof(random));

		IReadOnlyList<string> pool = AmbienceCatalog.Allowed(allowed);
		var nights = new List<string>();
		var days = new List<string>();
		foreach (string id in pool)
			(AmbienceCatalog.IsNight(id) ? nights : days).Add(id);

		List<string> half;
		if (nights.Count == 0)
			half = days;
		else if (days.Count == 0)
			half = nights;
		else
			half = random.Next(2) == 0 ? nights : days;

		return half[random.Next(half.Count)];
	}
}

// Qué ambientación lleva una carrera al montarse (spec 2.3 y 2.4). Lógica pura, sin Godot.
//
//   1. ForceAmbience (depuración) con un id conocido: esa, por encima de todo.
//   2. La de la carrera anterior (REINTENTAR), si vale en el circuito: la misma, también si salió de RANDOM.
//   3. La opción elegida en SELECT CIRCUIT, si vale en el circuito.
//   4. Si no (RANDOM o una que el circuito no permite), sorteo con AmbiencePicker.
public static class AmbienceResolver
{
	public static string Resolve(string forced, AmbienceChoice choice, string retryId,
		IReadOnlyList<string> circuitAmbiences, Random random)
	{
		if (AmbienceCatalog.IsKnown(forced))
			return forced;

		IReadOnlyList<string> allowed = AmbienceCatalog.Allowed(circuitAmbiences);
		if (AmbienceCatalog.IsKnown(retryId) && Contains(allowed, retryId))
			return retryId;

		string chosen = AmbienceCatalog.IdOf(choice);
		if (chosen != null && Contains(allowed, chosen))
			return chosen;

		return AmbiencePicker.Pick(random, allowed);
	}

	private static bool Contains(IReadOnlyList<string> ids, string id)
	{
		for (int i = 0; i < ids.Count; i++)
		{
			if (ids[i] == id)
				return true;
		}
		return false;
	}
}
