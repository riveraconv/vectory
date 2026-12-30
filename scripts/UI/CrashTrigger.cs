using Godot;
using Vectory.Ship;

namespace Vectory.UI;

// F3: un trompo en la nave del jugador, una vez a cada lado, para probarlo sin tener que chocar; Mayúsculas + F3, un siniestro.
// Main solo lo crea en compilaciones de depuración. Con la pausa no actúa.
public partial class CrashTrigger : Node
{
	private static readonly StringName SnDebugCrashSpin = "debug_crash_spin";

	private float _side = -1f;

	public Player Player { get; set; }

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (Player == null || !@event.IsActionPressed(SnDebugCrashSpin))
			return;
		bool wreck = @event is InputEventWithModifiers { ShiftPressed: true };
		_side = -_side;
		string what = wreck ? "Wreck" : "Spin";
		GD.Print(Player.ForceSpin(_side, wreck)
			? $"[Crash] {what} {(_side > 0f ? "left" : "right")}"
			: $"[Crash] No {what.ToLowerInvariant()}: CRASH is off or the race is not running");
		GetViewport().SetInputAsHandled();
	}
}
