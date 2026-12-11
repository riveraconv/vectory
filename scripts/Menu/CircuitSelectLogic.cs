using System;
using System.Collections.Generic;
using Vectory.Circuit;
using Vectory.Game;

namespace Vectory.Menu;

// Qué tiene que hacer quien usa SELECT CIRCUIT tras una llamada
public enum CircuitSelectAction { None, Start, BackToMenu }

// Lógica de la pantalla SELECT CIRCUIT (sin Godot): modo, circuito que se ve, la fila CONDITIONS y las opciones
// SHIP SELECTION / BACK. No carga escenas ni toca GameSession: devuelve qué hay que hacer.
//
//   Al abrirse: el circuito recordado (si está en la lista) o el primero, con SHIP SELECTION seleccionada.
//   Circuito anterior / siguiente con vuelta (sin efecto con un solo circuito).
//   CONDITIONS (spec docs/circuito-luz-ambiente.md, 2.4): la primera fila; su valor cambia con NextAmbience /
//   PreviousAmbience (y con Choose, hacia delante), y se filtra por las ambientaciones del circuito que se ve.
//   SHIP SELECTION -> Start (con CircuitPath y Ambience); BACK o ESC -> BackToMenu.
public sealed class CircuitSelectLogic
{
	public const string ConditionsId = "CONDITIONS";
	public const string StartId = "START";
	public const string BackId = "BACK";
	public const string StartLabel = "SHIP SELECTION";

	private readonly IReadOnlyList<string> _paths;
	private readonly IReadOnlyList<IReadOnlyList<string>> _ambiences;
	private readonly ConditionsSelector _conditions;

	public GameMode Mode { get; }

	public int CircuitCount => _paths.Count;

	// Circuito que se muestra (índice en la lista de circuitos)
	public int CircuitIndex { get; private set; }

	// Ruta del TrackDefinition del circuito que se muestra
	public string CircuitPath => _paths[CircuitIndex];

	public bool CanChangeCircuit => CircuitCount > 1;

	// CONDITIONS / SHIP SELECTION / BACK
	public MenuModel Menu { get; }

	// Opción de CONDITIONS (ya filtrada por el circuito que se ve)
	public AmbienceChoice Ambience => _conditions.Choice;

	// La fila CONDITIONS está seleccionada: A/D y ←/→ cambian su valor en vez del circuito
	public bool ConditionsSelected => Menu.Confirm() == ConditionsId;

	// circuitPaths: los del catálogo, en orden; currentPath: el recordado (GameSession), o null; ambience: la opción
	// guardada del modo; circuitAmbiences: las ambientaciones permitidas de cada circuito, en el orden de circuitPaths
	// (null, o una entrada null o vacía = las 5)
	public CircuitSelectLogic(GameMode mode, IReadOnlyList<string> circuitPaths, string currentPath,
		AmbienceChoice ambience = AmbienceCatalog.DefaultChoice, IReadOnlyList<IReadOnlyList<string>> circuitAmbiences = null)
	{
		if (circuitPaths == null)
			throw new ArgumentNullException(nameof(circuitPaths));
		if (circuitPaths.Count < 1)
			throw new ArgumentOutOfRangeException(nameof(circuitPaths), "Debe haber al menos 1 circuito.");

		Mode = mode;
		_paths = circuitPaths;

		for (int i = 0; i < circuitPaths.Count; i++)
		{
			if (circuitPaths[i] == currentPath)
			{
				CircuitIndex = i;
				break;
			}
		}

		_ambiences = circuitAmbiences;
		_conditions = new ConditionsSelector(ambience, AmbiencesOf(CircuitIndex));
		Menu = CreateMenu(_conditions.Choice);
		Menu.Select(1);   // SHIP SELECTION
	}

	// Las opciones de la pantalla, con CONDITIONS en su valor
	public static MenuModel CreateMenu(AmbienceChoice ambience) => new(new[]
	{
		new MenuOption(ConditionsId, CircuitSelectFormat.Conditions(ambience), true),
		new MenuOption(StartId, StartLabel, true),
		new MenuOption(BackId, "BACK", true)
	});

	// Todos los textos que pueden salir en la lista (CONDITIONS con cada valor), para medir el tamaño de letra que cabe
	public static MenuModel MeasureMenu()
	{
		var options = new List<MenuOption>();
		foreach (AmbienceChoice choice in AmbienceCatalog.Choices)
			options.Add(new MenuOption(ConditionsId, CircuitSelectFormat.Conditions(choice), true));
		options.Add(new MenuOption(StartId, StartLabel, true));
		options.Add(new MenuOption(BackId, "BACK", true));
		return new MenuModel(options);
	}

	public void NextCircuit() => MoveCircuit(1);

	public void PreviousCircuit() => MoveCircuit(-1);

	public void NextAmbience()
	{
		_conditions.Next();
		UpdateConditionsLabel();
	}

	public void PreviousAmbience()
	{
		_conditions.Previous();
		UpdateConditionsLabel();
	}

	// ESC
	public CircuitSelectAction Back() => CircuitSelectAction.BackToMenu;

	// Elige una opción (por su identificador)
	public CircuitSelectAction Choose(string id)
	{
		if (id == ConditionsId)
		{
			NextAmbience();
			return CircuitSelectAction.None;
		}

		return id switch
		{
			StartId => CircuitSelectAction.Start,
			BackId => CircuitSelectAction.BackToMenu,
			_ => CircuitSelectAction.None
		};
	}

	private void MoveCircuit(int step)
	{
		if (!CanChangeCircuit)
			return;

		CircuitIndex = ((CircuitIndex + step) % CircuitCount + CircuitCount) % CircuitCount;
		_conditions.SetCircuit(AmbiencesOf(CircuitIndex));
		UpdateConditionsLabel();
	}

	private IReadOnlyList<string> AmbiencesOf(int index) =>
		_ambiences != null && index < _ambiences.Count ? _ambiences[index] : null;

	private void UpdateConditionsLabel() => Menu.SetLabel(0, CircuitSelectFormat.Conditions(_conditions.Choice));
}
