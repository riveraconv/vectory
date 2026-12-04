using System;

namespace Vectory.Audio;

// Cuánto sonido se adelanta al reproductor (AudioStreamGenerator). Godot redondea su búfer a potencia de dos: con 0,1 s a
// 44,1 kHz caben 8191 muestras (186 ms), y llenarlo entero cada frame hacía que todo lo que se disparaba (golpes,
// petardeos, aterrizajes…) sonara unos 190 ms tarde. Aquí solo se rellena hasta llevar `lead` muestras en cola; el resto del
// búfer queda de margen. Lógica pura.
public static class GeneratorLead
{
	public const float DefaultSeconds = 0.04f;

	// Trozos de `chunk` muestras que hay que empujar: hasta tener al menos `lead` en cola, sin pasar del hueco libre
	public static int Chunks(int capacity, int available, int lead, int chunk)
	{
		if (chunk <= 0)
			return 0;
		int queued = Math.Max(0, capacity - available);
		int missing = lead - queued;
		if (missing <= 0)
			return 0;
		int wanted = (missing + chunk - 1) / chunk;
		return Math.Min(wanted, available / chunk);
	}

	// Muestras de adelanto para unos segundos, al menos un trozo
	public static int Frames(float seconds, float mixRate, int chunk) =>
		Math.Max(chunk, (int)MathF.Round(Math.Max(0f, seconds) * mixRate));
}
