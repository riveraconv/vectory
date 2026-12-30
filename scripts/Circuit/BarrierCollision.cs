using System;
using System.Numerics;
using Vectory.Ship;

namespace Vectory.Circuit;

// Parámetros de la respuesta al impacto (velocidades en m/s; fracciones de 0 a 1)
public struct BarrierCollisionSettings
{
	public float MediumSpeed;        // velocidad perpendicular desde la que el impacto es medio
	public float StrongSpeed;        // velocidad perpendicular desde la que el impacto es fuerte
	public float GrazeStraighten;    // fracción del ángulo contra la barrera que se quita al empezar un roce
	public float GrazeEntryLoss;     // fracción de velocidad que se pierde al empezar un roce
	public float GrazeFriction;      // m/s que se pierden cada segundo mientras sigue el roce
	public float MediumRestitution;  // fracción de la velocidad perpendicular que vuelve hacia dentro (medio)
	public float StrongRestitution;  // ídem en el fuerte
	public float MediumSpeedLoss;    // fracción de velocidad que se pierde en un medio
	public float StrongSpeedLoss;    // ídem en un fuerte
	public float ImpactCooldown;     // segundos sin contar otro impacto medio o fuerte en el mismo lado
	public float TailAngle;          // rad: con el morro más hacia fuera del muro que esto, un roce es de cola y no frena
	public float ContactTolerance;   // con contorno, s sin tocar el muro hasta que el contacto se da por terminado

	// De frente (F va de 0 en FrontStart a 1 en FrontFull): los medios y fuertes se mezclan con estos valores
	public float FrontStart;         // rad del morro contra el muro desde los que un golpe empieza a ser de frente
	public float FrontFull;          // ídem desde los que lo es del todo
	public float FrontRestitution;   // rebote de frente del todo
	public float FrontMediumLoss;    // fracción de velocidad que se pierde de frente del todo, medio
	public float FrontStrongLoss;    // ídem, fuerte

	// Valores por defecto, con las velocidades ya en m/s
	public static BarrierCollisionSettings Default => new()
	{
		MediumSpeed = Vectory.Ship.ShipPhysicsDefaults.ImpactMediumSpeed / 3.6f,
		StrongSpeed = Vectory.Ship.ShipPhysicsDefaults.ImpactStrongSpeed / 3.6f,
		GrazeStraighten = Vectory.Ship.ShipPhysicsDefaults.GrazeStraighten,
		GrazeEntryLoss = Vectory.Ship.ShipPhysicsDefaults.GrazeEntryLoss,
		GrazeFriction = Vectory.Ship.ShipPhysicsDefaults.GrazeFriction / 3.6f,
		MediumRestitution = Vectory.Ship.ShipPhysicsDefaults.MediumRestitution,
		StrongRestitution = Vectory.Ship.ShipPhysicsDefaults.StrongRestitution,
		MediumSpeedLoss = Vectory.Ship.ShipPhysicsDefaults.MediumSpeedLoss,
		StrongSpeedLoss = Vectory.Ship.ShipPhysicsDefaults.StrongSpeedLoss,
		ImpactCooldown = Vectory.Ship.ShipPhysicsDefaults.ImpactCooldown,
		TailAngle = Vectory.Ship.ShipPhysicsDefaults.TailAngle * MathF.PI / 180f,
		ContactTolerance = Vectory.Ship.ShipPhysicsDefaults.ContactTolerance,
		FrontStart = Vectory.Ship.ShipPhysicsDefaults.FrontStartAngle * MathF.PI / 180f,
		FrontFull = Vectory.Ship.ShipPhysicsDefaults.FrontFullAngle * MathF.PI / 180f,
		FrontRestitution = Vectory.Ship.ShipPhysicsDefaults.FrontRestitution,
		FrontMediumLoss = Vectory.Ship.ShipPhysicsDefaults.FrontMediumLoss,
		FrontStrongLoss = Vectory.Ship.ShipPhysicsDefaults.FrontStrongLoss
	};
}

// Estado de la nave respecto al eje del circuito en el punto más cercano.
// "Along" = en el sentido de la tangente del eje; "Lateral" = hacia la derecha (positivo) o la izquierda.
public struct BarrierContactInput
{
	public float Lateral;          // desplazamiento lateral del origen de la nave (m)
	public float HalfWidth;        // semiancho de colisión de la nave (m), si no hay contorno
	public HullShape Shape;        // contorno del casco: el alcance sale de él y del rumbo (null: el semiancho fijo)
	public float BarrierOffset;    // desplazamiento lateral de la barrera (m)
	public float VelocityAlong;    // velocidad real (m/s)
	public float VelocityLateral;
	public float HeadingAlong;     // dirección hacia la que apunta la nave (vector unitario)
	public float HeadingLateral;
	public bool Crash;             // golpes que giran la nave (spec docs/naves-12-choques.md): el morro no salta. Con false, los de antes
	public float Grip;             // con Crash, el agarre lateral que le queda tras un golpe (de 0 a 1)
}

// Resultado de un paso de colisión. Sin contacto, todo vale lo mismo que la entrada.
public struct BarrierContactResult
{
	public bool Contact;
	public BarrierSide Side;
	public ImpactLevel Level;          // Graze también si un medio/fuerte cae dentro de la espera entre impactos
	public bool IsNewImpact;           // impacto medio o fuerte que cuenta (destello, sacudida, daños)
	public bool IsGrazeStart;          // primer paso de un roce (sin contacto reciente en ese lado)
	public bool IsStart;               // primer paso de un contacto, sea roce o golpe (sin contacto reciente en ese lado)
	public bool IsTail;                // la cola se apoya: aparta la nave sin quitarle velocidad ni girarla
	public Vector2 HullPoint;          // con contorno, el punto del casco que toca, en los ejes de la nave (x; f)
	public float PerpendicularSpeed;   // velocidad contra la barrera al tocarla (m/s, >= 0)
	public float Lateral;              // desplazamiento lateral corregido (justo en el límite si hay contacto)
	public float VelocityAlong;
	public float VelocityLateral;
	public float HeadingAlong;
	public float HeadingLateral;
	public float SpeedScale;           // factor para la velocidad del motor (1 = sin cambios)
	public float SpeedLoss;            // m/s que se restan además a la velocidad del motor (fricción del roce)

	// Solo con Crash
	public float Straighten;           // al empezar un roce, lo que tiene que girar el morro poco a poco (rad, positivo a la izquierda)
	public float Front;                // en un golpe, cuánto es de frente (de 0 a 1)
	public float ImpulseAlong;         // en un golpe, lo que recibe la nave con su rozamiento (m/s): solo cuenta para el giro
	public float ImpulseLateral;
}

// Colisión de la nave con las barreras (specs docs/barreras-y-colisiones.md, 3 y 4, y docs/naves-9-colision.md, 3 y 4.1).
// No usa físicas: la barrera es un límite lateral respecto al eje. Hay contacto cuando
// |desplazamiento lateral| + alcance >= desplazamiento de la barrera; el alcance es lo que sobresale el casco hacia ese
// lado con el rumbo de ese momento (sin contorno, el semiancho fijo). Entonces la nave se coloca
// justo en el límite (solo cambia la parte lateral de la posición) y se aplica el roce o el rebote.
// Como se mira la posición después de mover, una nave que en un paso pasaría de dentro a fuera
// también hace contacto: no se puede saltar la barrera.
//
// Con Crash (spec docs/naves-12-choques.md, 4) el morro no salta: los golpes dan el impulso que recibe la nave y los roces,
// lo que tiene que enderezarse poco a poco; quien lo usa lo reparte en los pasos siguientes.
//
// Guarda por lado la espera entre impactos y cuánto hace del último contacto. Con el contorno, al girar cambia lo que
// sobresale el casco y el contacto parpadea: hasta ContactTolerance sin tocar sigue siendo el mismo roce. Si no, cada
// parpadeo cobraba otra vez la pérdida de entrada (hasta 25 veces en 1,5 s apretando contra el muro).
// Lógica pura: no depende de Godot.
public sealed class BarrierCollision
{
	private readonly float[] _cooldown = new float[2];
	private readonly float[] _apart = { NoContact, NoContact };   // s desde el último contacto de cada lado
	private const float NoContact = float.MaxValue;

	// Con Crash: cuánto fue de frente el último golpe y lo que queda de su salida (s), en la que el roce endereza como antes
	private const float HeadOnExitTime = 2f;
	private float _headOn;
	private float _headOnTime;

	// Tocando ese muro, o hace menos de ContactTolerance (el contacto parpadea al girar)
	public bool Touching(BarrierSide side) => _apart[(int)side] < NoContact;

	// Olvida contactos y esperas (al colocar la nave)
	public void Reset()
	{
		Array.Clear(_cooldown);
		Array.Fill(_apart, NoContact);
		ClearHeadOn();
	}

	// Olvida que venía de un golpe de frente
	public void ClearHeadOn()
	{
		_headOn = 0f;
		_headOnTime = 0f;
	}

	public BarrierContactResult Resolve(in BarrierContactInput input, in BarrierCollisionSettings s, float dt) =>
		Resolve(input, s, default, dt);

	// crash: solo hace falta con input.Crash
	public BarrierContactResult Resolve(in BarrierContactInput input, in BarrierCollisionSettings s, in CrashSettings crash, float dt)
	{
		for (int i = 0; i < 2; i++)
			_cooldown[i] = MathF.Max(0f, _cooldown[i] - dt);
		_headOnTime = MathF.Max(0f, _headOnTime - dt);

		var result = new BarrierContactResult
		{
			Contact = false,
			Side = input.Lateral >= 0f ? BarrierSide.Right : BarrierSide.Left,
			Level = ImpactLevel.Graze,
			Lateral = input.Lateral,
			VelocityAlong = input.VelocityAlong,
			VelocityLateral = input.VelocityLateral,
			HeadingAlong = input.HeadingAlong,
			HeadingLateral = input.HeadingLateral,
			SpeedScale = 1f,
			SpeedLoss = 0f
		};

		// Sin contorno, el contacto acaba en el primer paso sin tocar
		float tolerance = input.Shape != null ? s.ContactTolerance : -1f;

		// Cada lado con su alcance; si tocara los dos, manda el que más se pasa
		float rightLimit = Limit(input, input.HeadingAlong, input.HeadingLateral, 1f, out Vector2 rightPoint);
		float leftLimit = Limit(input, input.HeadingAlong, input.HeadingLateral, -1f, out Vector2 leftPoint);
		bool right = input.Lateral - rightLimit >= -input.Lateral - leftLimit;
		float limit = right ? rightLimit : leftLimit;
		if ((right ? input.Lateral : -input.Lateral) < limit)
		{
			for (int i = 0; i < 2; i++)
				_apart[i] = _apart[i] + dt <= tolerance ? _apart[i] + dt : NoContact;
			return result;
		}

		result.Side = right ? BarrierSide.Right : BarrierSide.Left;
		result.HullPoint = right ? rightPoint : leftPoint;
		int side = (int)result.Side;
		float sign = right ? 1f : -1f;
		bool continuing = _apart[side] < NoContact;
		_apart[side] = 0f;
		_apart[1 - side] = NoContact;

		result.Contact = true;
		result.IsStart = !continuing;
		result.Lateral = sign * limit;

		// Velocidad y dirección "hacia fuera" (positivas = contra la barrera)
		float outwardSpeed = input.VelocityLateral * sign;
		float perpendicular = MathF.Max(0f, outwardSpeed);
		result.PerpendicularSpeed = perpendicular;

		ImpactLevel level = ImpactClassifier.Classify(perpendicular, s.MediumSpeed, s.StrongSpeed);
		if (level != ImpactLevel.Graze && _cooldown[side] > 0f)
			level = ImpactLevel.Graze;
		result.Level = level;

		float headingOut = Math.Clamp(input.HeadingLateral * sign, -1f, 1f);
		float angle = MathF.Asin(headingOut);   // ángulo con la barrera; positivo = apunta contra ella

		if (level == ImpactLevel.Graze)
		{
			// Sin rebote: se quita la velocidad que va contra la barrera y la nave se desliza
			if (outwardSpeed > 0f)
				result.VelocityLateral = 0f;

			// Resbalando tras un golpe, raspa: pierde velocidad dé donde dé el casco, también de cola, sin la pérdida de entrada
			// ni enderezar. Al recuperar el agarre sigue siendo el mismo contacto, así que tampoco se cobran entonces
			if (input.Crash && input.Grip < crash.LooseGrip)
			{
				result.IsGrazeStart = !continuing;
				result.SpeedLoss = crash.ScrapeLoss * dt;
				result.VelocityAlong = MoveTowardZero(result.VelocityAlong, result.SpeedLoss);
				return result;
			}

			// La cola se apoya: ni pérdidas ni enderezar
			if (input.Shape != null && angle < -s.TailAngle)
			{
				result.IsTail = true;
				result.IsGrazeStart = !continuing;
				return result;
			}

			if (!continuing)
			{
				result.IsGrazeStart = true;
				result.SpeedScale = 1f - s.GrazeEntryLoss;
				// De frente no se endereza: tras el golpe la nave rebota unos centímetros, vuelve a tocar y el morro saltaría
				float straighten = s.GrazeStraighten * (1f - Front(angle, s));
				if (angle > 0f && straighten > 0f && input.Crash)
				{
					// Saliendo de un golpe de frente, de una vez: poco a poco se despegaría del muro y perdería el apoyo que la saca
					float now = _headOnTime > 0f ? _headOn : 0f;
					result.Straighten = angle * straighten * (1f - now) * sign * (input.HeadingAlong < 0f ? -1f : 1f);
					if (now > 0f)
						Turn(ref result, input, angle * (1f - straighten * now), sign);
				}
				else if (angle > 0f && straighten > 0f)
					Turn(ref result, input, angle * (1f - straighten), sign);
			}
			else
			{
				result.SpeedLoss = s.GrazeFriction * dt;
			}

			result.VelocityAlong *= result.SpeedScale;
			result.VelocityAlong = MoveTowardZero(result.VelocityAlong, result.SpeedLoss);
			return result;
		}

		// Medio o fuerte: rebote hacia dentro, dirección girada hacia fuera de la barrera y pérdida de velocidad. Cuanto más
		// de frente, menos rebota, más velocidad pierde y menos gira: la nave se queda en el muro
		float front = Front(angle, s);
		bool strong = level == ImpactLevel.Strong;
		float restitution = strong ? s.StrongRestitution : s.MediumRestitution;
		float loss = strong ? s.StrongSpeedLoss : s.MediumSpeedLoss;
		if (input.Crash)
		{
			// De frente solo si la nave también va de frente: girando pegada al muro, un golpe de lado no la clava
			front = MathF.Min(front, Front(MathF.Atan2(perpendicular, MathF.Abs(input.VelocityAlong)), s));
			restitution *= crash.WallBounce;
			loss = strong ? crash.StrongLoss : crash.MediumLoss;
		}
		restitution += (s.FrontRestitution - restitution) * front;
		loss += ((strong ? s.FrontStrongLoss : s.FrontMediumLoss) - loss) * front;

		result.IsNewImpact = true;
		_cooldown[side] = s.ImpactCooldown;

		result.VelocityLateral = -sign * perpendicular * restitution;
		result.SpeedScale = 1f - loss;
		result.VelocityAlong *= result.SpeedScale;

		if (input.Crash)
		{
			// El morro no se toca: lo gira el golpe, con el rozamiento contra la marcha
			float impulse = perpendicular * (1f + restitution);
			result.Front = front;
			_headOn = front;
			_headOnTime = HeadOnExitTime;
			result.ImpulseLateral = -sign * impulse;
			result.ImpulseAlong = -MathF.Sign(input.VelocityAlong) * MathF.Min(crash.WallFriction * impulse, MathF.Abs(input.VelocityAlong));
			return result;
		}

		if (angle > 0f && front < 1f)
			Turn(ref result, input, -angle * 0.5f + angle * 1.5f * front, sign);

		return result;
	}

	// Cuánto de frente es un golpe con el morro a ese ángulo del muro: 0 de lado, 1 de frente del todo
	private static float Front(float angle, in BarrierCollisionSettings s)
	{
		if (angle <= s.FrontStart || s.FrontFull <= s.FrontStart)
			return 0f;
		float x = MathF.Min(1f, (angle - s.FrontStart) / (s.FrontFull - s.FrontStart));
		return x * x * (3f - 2f * x);
	}

	// Desplazamiento lateral máximo hacia un lado (sign: +1 derecha, −1 izquierda) con un rumbo, y el punto que tocaría
	private static float Limit(in BarrierContactInput input, float headingAlong, float headingLateral, float sign, out Vector2 point)
	{
		point = default;
		float reach = input.Shape != null
			? HullReach.Reach(input.Shape, headingAlong, headingLateral, sign, out point)
			: input.HalfWidth;
		return MathF.Max(0f, input.BarrierOffset - reach);
	}

	// El golpe cambia el rumbo: con el nuevo, el casco llega hasta otro sitio y la nave se coloca otra vez
	private static void Turn(ref BarrierContactResult result, in BarrierContactInput input, float angle, float sign)
	{
		SetHeading(ref result, input.HeadingAlong, angle, sign);
		result.Lateral = sign * Limit(input, result.HeadingAlong, result.HeadingLateral, sign, out _);
	}

	// Nueva dirección con un ángulo dado respecto a la barrera (positivo = contra ella),
	// conservando el sentido de avance a lo largo del eje
	private static void SetHeading(ref BarrierContactResult result, float headingAlong, float angle, float sign)
	{
		float alongSign = headingAlong < 0f ? -1f : 1f;
		result.HeadingAlong = alongSign * MathF.Cos(angle);
		result.HeadingLateral = sign * MathF.Sin(angle);
	}

	private static float MoveTowardZero(float value, float amount)
	{
		if (MathF.Abs(value) <= amount)
			return 0f;
		return value - MathF.Sign(value) * amount;
	}
}
