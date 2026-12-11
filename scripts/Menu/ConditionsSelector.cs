using System.Collections.Generic;
using Vectory.Circuit;

namespace Vectory.Menu;

// Valor de la fila CONDITIONS de SELECT CIRCUIT (spec docs/circuito-luz-ambiente.md, 2.4). Lógica pura, sin Godot.
//
//   Orden RANDOM → DAY → SUNSET → NIGHT → HAZE → RAIN, con vuelta en los dos sentidos.
//   Solo salen las opciones que permite el circuito (TrackDefinition.Ambiences), más RANDOM.
//   Si la opción que hay (la guardada o la de por defecto, NIGHT) no vale en el circuito, pasa a RANDOM.
public sealed class ConditionsSelector
{
	private readonly List<AmbienceChoice> _available = new();

	public AmbienceChoice Choice { get; private set; }

	// Las opciones que se pueden elegir en el circuito actual, en su orden
	public IReadOnlyList<AmbienceChoice> Available => _available;

	// choice: la guardada del modo; circuitAmbiences: las del circuito que se ve (vacía o null = las 5)
	public ConditionsSelector(AmbienceChoice choice, IReadOnlyList<string> circuitAmbiences)
	{
		Choice = choice;
		SetCircuit(circuitAmbiences);
	}

	// Al cambiar de circuito: rehace la lista y, si la opción que hay no vale en él, pasa a RANDOM
	public void SetCircuit(IReadOnlyList<string> circuitAmbiences)
	{
		IReadOnlyList<string> allowed = AmbienceCatalog.Allowed(circuitAmbiences);
		_available.Clear();
		foreach (AmbienceChoice choice in AmbienceCatalog.Choices)
		{
			if (AmbienceCatalog.IsAvailable(choice, allowed))
				_available.Add(choice);
		}

		if (!_available.Contains(Choice))
			Choice = AmbienceChoice.Random;
	}

	public void Next() => Move(1);

	public void Previous() => Move(-1);

	private void Move(int step)
	{
		int n = _available.Count;
		int index = _available.IndexOf(Choice);
		Choice = _available[((index + step) % n + n) % n];
	}
}
