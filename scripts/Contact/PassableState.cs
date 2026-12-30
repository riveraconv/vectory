namespace Vectory.Contact;

// Si una nave se puede atravesar (spec docs/rivales-3-contacto.md, 5): no choca con otras naves (con la barrera, sí).
// Lo es desde que termina la carrera. Lógica pura: no depende de Godot.
public sealed class PassableState
{
	// Ha cruzado la meta en la última vuelta
	public bool Finished { get; set; }
}
