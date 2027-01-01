using Godot;
using Vectory.Effects;

namespace Vectory.UI;

// F1: una explosión de la pista en tu nave, para verla sin buscar una zona (spec docs/naves-10-rastro.md, 10). En seco salen por
// turno polvo, chispas y las dos. Main solo lo crea en compilaciones de depuración. Con la pausa no actúa.
public partial class BurstTrigger : Node
{
	private static readonly StringName SnDebugBurst = "debug_burst";

	public WakeView Wake { get; set; }

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (Wake == null || !@event.IsActionPressed(SnDebugBurst))
			return;
		BurstKind? kind = Wake.ForceBurst();
		GD.Print(kind != null ? $"[Wake] Burst: {kind}" : "[Wake] No burst: the ship is not moving");
		GetViewport().SetInputAsHandled();
	}
}
