using System.Collections.Generic;
using Godot;

namespace Vectory.Circuit;

// Ambiente dentro del túnel del kit (spec docs/circuito-tunel-wipeout.md, 5.4): baja la luz ambiente y la energía del
// cielo (fondo y reflejos) del entorno de carrera con u de TunnelAmbient (puro), y el sol o la luna de la ambientación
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

	private float _s;
	private bool _hasPlayer;
	private bool _known;
	private float _ambientBase;
	private float _skyBase;
	private float _ambientWritten;
	private float _skyWritten;
	private float _sunBase;
	private float _sunWritten;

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
		if (!_known)
		{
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

		float u = _hasPlayer ? TunnelAmbient.Inside(_s, Tunnels) : 0f;
		float ambientWanted = u > 0f ? _ambientBase * TunnelAmbient.Ambient(u, AmbientDrop) : _ambientBase;
		float skyWanted = u > 0f ? _skyBase * TunnelAmbient.Sky(u, SkyDrop) : _skyBase;
		float sunWanted = u > 0f ? _sunBase * AmbienceLighting.TunnelSun(u, SunDrop) : _sunBase;
		if (ambientWanted != ambient)
			Environment.AmbientLightEnergy = ambientWanted;
		if (skyWanted != sky)
			Environment.BackgroundEnergyMultiplier = skyWanted;
		if (Sun != null && sunWanted != sun)
			Sun.LightEnergy = sunWanted;
		_ambientWritten = ambientWanted;
		_skyWritten = skyWanted;
		_sunWritten = sunWanted;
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
		if (Sun != null && GodotObject.IsInstanceValid(Sun) && Sun.LightEnergy == _sunWritten)
			Sun.LightEnergy = _sunBase;
	}
}
