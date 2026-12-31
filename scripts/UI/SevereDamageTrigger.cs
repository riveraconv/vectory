using System;
using Godot;

namespace Vectory.UI;

// F2: tu nave, en nivel 3 de daños, para probarlo sin tener que chocar. Mayúsculas + F2: la destruye, esté o no en nivel 3.
// Ctrl + F2: destruye al rival en carrera más cercano.
// Main solo lo crea en compilaciones de depuración. Con la pausa no actúa.
public partial class SevereDamageTrigger : Node
{
	private static readonly StringName SnDebugSevereDamage = "debug_severe_damage";

	// Lo hace Main: false si no se puede (sin daños, carrera sin empezar o terminada, o ya en nivel 3)
	public Func<bool> Force { get; set; }
	// Lo hace Main: false si no se puede (solo en RACE, con la carrera en marcha)
	public Func<bool> ForceDestruction { get; set; }
	// Lo hace Main: false si no se puede (sin rivales, o ninguno en carrera)
	public Func<bool> ForceRivalDestruction { get; set; }

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (!@event.IsActionPressed(SnDebugSevereDamage))
			return;
		if (@event is InputEventWithModifiers { CtrlPressed: true })
		{
			if (ForceRivalDestruction != null && !ForceRivalDestruction())
				GD.Print("[Race] No rival can be destroyed: none of them is racing");
		}
		else if (@event is InputEventWithModifiers { ShiftPressed: true })
		{
			if (ForceDestruction != null && !ForceDestruction())
				GD.Print("[Race] The ship cannot be destroyed: the race is not running or it is already destroyed");
		}
		else if (Force != null && !Force())
			GD.Print("[Race] No severe damage: the race is not running or the ship is already at level 3");
		GetViewport().SetInputAsHandled();
	}
}
