using System.Collections.Generic;
using Godot;

namespace Vectory.Circuit;

// Ambiente dentro del túnel del kit (spec docs/circuito-tunel-wipeout.md, 5.4): baja la luz ambiente y la energía del
// cielo (fondo y reflejos) del entorno de carrera con u de TunnelAmbient (puro), el sol o la luna de la ambientación y, si
// ella lo pide (TunnelFogFollowsSky), la luz de la niebla como el cielo
// (spec circuito-luz-ambiente, 3.2). Solo valores del Environment, nunca un
// shader. La luz ambiente la pone la ambientación (RaceAmbience); aquí se guarda el valor de base y se
// escribe base × factor: si otro lo cambia, ese pasa a ser la nueva base, así nunca
// se acumula. Fuera de los túneles queda la base tal cual. Hijo de Track; solo existe con el túnel del kit. La s es la
// de tu nave (la de la cámara en persecución y cabina), que pasa Track.
public partial class TunnelEnvironment : Node
{
	public Godot.Environment Environment;
	public IReadOnlyList<TrackSpan> Tunnels;
	public float AmbientDrop = TunnelAmbient.DefaultAmbientDrop;
	public float SkyDrop = TunnelAmbient.DefaultSkyDrop;
	// Sol o luna de la ambientación (spec circuito-luz-ambiente, 3.2): × (1 − SunDrop · u); null, ninguno
	public DirectionalLight3D Sun;
	public float SunDrop = AmbienceLighting.DefaultTunnelSunDrop;
	// La luz de la niebla baja con el mismo factor que el cielo (TrackAmbience.TunnelFogFollowsSky); si no, no se toca
	public bool FogFollowsSky;

	// Lo que le queda al sol con u (1 fuera): para el sol propio de los cascos (spec docs/circuito-luz-naves.md, 2.1)
	public float SunFactor { get; private set; } = 1f;

	private float _s;
	private bool _hasPlayer;
	private bool _known;
	private float _ambientBase;
	private float _skyBase;
	private float _ambientWritten;
	private float _skyWritten;
	private float _sunBase;
	private float _sunWritten;
	private float _fogBase;
	private float _fogWritten;

	public void SetPlayer(float s)
	{
		_s = s;
		_hasPlayer = true;
	}

	public override void _Process(double delta)
	{
		if (Environment == null || Tunnels == null || Tunnels.Count == 0)
			return;
		float ambient = Environment.AmbientLightEnergy;
		float sky = Environment.BackgroundEnergyMultiplier;
		float sun = Sun != null ? Sun.LightEnergy : 0f;
		float fog = Environment.FogLightEnergy;
		if (!_known)
		{
			_fogBase = fog;
			_fogWritten = fog;
			_ambientBase = ambient;
			_skyBase = sky;
			_sunBase = sun;
			_ambientWritten = ambient;
			_skyWritten = sky;
			_sunWritten = sun;
			_known = true;
		}
		// Lo ha cambiado otro desde la última vez: esa es la base
		if (ambient != _ambientWritten)
			_ambientBase = ambient;
		if (sky != _skyWritten)
			_skyBase = sky;
		if (sun != _sunWritten)
			_sunBase = sun;
		if (fog != _fogWritten)
			_fogBase = fog;

		float u = _hasPlayer ? TunnelAmbient.Inside(_s, Tunnels) : 0f;
		float ambientWanted = u > 0f ? _ambientBase * TunnelAmbient.Ambient(u, AmbientDrop) : _ambientBase;
		float skyWanted = u > 0f ? _skyBase * TunnelAmbient.Sky(u, SkyDrop) : _skyBase;
		SunFactor = u > 0f ? AmbienceLighting.TunnelSun(u, SunDrop) : 1f;
		float sunWanted = _sunBase * SunFactor;
		float fogWanted = FogFollowsSky && u > 0f ? _fogBase * TunnelAmbient.Sky(u, SkyDrop) : _fogBase;
		if (ambientWanted != ambient)
			Environment.AmbientLightEnergy = ambientWanted;
		if (skyWanted != sky)
			Environment.BackgroundEnergyMultiplier = skyWanted;
		if (Sun != null && sunWanted != sun)
			Sun.LightEnergy = sunWanted;
		if (fogWanted != fog)
			Environment.FogLightEnergy = fogWanted;
		_ambientWritten = ambientWanted;
		_skyWritten = skyWanted;
		_sunWritten = sunWanted;
		_fogWritten = fogWanted;
	}

	// Al salir de la carrera, el entorno vuelve a su base
	public override void _ExitTree()
	{
		if (Environment == null || !_known || !GodotObject.IsInstanceValid(Environment))
			return;
		if (Environment.AmbientLightEnergy == _ambientWritten)
			Environment.AmbientLightEnergy = _ambientBase;
		if (Environment.BackgroundEnergyMultiplier == _skyWritten)
			Environment.BackgroundEnergyMultiplier = _skyBase;
		if (Environment.FogLightEnergy == _fogWritten)
			Environment.FogLightEnergy = _fogBase;
		if (Sun != null && GodotObject.IsInstanceValid(Sun) && Sun.LightEnergy == _sunWritten)
			Sun.LightEnergy = _sunBase;
	}
}
