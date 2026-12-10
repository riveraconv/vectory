using Godot;

namespace Vectory.Circuit;

// Lienzo de una pantalla del kit (KitScreens): dibuja con Paint dentro de su SubViewport y le pide un solo fotograma
// cada vez que cambia lo que enseña
public partial class KitScreenCanvas : Node2D
{
	public SubViewport Viewport;
	public System.Action<KitScreenCanvas> Paint;

	public override void _Draw() => Paint?.Invoke(this);

	public void Redraw()
	{
		QueueRedraw();
		Viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
	}
}
