using System;
using System.Collections.Generic;

namespace Vectory.Autopilot;

// Rodear a una nave parada. Detrás de una parada, seguirla es ir a 0, y parado un rival no puede girar: con varios
// juntos, tapándose los huecos unos a otros, se quedaban ahí para siempre (la recolocación, que ya no existe, lo tapaba).
// Si lleva AroundWait parado detrás de otra parada, mira la pista entera, elige el carril con más sitio por delante al que
// puede llegar y va hacia él despacio, sin pararse nunca. Termina cuando ya no tiene delante a nadie parado.
// En carrera normal nadie se para detrás de nadie, así que no actúa.
public sealed partial class ClearLine
{
	private const float AroundSpeed = 5f;        // m/s: por debajo cuenta como parada, también las que avanzan a paso de tortuga empujándose
	private const float AroundWait = 1f;         // s parado detrás antes de rodearla
	private const float AroundReach = 30f;       // m por delante que mira
	private const float AroundLaneStep = 1f;     // m entre los carriles que prueba
	private const float AroundSideCost = 0.5f;   // m de sitio por delante que vale cada metro de lado
	private const float AroundKeep = 3f;         // m de ventaja del carril que ya llevaba, para no dudar
	private const float AroundFreeSpeed = 10f;   // m/s con su carril libre
	private const float AroundMinSpeed = 4f;     // m/s como mínimo: parado no gira

	private float _stoppedTime;
	private float _aroundLane = float.NaN;   // sin ninguno

	// Una nave en trompo, que va hacia atrás o que se ha quedado parada tras un golpe (spec docs/naves-12-choques.md, 11). A la que se
	// para sin más se la sigue como siempre
	private const float StoppedSpeed = 1f;   // m/s a lo largo de la pista

	// Las esquiva sin seguirlas ni esperarlas. Con false (CRASH de F9), como antes
	public bool DodgeStopped { get; set; } = true;

	// Rodeando a una nave parada
	public bool GoingAround { get; private set; }

	private void EndAround()
	{
		_stoppedTime = 0f;
		GoingAround = false;
		_aroundLane = float.NaN;
	}

	// true si está rodeando: ya ha decidido el estado, el desplazamiento y la velocidad del paso
	private bool UpdateAround(in TrafficShip self, IReadOnlyList<TrafficShip> others, int blocker, float aimLine, float dt)
	{
		if (blocker < 0 || others[blocker].Speed > AroundSpeed)
		{
			EndAround();
			return false;
		}
		if (!GoingAround)
		{
			_stoppedTime = self.Speed < AroundSpeed ? _stoppedTime + dt : 0f;
			if (_stoppedTime < AroundWait)
				return false;
			GoingAround = true;
			_aroundLane = self.Lateral;
			EndDuel();
		}

		_aroundLane = AroundLane(self, others);
		State = _aroundLane < self.Lateral ? LineState.PassLeft : LineState.PassRight;
		float deviation = self.Lateral - aimLine;
		Offset = Math.Clamp(_aroundLane - aimLine, deviation - MaxLead, deviation + MaxLead);
		_targetOffset = Offset;
		SpeedCap = Math.Clamp(RoomAhead(self, others, self.Lateral), AroundMinSpeed, AroundFreeSpeed);
		return true;
	}

	private bool IsHelpless(in TrafficShip o) =>
		DodgeStopped && (o.Spinning || o.Speed < -StoppedSpeed || (o.Stray && o.Speed <= StoppedSpeed));

	private bool IsSpinning(in TrafficShip o) => DodgeStopped && o.Spinning;

	// Va a su lado por donde haya hueco y, si no lo hay, al carril con más sitio. Mientras la tenga delante frena según su
	// velocidad de verdad, que puede ser hacia él, pero sin pararse
	private void Dodge(in TrafficShip self, in TrafficShip b, IReadOnlyList<TrafficShip> others, float aimLine)
	{
		ClearLineSettings s = Settings;
		int side = ChooseSide(self, b, others);
		float lane;
		if (side != 0)
		{
			lane = Math.Clamp(b.Lateral + side * (self.HalfWidth + b.HalfWidth + s.PassGap), -LateralLimit, LateralLimit);
			State = side < 0 ? LineState.PassLeft : LineState.PassRight;
		}
		else
		{
			lane = _aroundLane = AroundLane(self, others);
			State = lane < self.Lateral ? LineState.PassLeft : LineState.PassRight;
		}
		_targetOffset = lane - aimLine;
		if (Overlaps(self.Lateral, self.HalfWidth, b))
			SpeedCap = MathF.Max(s.PassMinSpeed, FollowCap(self, b) + MathF.Min(0f, b.Speed));
	}

	// El carril (lateral, m) con más sitio por delante, contando lo que cuesta llegar
	private float AroundLane(in TrafficShip self, IReadOnlyList<TrafficShip> others)
	{
		float best = self.Lateral;
		float bestScore = RoomAhead(self, others, self.Lateral);
		int lanes = (int)(2f * LateralLimit / AroundLaneStep);
		for (int i = 0; i <= lanes; i++)
		{
			float lane = -LateralLimit + i * AroundLaneStep;
			if (!CanReach(self, others, lane))
				continue;
			float score = RoomAhead(self, others, lane) - AroundSideCost * MathF.Abs(lane - self.Lateral);
			if (MathF.Abs(lane - _aroundLane) < AroundLaneStep * 0.5f)
				score += AroundKeep;
			if (score > bestScore)
			{
				bestScore = score;
				best = lane;
			}
		}
		return best;
	}

	// Metros libres por delante en un carril, hasta la primera nave (como mucho AroundReach)
	private float RoomAhead(in TrafficShip self, IReadOnlyList<TrafficShip> others, float lane)
	{
		float room = AroundReach;
		for (int i = 0; i < others.Count; i++)
		{
			TrafficShip o = others[i];
			if (o.Id == self.Id || o.Passable || !Overlaps(lane, self.HalfWidth, o))
				continue;
			float ds = Relative(o.Distance - self.Distance);
			if (ds > 0f)
				room = MathF.Min(room, MathF.Max(0f, ds - self.Front - o.Back));
		}
		return room;
	}

	// Puede llegar al carril: ninguna nave a su lado queda en medio
	private bool CanReach(in TrafficShip self, IReadOnlyList<TrafficShip> others, float lane)
	{
		float side = MathF.Sign(lane - self.Lateral);
		for (int i = 0; i < others.Count; i++)
		{
			TrafficShip o = others[i];
			if (o.Id == self.Id || o.Passable)
				continue;
			float ds = Relative(o.Distance - self.Distance);
			if (ds >= self.Front + o.Back || -ds >= self.Back + o.Front)
				continue;
			if (side * (o.Lateral - self.Lateral) > 0f && side * (lane - o.Lateral) > -(self.HalfWidth + o.HalfWidth))
				return false;
		}
		return true;
	}
}
