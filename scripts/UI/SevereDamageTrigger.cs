using System;
using Godot;

namespace Vectory.UI;

// F2: tu nave, en nivel 3 de daños, para probarlo sin tener que chocar. Mayúsculas + F2: cambia entre su casco sano y el roto.
// Main solo lo crea en compilaciones de depuración. Con la pausa no actúa.
public partial class SevereDamageTrigger : Node
{
	private static readonly StringName SnDebugSevereDamage = "debug_severe_damage";

	// Lo hace Main: false si no se puede (sin daños, carrera sin empezar o terminada, o ya en nivel 3)
	public Func<bool> Force { get; set; }
	// Lo hace Main: false si no se puede (solo en RACE)
	public Func<bool> ToggleDestroyed { get; set; }

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (!@event.IsActionPressed(SnDebugSevereDamage))
			return;
		if (@event is InputEventWithModifiers { ShiftPressed: true })
		{
			if (ToggleDestroyed != null && !ToggleDestroyed())
				GD.Print("[Race] No destroyed hull: only in RACE");
		}
		else if (Force != null && !Force())
			GD.Print("[Race] No severe damage: the race is not running or the ship is already at level 3");
		GetViewport().SetInputAsHandled();
	}
}
