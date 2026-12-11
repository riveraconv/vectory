using System.Collections.Generic;
using Godot;

namespace Vectory.Circuit;

// Ambiente dentro del túnel del kit (spec docs/circuito-tunel-wipeout.md, 5.4): baja la luz ambiente y la energía del
// cielo en los reflejos del entorno de carrera con u de TunnelAmbient (puro). Solo valores del Environment, nunca un
// shader. La luz ambiente la pone el casco (ShipHull3D.ApplyAmbient, energía 1); aquí se guarda el valor de base y se
// escribe base × factor: si otro lo cambia (el casco al aplicar sus ajustes), ese pasa a ser la nueva base, así nunca
// se acumula. Fuera de los túneles queda la base tal cual. Hijo de Track; solo existe con el túnel del kit. La s es la
// de tu nave (la de la cámara en persecución y cabina), que pasa Track.
public partial class TunnelEnvironment : Node
{
	public Godot.Environment Environment;
	public IReadOnlyList<TrackSpan> Tunnels;
	public float AmbientDrop = TunnelAmbient.DefaultAmbientDrop;
	public float SkyDrop = TunnelAmbient.DefaultSkyDrop;

	private float _s;
	private bool _hasPlayer;
	private bool _known;
	private float _ambientBase;
	private float _skyBase;
	private float _ambientWritten;
	private float _skyWritten;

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
		if (!_known)
		{
			_ambientBase = ambient;
			_skyBase = sky;
			_ambientWritten = ambient;
			_skyWritten = sky;
			_known = true;
		}
		// Lo ha cambiado otro desde la última vez: esa es la base
		if (ambient != _ambientWritten)
			_ambientBase = ambient;
		if (sky != _skyWritten)
			_skyBase = sky;

		float u = _hasPlayer ? TunnelAmbient.Inside(_s, Tunnels) : 0f;
		float ambientWanted = u > 0f ? _ambientBase * TunnelAmbient.Ambient(u, AmbientDrop) : _ambientBase;
		float skyWanted = u > 0f ? _skyBase * TunnelAmbient.Sky(u, SkyDrop) : _skyBase;
		if (ambientWanted != ambient)
			Environment.AmbientLightEnergy = ambientWanted;
		if (skyWanted != sky)
			Environment.BackgroundEnergyMultiplier = skyWanted;
		_ambientWritten = ambientWanted;
		_skyWritten = skyWanted;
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
	}
}
