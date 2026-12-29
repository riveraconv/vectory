using System;
using System.Numerics;

namespace Vectory.Ship;

// Una onda del balanceo: amplitud (metros o grados), frecuencia en Hz y fase en radianes. Tremor: tiembla a ratos (× q,
// que va de 0,2 a 1 muy despacio)
public readonly record struct IdleWave(float Amplitude, float Frequency, float Phase = 0f, bool Tremor = false);

// Ondas de cada eje: la subida y el lateral en metros; el ladeo, el cabeceo y la guiñada en grados
public sealed record IdleSway
{
	public IdleWave[] Rise { get; init; } = Array.Empty<IdleWave>();
	public IdleWave[] Lateral { get; init; } = Array.Empty<IdleWave>();
	public IdleWave[] Roll { get; init; } = Array.Empty<IdleWave>();
	public IdleWave[] Pitch { get; init; } = Array.Empty<IdleWave>();
	public IdleWave[] Yaw { get; init; } = Array.Empty<IdleWave>();

	public IdleSway Scaled(float factor) => new()
	{
		Rise = Scaled(Rise, factor),
		Lateral = Scaled(Lateral, factor),
		Roll = Scaled(Roll, factor),
		Pitch = Scaled(Pitch, factor),
		Yaw = Scaled(Yaw, factor)
	};

	private static IdleWave[] Scaled(IdleWave[] waves, float factor) =>
		Array.ConvertAll(waves, w => w with { Amplitude = w.Amplitude * factor });

	// Nerviosa (spec 4.2)
	public static readonly IdleSway Nervous = new()
	{
		Rise = new IdleWave[] { new(0.05f, 0.86f), new(0.02f, 1.93f, 1f), new(0.006f, 6.7f, 0f, true) },
		Lateral = new IdleWave[] { new(0.02f, 0.61f, 2.6f) },
		Roll = new IdleWave[] { new(1.25f, 0.61f, 2f), new(0.5f, 1.47f), new(0.12f, 7.9f, 0f, true) },
		Pitch = new IdleWave[] { new(0.65f, 0.86f, 1.2f), new(0.3f, 1.71f, 3f) },
		Yaw = new IdleWave[] { new(0.35f, 0.37f, 1f) }
	};

	// Casi quieta: lo demás lo ponen sus correcciones (spec 4.3)
	public static readonly IdleSway Still = new()
	{
		Rise = new IdleWave[] { new(0.014f, 0.31f) },
		Pitch = new IdleWave[] { new(0.18f, 0.23f, 1f) }
	};

	// Pesada: la subida y el cabeceo grandes los pone su ciclo de hundirse (spec 4.4)
	public static readonly IdleSway Heavy = new()
	{
		Rise = new IdleWave[] { new(0.006f, 2.3f) },
		Roll = new IdleWave[] { new(1.5f, 0.17f), new(0.25f, 0.9f) },
		Yaw = new IdleWave[] { new(0.3f, 0.11f) }
	};
}

// Cuándo suelta vapor cada boca, además del de fondo
public enum VaporStyle
{
	Puffs,        // soplos sueltos, cada boca a lo suyo
	Correction,   // con cada corrección, las del lado hacia el que se iba
	Lift          // con cada empujón, todas
}

// Colores de la llama de sustentación, como los da la maqueta: fuera y núcleo
public readonly record struct IdleFlameColors(Vector3 Out, Vector3 Core);

// Ficha del idle de una nave (spec docs/naves-7-idle.md, 3): lo único que hay que escribir para una nave nueva. Los
// valores por defecto son los de una nave sin ficha. Las bocas no van aquí: salen de la lista lift de su manifiesto.
public sealed record IdleProfile
{
	// Las de una nave nueva, respecto a las de VECTOR
	private const float DefaultSwayFactor = 0.6f;

	public IdleSway Sway { get; init; } = IdleSway.Nervous.Scaled(DefaultSwayFactor);
	// Se va poco a poco a un lado y se corrige de golpe (spec 4.3)
	public bool Corrections { get; init; }
	// Se hunde despacio y la levantan (spec 4.4)
	public bool SinkCycle { get; init; }

	// Cuánto cambia la carga de una boca por metro que baja o sube (spec 4.5)
	public float LoadGain { get; init; } = 8f;
	public VaporStyle VaporStyle { get; init; } = VaporStyle.Puffs;
	public float VaporSize { get; init; } = 1f;
	// Bocanadas por segundo de cada boca, de fondo y en un soplo, y velocidad del soplo (m/s) (spec 5.4)
	public float VaporRate { get; init; } = 6f;
	public float PuffRate { get; init; } = 170f;
	public float PuffSpeed { get; init; } = 9f;

	// null: los de sus toberas
	public IdleFlameColors? Flame { get; init; }
	// Nota del zumbido de flotar
	public float HumHz { get; init; } = 98f;

	public IdleFlameColors FlameWith(in ThrusterColors nozzles) => Flame ?? new IdleFlameColors(nozzles.Out, nozzles.Core);

	public static readonly IdleProfile Default = new();
}
