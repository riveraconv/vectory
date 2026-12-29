using System;
using Vectory.Circuit;
using Vectory.Rivals;
using Vectory.Ship;
using Vectory.Test.CircuitTest;
using Xunit;
using Xunit.Abstractions;

namespace Vectory.Test.RivalsTests;

// Movimiento en marcha de los rivales (spec docs/naves-8-movimiento.md, 5.1), con su piloto de verdad
public class RivalRideTests
{
	private const float Dt = 1f / 60f;
	private const float RadToDeg = 180f / MathF.PI;
	private readonly ITestOutputHelper _output;

	public RivalRideTests(ITestOutputHelper output) => _output = output;

	private static RivalCar Car(TrackFile file, string shipId, int pilot)
	{
		TrackFrame frame = file.Frame();
		var context = new RivalRaceContext
		{
			Frame = frame,
			TrackWidth = file.TrackWidth,
			BarrierOffset = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap),
			LapLength = frame.LapLength,
			Respawn = new RespawnSettings
			{
				BarrierOffset = BarrierGeometry.Offset(file.TrackWidth, BarrierGeometry.DefaultGap),
				StuckSpeed = RespawnSettings.DefaultStuckSpeedKmh / 3.6f,
				StuckTime = RespawnSettings.DefaultStuckTime,
				OutsideMargin = RespawnSettings.DefaultOutsideMargin
			},
			CheckpointIndices = CenterlineBuilder.CheckpointIndices(frame.Plan, file.CheckpointCount)
		};
		var cache = new PilotCache(frame, file.TrackWidth, context.Physics, Vectory.Autopilot.AutopilotSettings.Default);
		var entry = new RivalEntry("rival_1", 1, 2, shipId, 0,
			HullPaints.ChoiceAt(HullPaints.StyleOf(shipId) ?? throw new InvalidOperationException(shipId), 0), PilotCatalog.All[pilot], 0.02f, 7);
		return new RivalCar(entry, ShipDefinitions.Find(shipId), cache, context);
	}

	// 75 s con su piloto
	[Theory]
	[InlineData("circuit_01", ShipCatalog.Ship01)]
	[InlineData("circuit_01", ShipCatalog.Ship02)]
	[InlineData("circuit_01", ShipCatalog.Ship03)]
	[InlineData("test_hills", ShipCatalog.Ship01)]
	public void Rival_LeansWithoutFalseWhips(string circuit, string shipId)
	{
		RivalCar car = Car(TrackFile.Load(circuit), shipId, 4);
		ShipVisualProfile visual = car.Ship.Visual;
		var ride = new RideMotion(visual.Ride, visual.RideExtremes, 1);
		float lowest = float.MaxValue, highest = 0f, jump = 0f, last = 0f;
		for (int i = 0; i < 60 * 75; i++)
		{
			car.Step(true);
			float order = RideInput.OrderOf(car.LastInput);
			ride.Update(RideInput.From(car.Physics, order, car.Ship.Technical.MaxSpeed, car.Position.Y, visual.CollisionHalfWidth, 2f, 14f),
				RideSettings.Default, Dt);
			highest = MathF.Max(highest, MathF.Abs(ride.Pose.Roll) * RadToDeg);
			jump = MathF.Max(jump, MathF.Abs(ride.Pose.Roll - last) * RadToDeg);
			last = ride.Pose.Roll;
			RidePose p = ride.Pose;
			lowest = MathF.Min(lowest, RideInput.HeightOver(car.Physics, car.Position.Y) + p.Rise
				+ HullClearance.LowestPoint(visual.RideExtremes, p.Roll, p.Pitch));
		}
		_output.WriteLine($"{circuit} {shipId}: whips {ride.Whips}, roll {highest:0.0}, step {jump:0.00}, lowest {lowest:0.00}");
		Assert.Equal(0, car.Respawns);
		Assert.InRange(highest, 12f, 37.7f);
		Assert.InRange(jump, 0f, 4f);
		Assert.True(lowest >= 0.35f);
		// Su piloto corrige a izquierda y derecha muchas veces por vuelta: eso no es cambiar de lado
		Assert.InRange(ride.Whips, 0, 8);
	}

	// Lo que entra en el movimiento sale de la física: parada, sin pista, y en los saltos de un circuito con crestas
	[Fact]
	public void Input_StandingStill_AndWithoutATrack()
	{
		RivalCar car = Car(TrackFile.Load("circuit_01"), ShipCatalog.Ship01, 4);
		car.Step(false);
		RideInput parked = RideInput.From(car.Physics, 0f, 110f, car.Position.Y, 2.6f, 2f, 14f);
		Assert.Equal(2f, parked.Height, 2);
		Assert.Equal((0f, 0f, 0f, 0f), (parked.Speed, parked.Acceleration, parked.LandingSpeed, parked.SurfaceAcceleration));
		Assert.False(parked.Airborne || parked.Boosting || parked.Drifting);

		RideInput lost = RideInput.From(new ShipPhysics(), 1f, 110f, 50f, 2.6f, 2f, 14f);
		Assert.Equal((2f, 1f), (lost.Height, lost.Order));
		Assert.True(lost.WallGap >= 100f);
	}

	[Fact]
	public void Input_EachJump_LandsOnce_AndFallsWithGravity()
	{
		RivalCar car = Car(TrackFile.Load("test_hills"), ShipCatalog.Ship02, 0);
		int jumps = 0, landings = 0;
		bool flying = false;
		for (int i = 0; i < 60 * 90; i++)
		{
			car.Step(true);
			RideInput input = RideInput.From(car.Physics, 0f, 110f, car.Position.Y, 1.6f, 2f, 14f);
			if (input.Airborne)
				Assert.Equal(-14f, input.SurfaceAcceleration);
			else
				Assert.Equal(0f, input.ClimbSpeed);
			jumps += input.Airborne && !flying ? 1 : 0;
			landings += input.LandingSpeed > 0f ? 1 : 0;
			flying = input.Airborne;
		}
		_output.WriteLine($"jumps {jumps}, landings {landings}");
		Assert.True(jumps > 0);
		Assert.InRange(landings, jumps - 1, jumps);
	}
}
