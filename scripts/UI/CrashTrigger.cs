using Godot;
using Vectory.Ship;

namespace Vectory.UI;

// F3: un trompo en la nave del jugador, una vez a cada lado, para probarlo sin tener que chocar. Main solo lo crea en
// compilaciones de depuración. Con la pausa no actúa.
public partial class CrashTrigger : Node
{
	private static readonly StringName SnDebugCrashSpin = "debug_crash_spin";

	private float _side = -1f;

	public Player Player { get; set; }

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (!@event.IsActionPressed(SnDebugCrashSpin, false, true) || Player == null)
			return;
		_side = -_side;
		GD.Print(Player.ForceSpin(_side)
			? $"[Crash] Spin {(_side > 0f ? "left" : "right")}"
			: "[Crash] No spin: CRASH is off or the race is not running");
		GetViewport().SetInputAsHandled();
	}
}
