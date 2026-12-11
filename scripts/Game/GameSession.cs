using Vectory.Circuit;
using Vectory.Rivals;
using Vectory.Ship;

namespace Vectory.Game;

// Lo que el menú decide antes de cargar la escena de carrera y la escena lee al arrancar:
// el modo, el circuito y el diseño de nave. Es el único sitio por el que pasan de una escena a otra; sin lógica de juego.
// Si la escena de carrera se ejecuta sola desde el editor, el modo es Race y no hay circuito
// (Track usa el de su Inspector o el de por defecto).
public static class GameSession
{
	public static GameMode Mode { get; set; } = GameMode.Race;

	// Ruta del TrackDefinition elegido (p. ej. "res://circuits/circuit_01.tres"); null = ninguno
	public static string CircuitPath { get; set; }

	// Diseño de nave en uso (ShipCatalog), elegido en SELECT SHIP. MainMenu le da la última nave guardada la primera vez
	// que se abre; la escena de carrera ejecutada sola desde el editor corre con la de por defecto.
	public static string ShipDesignId { get; set; } = ShipCatalog.Default;

	// Dificultad de los rivales (spec docs/rivales-4-personalidades.md, 6.2). La carrera la lee al montarse: cambiarla
	// vale para la siguiente. Hasta que exista SETTINGS, la cambia el panel de pruebas (F9) y no se guarda.
	public static Difficulty Difficulty { get; set; } = DifficultyRules.Default;

	// Ambientación elegida en CONDITIONS de SELECT CIRCUIT (spec docs/circuito-luz-ambiente.md, 2.4)
	public static AmbienceChoice Ambience { get; set; } = AmbienceCatalog.DefaultChoice;

	// Id de la ambientación que montó la última carrera (Track); REINTENTAR repite esa, también si salió de RANDOM.
	// null = ninguna: se borra al entrar en la carrera desde el menú (START de SELECT SHIP), y así RANDOM sortea de nuevo.
	public static string AmbienceId { get; set; }
}
