namespace Vectory.Ship;

// Qué vueltas y qué carrera no valen para récord ni fantasma por el bloque GLOBAL del panel (spec
// docs/circuito-amber-1-trazado.md, 4): basta con que haya estado fuera de TODAY en algún momento, aunque luego vuelva.
// Se crea al montar la carrera, así que la salida y el tramo antes de la meta cuentan para la primera vuelta. No hace
// falta mirarlo cada paso: una vuelta vale si empezó en TODAY y no ha habido ningún cambio. Lógica pura.
public sealed class GlobalTuningMark
{
	private readonly GlobalTuning _global;
	private readonly int _raceChanges;
	private readonly bool _raceFromToday;
	private int _lapChanges;
	private bool _lapFromToday;
	private bool _carried;   // la vuelta empezó con la ventaja de una anterior tocada por GLOBAL

	public GlobalTuningMark(GlobalTuning global)
	{
		_global = global;
		_raceChanges = _lapChanges = global.Changes;
		_raceFromToday = _lapFromToday = global.IsToday;
	}

	// La vuelta en curso no vale
	public bool LapMarked => _carried || LapTouched;

	private bool LapTouched => !_lapFromToday || _global.Changes != _lapChanges;

	// La carrera no vale
	public bool RaceMarked => !_raceFromToday || _global.Changes != _raceChanges;

	// Vuelta completada: devuelve si no vale y empieza a mirar la siguiente. advantage: cruza la meta por encima de la
	// punta de hoy o con un boost en marcha; si en la vuelta se ha tocado GLOBAL, la siguiente saldría con ventaja y
	// tampoco vale. Solo esa: no pasa de una a otra.
	public bool CloseLap(bool advantage)
	{
		bool marked = LapMarked;
		_carried = LapTouched && advantage;
		_lapChanges = _global.Changes;
		_lapFromToday = _global.IsToday;
		return marked;
	}
}
