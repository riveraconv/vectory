using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Autopilot;
using Vectory.Circuit;
using Vectory.Game;
using Vectory.Rivals;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;

namespace Vectory.Test.RivalsTests;

// Saltos de los rivales: la subida no los hace frenar y la protección de las crestas (CrestGuard) los frena solo si el
// vuelo acabaría donde ya tocaba frenar o girar
public class CrestJumpTests
{
	private const float Step = 1f / 60f;
	private static readonly ShipPhysicsSettings Physics = ShipPhysicsSettings.Default;

	private static TrackFrame Frame(string id, float shift = 0f)
	{
		TrackFile file = TrackFile.Load(id);
		if (shift == 0f)
			return file.Frame();
		// El mismo relieve, desplazado shift m a lo largo de la vuelta
		List<Vector3> plan = file.Centerline();
		float lap = CenterlineBuilder.CumulativeDistances(plan)[plan.Count];
		var keys = new Vector2[file.ElevationKeys.Length];
		for (int i = 0; i < keys.Length; i++)
			keys[i] = new Vector2(file.ElevationKeys[i].X + shift, file.ElevationKeys[i].Y);
		return new TrackFrame(plan, new TrackProfile(keys, lap), new TrackProfile(file.BankKeys, lap));
	}

	private static (RacingLine Line, CurveTable Table, ShipTuning Tuning) Pilot(TrackFrame frame, string id)
	{
		ShipDefinition ship = ShipDefinitions.Find(ShipCatalog.Ship02);
		RacingLine line = RacingLine.Build(frame, TrackFile.Load(id).TrackWidth, ship.Visual.CollisionHalfWidth, 1f);
		CurveTable table = CurveCalibration.Measure(ship.Technical, Physics, Step);
		return (line, table, ship.Technical);
	}

	private static RivalRaceContext Context(TrackFrame frame, TrackFile file)
	{
		float barrier = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap);
		return new RivalRaceContext
		{
			Frame = frame,
			TrackWidth = file.TrackWidth,
			BarrierOffset = barrier,
			LapLength = frame.LapLength,
			CheckpointIndices = CenterlineBuilder.CheckpointIndices(frame.Plan, file.CheckpointCount),
			Respawn = new RespawnSettings
			{
				BarrierOffset = barrier,
				StuckSpeed = RespawnSettings.DefaultStuckSpeedKmh / 3.6f,
				StuckTime = RespawnSettings.DefaultStuckTime,
				OutsideMargin = RespawnSettings.DefaultOutsideMargin
			}
		};
	}

	// Una carrera de 3 vueltas de un rival solo: saltos (despegues con aterrizaje de 1 m/s o más), roces y recolocaciones
	private static (int Jumps, int Contacts, int Respawns, bool Finished) Race(TrackFrame frame, string id, string shipId, int pilot)
	{
		TrackFile file = TrackFile.Load(id);
		var cache = new PilotCache(frame, file.TrackWidth, Physics, AutopilotSettings.Default);
		var entry = new RivalEntry("r", pilot + 1, 1, shipId, 0, HullPaints.ChoiceAt(HullStyle.Racing, 0), PilotCatalog.All[pilot]);
		var car = new RivalCar(entry, ShipDefinitions.Find(shipId), cache, Context(frame, file));
		int jumps = 0, steps = 0;
		while (car.Tracker.State != RaceState.Finished && steps++ < 60 * 240)
		{
			car.Step(true);
			if (car.Physics.Vertical.Landed && car.Physics.Vertical.LandingSpeed >= 1f)
				jumps++;
		}
		return (jumps, car.Contacts, car.Respawns, car.Tracker.State == RaceState.Finished);
	}

	[Theory]
	[InlineData("test_oval")]
	[InlineData("circuit_01")]
	public void On_a_flat_track_the_crest_guard_does_nothing(string id)
	{
		TrackFrame frame = TrackFile.Load(id).Frame();
		(RacingLine line, CurveTable table, ShipTuning tuning) = Pilot(frame, id);
		SpeedProfile profile = SpeedProfile.Build(line, frame, tuning, table, Physics, 0.97f);
		float[] copy = (float[])profile.Target.Clone();
		Assert.Equal(0, CrestGuard.Apply(line, frame, copy, table, Physics, 0.97f, profile.Braking));
		Assert.Equal(profile.Target, copy);
	}

	[Fact]
	public void The_climb_to_the_crest_does_not_lower_the_target()
	{
		// TEST HILLS: recta del metro 771, con subida de 8° del 860 al 990. Antes el perfil pedía en la subida la punta × 0,76
		// y frenaban antes de llegar; ahora, desde la curva hasta la cresta, el objetivo solo sube (sin frenada)
		TrackFrame frame = Frame("test_hills");
		(RacingLine line, CurveTable table, ShipTuning tuning) = Pilot(frame, "test_hills");
		SpeedProfile profile = SpeedProfile.Build(line, frame, tuning, table, Physics, 0.97f);
		Assert.True(frame.At(900f).Slope > 0.1f);
		for (float d = 780f; d < 990f; d += 4f)
		{
			float now = profile.Target[line.IndexAt(d)], next = profile.Target[line.Wrap(line.IndexAt(d) + 1)];
			Assert.True(next >= now - 1e-3f, $"{d} m: {now * 3.6f:F1} → {next * 3.6f:F1} km/h");
		}
		Assert.True(profile.Target[line.IndexAt(985f)] > tuning.MaxSpeed * 0.9f);
	}

	[Fact]
	public void In_test_hills_every_rival_jumps_the_crest_without_touching_the_barrier()
	{
		TrackFrame frame = Frame("test_hills");
		foreach (string ship in new[] { ShipCatalog.Ship01, ShipCatalog.Ship02, ShipCatalog.Ship03 })
		{
			for (int p = 0; p < PilotCatalog.All.Count; p += 6)
			{
				(int jumps, int contacts, int respawns, bool finished) = Race(frame, "test_hills", ship, p);
				Assert.True(finished, $"{ship} {p}");
				Assert.Equal(3, jumps);
				Assert.Equal(0, contacts);
				Assert.Equal(0, respawns);
			}
		}
	}

	[Fact]
	public void With_the_crest_right_before_a_curve_the_guard_slows_the_rival_and_it_does_not_hit_the_barrier()
	{
		// El relieve de TEST HILLS 300 m más adelante: el salto acabaría dentro de la curva del metro 1371
		TrackFrame frame = Frame("test_hills", 300f);
		(RacingLine line, CurveTable table, ShipTuning tuning) = Pilot(frame, "test_hills");
		SpeedProfile profile = SpeedProfile.Build(line, frame, tuning, table, Physics, 0.97f);

		// Sin la protección, el perfil de la cresta (subida sin frenar) iría más rápido
		TrackFrame original = Frame("test_hills");
		SpeedProfile free = SpeedProfile.Build(line, original, tuning, table, Physics, 0.97f);
		float crest = 996f + 300f;
		Assert.True(profile.Target[line.IndexAt(crest - 70f)] < free.Target[line.IndexAt(crest - 370f)] - 5f);

		foreach (string ship in new[] { ShipCatalog.Ship01, ShipCatalog.Ship02, ShipCatalog.Ship03 })
		{
			(_, int contacts, int respawns, bool finished) = Race(frame, "test_hills", ship, 0);
			Assert.True(finished, ship);
			Assert.Equal(0, contacts);
			Assert.Equal(0, respawns);
		}
	}
}
