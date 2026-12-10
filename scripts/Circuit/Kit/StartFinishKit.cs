using System.Collections.Generic;
using Godot;

namespace Vectory.Circuit;

// Reacciones de la meta, el semáforo y los pórticos (spec docs/circuito-meta-salida.md, 3.4, 4.2 y 6.3): el destello de
// la torre al cruzar la meta cualquier nave (en color: el del ánimo del rival o, suave, tu naranja; decisión del usuario) y el de cada pórtico al cruzarlo, en el parámetro de instancia piece_flash
// de sus mallas (sus franjas y pantallas, con kit_emissive y kit_screen, lo leen); y las columnas encendidas del
// semáforo (lamps_on de su material), de la secuencia de salida: en el GO se apagan todas, sin destello. Sin secuencia
// (TIME TRIAL), apagado. Con el reloj del juego: en pausa no avanza. Hijo de Track; las reglas, en KitFlash.
public partial class StartFinishKit : Node
{
	private static readonly StringName SnFlash = "piece_flash";
	private static readonly StringName SnLampsOn = "lamps_on";
	private static readonly StringName SnFlashTint = "piece_flash_tint";

	private readonly KitFlash _finish = new(0.6);
	private GeometryInstance3D[] _tower = System.Array.Empty<GeometryInstance3D>();
	private GeometryInstance3D[] _gantries = System.Array.Empty<GeometryInstance3D>();
	private KitFlash[] _gantryFlashes = System.Array.Empty<KitFlash>();
	private ShaderMaterial _lamps;
	private StartSequence _sequence;
	private int _lampsOn = -1;
	private double _finishValue = -1;
	private float _finishStrength = 1f;
	private double[] _gantryValues = System.Array.Empty<double>();

	public double FinishFlashTime
	{
		get => _finish.Duration;
		set => _finish.Duration = value;
	}

	public double CheckpointFlashTime = 0.45;

	// tower: las mallas de la torre (y el semáforo no: no destella); gantries: la de cada pórtico, en orden de carrera;
	// lamps: el material de las lámparas del semáforo (null sin él)
	public void Build(IReadOnlyList<GeometryInstance3D> tower, IReadOnlyList<GeometryInstance3D> gantries, ShaderMaterial lamps)
	{
		_tower = new GeometryInstance3D[tower.Count];
		for (int i = 0; i < tower.Count; i++)
			_tower[i] = tower[i];
		_gantries = new GeometryInstance3D[gantries.Count];
		_gantryFlashes = new KitFlash[gantries.Count];
		_gantryValues = new double[gantries.Count];
		for (int i = 0; i < gantries.Count; i++)
		{
			_gantries[i] = gantries[i];
			_gantryFlashes[i] = new KitFlash(CheckpointFlashTime);
			_gantryValues[i] = -1;
		}
		_lamps = lamps;
		SetLamps(0);
	}

	public void SetStartSequence(StartSequence sequence) => _sequence = sequence;

	// La meta destella en el color tint (el del ánimo de un rival o tu naranja) con la fuerza strength (0–1)
	public void FlashFinish(Color tint, float strength)
	{
		_finishStrength = strength;
		var t = new Vector4(tint.R, tint.G, tint.B, 1f);
		for (int i = 0; i < _tower.Length; i++)
			_tower[i].SetInstanceShaderParameter(SnFlashTint, t);
		_finish.Trigger();
		_finishValue = -1;
	}

	public void FlashCheckpoint(int index)
	{
		if (index < 0 || index >= _gantryFlashes.Length)
			return;
		_gantryFlashes[index].Duration = CheckpointFlashTime;
		_gantryFlashes[index].Trigger();
	}

	public override void _Process(double delta)
	{
		_finish.Update(delta);
		double f = _finish.Value * _finishStrength;
		if (f != _finishValue)
		{
			_finishValue = f;
			for (int i = 0; i < _tower.Length; i++)
				_tower[i].SetInstanceShaderParameter(SnFlash, (float)f);
		}
		for (int i = 0; i < _gantryFlashes.Length; i++)
		{
			_gantryFlashes[i].Update(delta);
			double g = _gantryFlashes[i].Value;
			if (g == _gantryValues[i])
				continue;
			_gantryValues[i] = g;
			_gantries[i].SetInstanceShaderParameter(SnFlash, (float)g);
		}
		SetLamps(_sequence?.LightsOn ?? 0);
	}

	private void SetLamps(int on)
	{
		if (_lamps == null || on == _lampsOn)
			return;
		_lampsOn = on;
		_lamps.SetShaderParameter(SnLampsOn, (float)on);
	}
}
