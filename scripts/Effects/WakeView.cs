using System;
using Godot;
using Vectory.Audio;
using Vectory.Circuit;
using Vectory.Core;
using Vectory.Rivals;
using Vectory.Settings;
using Vectory.Ship;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace Vectory.Effects;

// El rastro en pista de todas las naves (spec docs/naves-10-rastro.md), hijo de Main: marcas, nube y gotas o granos, cada
// capa en un solo MultiMesh. En cada paso de física, con las naves ya movidas, le pasa sus datos a WakeEmitter, que tiene las
// reglas; las partículas se escriben una vez y el shader las mueve, así que solo se suben búferes cuando nace algo. Siempre
// está puesto, para que sus shaders se compilen al cargar. Con la pausa no avanza.
public partial class WakeView : Node3D
{
	private const int StepPriority = 10;   // después de tu nave (0) y de Main (1), que mueve los rivales
	// Marcas encima de la sombra de contacto y de las quemaduras; nube y gotas, debajo del vapor y encima de lo demás
	private const float MarkSorting = -147000f, CloudSorting = 140000f, DropSorting = 141000f;
	private const float CockpitNearFade = 0.4f;

	private static readonly StringName SnNow = "now";
	private static readonly StringName SnWater = "water";
	private static readonly StringName SnTint = "tint";
	private static readonly StringName SnPuff = "puff";
	private static readonly StringName SnNearFade = "near_fade";
	private static readonly StringName SnCameraVelocity = "camera_velocity";
	private static readonly StringName SnSkyLight = "sky_light";
	private static readonly StringName SnGroundLight = "ground_light";
	private static readonly StringName SnSunLight = "sun_light";
	private static readonly StringName SnSunDirection = "sun_direction";
	private static readonly StringName SnBarrierBlue = "barrier_blue";
	private static readonly StringName SnBarrierOrange = "barrier_orange";
	private static readonly StringName SnPostLight = "post_light";
	private static readonly StringName[] SnFlameAt = { "flame_at_a", "flame_at_b" };
	private static readonly StringName[] SnFlameColor = { "flame_color_a", "flame_color_b" };
	private static readonly StringName SnSparkAt = "spark_at";
	private static readonly StringName SnSparkColor = "spark_color";
	private static readonly StringName SnScratchWhite = "scratch_white";
	private static readonly StringName SnScratchOrange = "scratch_orange";
	private static readonly StringName SnScratchRed = "scratch_red";
	private const float FlashEnergy = 62f, FlashEnergyDay = 0.8f, FlashRange = 26f, FlashAttenuation = 1.7f;
	private const float FlashOnCloud = 7f;   // de la luz de las chispas, lo que alumbra la nube

	private static readonly Aabb Everywhere = new(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f));

	private Track _track;
	private Player _player;
	private RivalField _rivals;
	private WakeEmitter _emitter;
	private WakeLighting _light;
	private BurstEmitter _bursts;
	private SparkField _sparks;
	private OmniLight3D _flash;
	private float _flashShown = -1f;
	private WakeShip _mine;          // tu nave en el último paso, para la explosión forzada
	private int _forced = -1;
	private readonly BurstSoundLimit _heard = new();
	private WakePostMap _posts;
	private readonly MultiMesh[] _multis = new MultiMesh[3];
	private readonly WakePool[] _pools = new WakePool[3];
	private readonly ShaderMaterial[] _materials = new ShaderMaterial[3];
	private readonly Projection[] _flameAt = new Projection[WakeShaders.MaxShips / 4];      // 4 naves en cada una, por columnas
	private readonly Projection[] _flameColor = new Projection[WakeShaders.MaxShips / 4];
	private readonly float[] _throttle = new float[WakeShaders.MaxShips];
	private int _ships;
	private float _sunShown = -1f;
	private float _nearShown = -1f;
	private double _step;

	// Las reglas y lo que hay vivo, para las pruebas
	public WakeEmitter Emitter => _emitter;
	public BurstEmitter Bursts => _bursts;

	public void Setup(Track track, Player player, RivalField rivals, Texture2D puff, SparkField sparks)
	{
		_track = track;
		_player = player;
		_rivals = rivals;
		_sparks = sparks;
		ProcessPhysicsPriority = StepPriority;
		ProcessPriority = 1;   // después de las naves y de las cámaras

		TrackAmbience ambience = track.Ambience;
		WakeSurface surface = WakeSurface.For(track.FloorStyle, ambience?.Wet ?? false);
		_ships = Math.Min(WakeShaders.MaxShips, 1 + (rivals?.Ships.Count ?? 0));
		_emitter = new WakeEmitter(_ships, System.Environment.TickCount, surface, track.Frame, track.VisualSurface, track.BarrierOffset,
			player.BuildWakeSettings());
		BurstSettings burst = player.BuildBurstSettings();
		int seed = System.Environment.TickCount;
		_bursts = new BurstEmitter(_emitter, new BurstZones(track.LapLength, seed * 31 + 13, track.CrestWarnings, burst), _ships, seed + 1, burst);
		_light = WakeLighting.For(ambience, surface);
		_flash = new OmniLight3D
		{
			Name = "BurstLight",
			Layers = RaceWeather.Layer,
			LightCullMask = TrackKitBuilder.KitLayers | ShipHull3D.HullLayer | ShipHull3D.RivalLayer,
			LightColor = Palette.BurstSpark,
			LightEnergy = 0f,
			OmniRange = FlashRange,
			OmniAttenuation = FlashAttenuation,
			ShadowEnabled = false
		};
		AddChild(_flash);
		_posts = new WakePostMap(track.LightPostPool?.Points, track.LapLength);

		Color tint = surface.Water ? Palette.WakeWater : (ambience?.DustTrailColor ?? Palette.WakeDust).SrgbToLinear();
		AddLayer(0, "Marks", _emitter.Marks, WakeShaders.Mark, MarkSorting, tint, surface);
		AddLayer(1, "Clouds", _emitter.Clouds, WakeShaders.Cloud, CloudSorting, tint, surface);
		AddLayer(2, "Drops", _emitter.Drops, WakeShaders.Drop, DropSorting, tint, surface);
		_materials[1].SetShaderParameter(SnPuff, puff);
		for (int i = 0; i < _throttle.Length; i++)
			_throttle[i] = 0.4f;
		ApplyLight();
	}

	private void AddLayer(int index, string name, WakePool pool, string code, float sorting, Color tint, WakeSurface surface)
	{
		var multi = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			UseCustomData = true,
			Mesh = new QuadMesh { Size = Vector2.One },
			InstanceCount = pool.Capacity,
			CustomAabb = Everywhere
		};
		var material = new ShaderMaterial { Shader = new Shader { Code = code } };
		material.SetShaderParameter(SnWater, surface.Water);
		material.SetShaderParameter(SnTint, V(tint));
		material.SetShaderParameter(SnSparkColor, V(Palette.BurstSpark.SrgbToLinear()));
		material.SetShaderParameter(SnScratchWhite, V(Palette.BurstScratchWhite));
		material.SetShaderParameter(SnScratchOrange, V(Palette.BurstScratchOrange));
		material.SetShaderParameter(SnScratchRed, V(Palette.BurstScratchRed));
		material.SetShaderParameter(SnSunDirection, G(_light.SunDirection));
		material.SetShaderParameter(SnBarrierBlue, G(_light.BarrierBlue));
		material.SetShaderParameter(SnBarrierOrange, G(_light.BarrierOrange));
		_multis[index] = multi;
		_pools[index] = pool;
		_materials[index] = material;
		AddChild(new MultiMeshInstance3D
		{
			Name = name,
			Multimesh = multi,
			MaterialOverride = material,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Layers = RaceWeather.Layer,   // no lo ven las sondas de reflejo
			CustomAabb = Everywhere,
			SortingOffset = sorting
		});
		Upload(index);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_emitter == null)
			return;
		float dt = (float)delta;
		_step = delta;
		_emitter.Begin(dt);
		_bursts.Begin(dt);
		_heard.Step(dt);
		Physics(0, _player.Physics, _player.GlobalPosition.Y, _player.ContactHull?.HalfWidth ?? _player.CollisionHalfWidth, !_player.Destroyed, 0f, dt);
		for (int i = 1; i < _ships; i++)
		{
			RivalShip ship = _rivals.Ships[i - 1];
			RivalCar car = ship.Car;
			Physics(i, car.Physics, car.Position.Y, car.ContactHull?.HalfWidth ?? car.Ship.Visual.CollisionHalfWidth, !car.Destroyed, ship.CameraDistance, dt);
		}
	}

	private void Physics(int index, ShipPhysics physics, float y, float halfWidth, bool racing, float distance, float dt)
	{
		if (!racing || !physics.HasSurface)
		{
			_emitter.Forget(index);
			_bursts.Forget(index);
			WakeSound(index, 0f);
			return;
		}
		FramePoint frame = physics.Surface.Frame;
		float post = _light.UsesPosts ? _posts.At(frame.Distance) : 0f;
		float near = index == 0 ? 1f : _emitter.Settings.DistanceFactor(distance);
		var ship = new WakeShip
		{
			Frame = frame,
			Lateral = physics.Surface.Lateral,
			Forward = physics.Dynamics.Forward,
			Velocity = physics.Dynamics.Velocity,
			Altitude = RideInput.HeightOver(physics, y) - Track.ShipHover,
			HalfWidth = halfWidth,
			Boosting = physics.Boost.IsImpulseActive,
			Drifting = physics.Dynamics.Drifting,
			Amount = WakeSettings.Quality(ActiveSettings.Particles) * near,
			BurstAmount = ActiveSettings.Particles * near,
			Cockpit = index == 0 && _player.View == CameraView.Cockpit,
			Rank = index == 0 ? 0 : Rank(index),
			LightLeft = WakeLight.Pack(_track.CurveOrange.Factor(frame.Distance, KitSide.Left), post),
			LightRight = WakeLight.Pack(_track.CurveOrange.Factor(frame.Distance, KitSide.Right), post)
		};
		// Tu nave recolocada (PlaceAt): fuera todo lo que había en el aire
		if (!_emitter.Step(index, ship, dt) && index == 0)
			_emitter.Clear();
		if (index == 0)
			_mine = ship;
		if (physics.Vertical.Landed)
			_bursts.Land(index, ship, LandingImpact.Level(physics.Vertical.LandingSpeed, _player.LandingThresholds));
		bool touched = _bursts.Step(index, ship, dt, _sparks, out BurstTouch touch);
		WakeSound(index, near > 0f ? _emitter.IntensityOf(index) : 0f);
		if (_bursts.TryTakeSound(index, out BurstKind kind, out float k))
			BurstSound(index, kind, k, distance);
		if (!touched)
			return;
		if (index == 0)
			_player.TouchGround(touch);
		else
			_rivals.Ships[index - 1].TouchGround(touch);
	}

	private void WakeSound(int index, float intensity)
	{
		WakeSurface surface = _emitter.Surface;
		if (index == 0)
			_player.WakeSound(intensity, surface.Water, surface.Wet);
		else
			_rivals.Ships[index - 1].WakeSound(intensity, surface.Water, surface.Wet);
	}

	// Con las dos, las chispas enteras y el polvo con la mitad de fuerza (8.2)
	private void BurstSound(int index, BurstKind kind, float k, float distance)
	{
		bool sparks = kind is BurstKind.Sparks or BurstKind.DustAndSparks;
		BurstSoundKind main = sparks ? BurstSoundKind.Sparks : kind == BurstKind.Water ? BurstSoundKind.Water : BurstSoundKind.Dust;
		bool dust = kind == BurstKind.DustAndSparks;
		if (index == 0)
		{
			_player.BurstSound(main, k);
			if (dust)
				_player.BurstSound(BurstSoundKind.Dust, 0.5f * k);
			return;
		}
		if (!_heard.TryStart(index, distance, BurstVoice.LongestSeconds(dust ? BurstSoundKind.Dust : main), out int cut))
			return;
		if (cut > 0)
			_rivals.Ships[cut - 1].CutBurstSound();
		RivalShip ship = _rivals.Ships[index - 1];
		ship.BurstSound(main, k);
		if (dust)
			ship.BurstSound(BurstSoundKind.Dust, 0.5f * k);
	}

	// Depuración (F1): una explosión en tu nave. En seco, polvo, chispas y las dos, por turno
	public BurstKind? ForceBurst()
	{
		if (_emitter == null || _player.Destroyed || !_emitter.TryBody(0, out _) || _mine.Velocity.Length() < 8f)
			return null;
		_forced = (_forced + 1) % 3;
		BurstKind kind = _emitter.Surface.Water ? BurstKind.Water : BurstKind.Dust + _forced;
		if (_bursts.Burst(0, _mine, kind, out BurstTouch touch))
			_player.TouchGround(touch);
		return kind;
	}

	// Puesto de un rival por su distancia a la cámara: 1, el más cercano
	private int Rank(int index)
	{
		float mine = _rivals.Ships[index - 1].CameraDistance;
		int rank = 1;
		for (int i = 0; i < _ships - 1; i++)
			if (_rivals.Ships[i].CameraDistance < mine)
				rank++;
		return rank;
	}

	public override void _Process(double delta)
	{
		if (_emitter == null)
			return;
		for (int i = 0; i < _pools.Length; i++)
			if (_pools[i].Dirty)
				Upload(i);
		// Las naves se ven donde las dejó el último paso; las partículas siguen entre paso y paso
		float now = _emitter.Now + (float)(Engine.GetPhysicsInterpolationFraction() * _step);
		Flames((float)delta);
		Flash();
		for (int i = 0; i < _materials.Length; i++)
		{
			_materials[i].SetShaderParameter(SnNow, now);
			for (int k = 0; k < _flameAt.Length; k++)
			{
				_materials[i].SetShaderParameter(SnFlameAt[k], _flameAt[k]);
				_materials[i].SetShaderParameter(SnFlameColor[k], _flameColor[k]);
			}
		}
		float near = _player.View == CameraView.Cockpit ? CockpitNearFade : 1f;
		if (near != _nearShown)
		{
			_nearShown = near;
			_materials[1].SetShaderParameter(SnNearFade, near);
		}
		// Las cámaras van con tu nave: su velocidad, sin los saltos de medir la cámara entre dos frames
		NVector2 v = _player.PlanVelocity;
		_materials[2].SetShaderParameter(SnCameraVelocity, new Vector3(v.X, _player.VerticalSpeed, v.Y));
		ApplyLight();
	}

	// La luz de las chispas, siempre puesta y a 0 cuando no hay
	private void Flash()
	{
		float strength = _bursts.Flash;
		if (strength == _flashShown)
			return;
		_flashShown = strength;
		NVector3 at = _bursts.FlashAt;
		_flash.LightEnergy = strength * FlashEnergy * (_light.UsesPosts ? 1f : FlashEnergyDay);
		_flash.GlobalPosition = G(at);
		for (int i = 0; i < _materials.Length; i++)
			_materials[i].SetShaderParameter(SnSparkAt, new Vector4(at.X, at.Y, at.Z, strength * FlashOnCloud));
	}

	private void Upload(int index)
	{
		RenderingServer.MultimeshSetBuffer(_multis[index].GetRid(), new ReadOnlySpan<float>(_pools[index].Buffer));
		_pools[index].Dirty = false;
	}

	// La luz de las toberas de cada nave sobre su rastro
	private void Flames(float dt)
	{
		float ease = 1f - MathF.Exp(-dt / 0.1f);
		for (int i = 0; i < _ships; i++)
		{
			Spaceship hull = i == 0 ? _player.Hull : _rivals.Ships[i - 1].Hull;
			ShipPhysics physics = i == 0 ? _player.Physics : _rivals.Ships[i - 1].Car.Physics;
			bool boost = physics.Boost.IsImpulseActive;
			float target = boost ? 1.75f : physics.MotorAcceleration > 0f ? 1.25f : physics.MotorAcceleration < 0f ? 0.18f : 0.42f;
			_throttle[i] += (target - _throttle[i]) * ease;
			Transform3D at = hull.DrawnTransform;
			Vector3 mouth = at.Origin + at.Basis.Z.Normalized() * 4.6f - at.Basis.Y.Normalized() * 0.6f;
			float power = hull.Destroyed ? 0f : (0.4f + 0.8f * _throttle[i]) * _light.Flame;
			_flameAt[i / 4][i % 4] = new Vector4(mouth.X, mouth.Y, mouth.Z, power);
			NVector3 c = boost ? _light.BoostFlame : WakeLighting.Whitened(WakeLighting.Linear(hull.Visual.Thrusters.Colors.Out));
			_flameColor[i / 4][i % 4] = new Vector4(c.X, c.Y, c.Z, 0f);
		}
	}

	// Dentro del túnel no llega el sol ni el cielo: su luz, la de noche
	private void ApplyLight()
	{
		float sun = _track.TunnelSunFactor;
		if (sun == _sunShown)
			return;
		_sunShown = sun;
		for (int i = 0; i < _materials.Length; i++)
		{
			ShaderMaterial m = _materials[i];
			m.SetShaderParameter(SnSkyLight, G(NVector3.Lerp(_light.InsideSky, _light.Sky, sun)));
			m.SetShaderParameter(SnGroundLight, G(NVector3.Lerp(_light.InsideGround, _light.Ground, sun)));
			m.SetShaderParameter(SnSunLight, G(_light.Sun * sun));
			m.SetShaderParameter(SnPostLight, G(_light.Post));
		}
	}

	private static Vector3 V(Color c) => new(c.R, c.G, c.B);
	private static Vector3 G(NVector3 v) => new(v.X, v.Y, v.Z);
}

// La luz que recibe el rastro (6.2 y 6.3): la de la ambientación, la barrera, los postes y las llamas, en lineal. Como
// fxLight de la maqueta, con los valores de TrackAmbience
public sealed class WakeLighting
{
	private const float DaySky = 2.1f, NightSky = 2f, GroundShare = 1.3f;
	private const float SunShare = 0.34f, MaxSun = 3f;   // el atardecer del juego lleva el sol × 3 para la pista
	private const float DayGrey = 0.5f, NightGrey = 0.1f, GreyGain = 1.15f;   // de día la luz va a medio desaturar: si no, parecía fuego
	private const float DryNight = 0.34f, WetNight = 0.18f, DryNightGround = 0.2f, WetNightGround = 0.1f;
	private const float BarrierShare = 0.3f, PostDry = 1.5f, PostWet = 0.4f, FlameWhite = 0.35f;

	public NVector3 Sky, Ground, Sun, InsideSky, InsideGround, SunDirection, BarrierBlue, BarrierOrange, Post, BoostFlame;
	public float Flame;
	public bool UsesPosts;

	public static WakeLighting For(TrackAmbience ambience, WakeSurface surface)
	{
		bool night = ambience?.IsNight ?? true, wet = surface.Wet >= 1f;
		float lights = MathF.Pow(ambience?.TrackLights ?? 1f, 1.3f) * BarrierShare;
		var light = new WakeLighting
		{
			InsideSky = L(Palette.WakeNightSky) * (wet ? WetNight : DryNight),
			InsideGround = L(Palette.WakeNightGround) * (wet ? WetNightGround : DryNightGround),
			SunDirection = NVector3.UnitY,
			BarrierBlue = L(Palette.WakeBarrierBlue) * lights,
			BarrierOrange = L(Palette.WakeBarrierOrange) * lights,
			BoostFlame = Whitened(L(Palette.WakeBoostFlame)),
			Flame = night ? 1.1f : 0.6f,
			UsesPosts = night
		};
		light.Sky = light.InsideSky;
		light.Ground = light.InsideGround;
		if (ambience == null)
			return light;
		light.SunDirection = AmbienceLighting.SunDirection(ambience.SunElevationDeg, ambience.SunAzimuthDeg);
		float grey = night ? NightGrey : DayGrey;
		NVector3 sky = L(ambience.AmbientSky) * (ambience.AmbientEnergy * (night ? NightSky : DaySky));
		NVector3 ground = L(ambience.AmbientGround) * (ambience.AmbientEnergy * GroundShare);
		light.Sky = Greyed(night ? sky + light.InsideSky : sky, grey);
		light.Ground = Greyed(night ? ground + light.InsideGround : ground, grey);
		light.Sun = Greyed(L(ambience.SunColor) * (MathF.Min(MaxSun, ambience.SunEnergy) * SunShare), grey);
		light.Post = night ? L(Palette.WakePostLight) * (ambience.PostLight * (wet ? PostWet : PostDry)) : NVector3.Zero;
		return light;
	}

	public static NVector3 Whitened(NVector3 c) => NVector3.Lerp(c, NVector3.One, FlameWhite);

	private static NVector3 Greyed(NVector3 c, float amount)
	{
		float l = 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
		return NVector3.Lerp(c, new NVector3(l * GreyGain), amount);
	}

	public static NVector3 Linear(NVector3 srgb) => L(new Color(srgb.X, srgb.Y, srgb.Z));

	private static NVector3 L(Color c)
	{
		Color linear = c.SrgbToLinear();
		return new NVector3(linear.R, linear.G, linear.B);
	}
}
