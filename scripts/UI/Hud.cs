using System;
using System.Collections.Generic;
using Godot;
using Vectory.Circuit;
using Vectory.Core;
using Vectory.Menu;
using Vectory.Radar;

namespace Vectory.UI;

// HUD de la demo. Solo MUESTRA datos: no calcula reglas de conducción ni de carrera.
// Se crea por código desde Main, que le pasa los datos cada frame. Colores de Palette.
//
//   Arriba izquierda:  RACE: panel de clasificación (StandingsPanelView); TIME TRIAL: TIME TRIAL y el circuito
//   Arriba derecha:    vuelta (LAP 2/3, LAP 4, OUT LAP), tiempo de vuelta, mejor tiempo y, 2 s tras cerrar un
//                      sector, su tiempo y la diferencia con el mejor anterior (S1  0:23.456  -0.214); debajo,
//                      centrado con ese bloque, el minimapa
//   Abajo izquierda:   radar
//   Abajo derecha:     indicador de daño (solo RACE) y cargas de boost (esferas), velocidad (km/h) y su barra
//   Arriba centro:     RACE: cuenta atrás y GO! (el semáforo está en la meta); TIME TRIAL: READY? / GO!, delta por
//                      sector y franja de fin de vuelta
//   Centro:            pantalla de resultados (al terminar la carrera)
//
// Es una capa 2D fija a la pantalla: en cabina queda pegada al marco de la cabina.
public partial class Hud : CanvasLayer
{
	private const float Margin = 40f;       // separación a los bordes de la pantalla
	private const float BarWidth = 260f;
	private const float BarHeight = 10f;
	private const string NoTime = "--:--.---";

	// Semáforo y texto de salida: centrados en horizontal, en el tercio superior de la pantalla
	private const float StartLightsTop = 150f;
	private const float StartLightsWidth = 900f;   // ancho de sobra para READY? / GO! en grande
	private const string ReadyText = "READY?";
	private const string GoText = "GO!";

	// Tiempo de sector (spec docs/elementos-circuito.md, 4.3): segundos visible, aparición y desvanecido
	public float SectorTimeVisible = 2f;
	private const float SectorFadeIn = 0.1f;
	private const float SectorFadeOut = 0.3f;

	// Tamaño del texto de salida (cuenta atrás, READY?, GO!), px sobre 1280×720. Se fija antes de añadir el HUD.
	public int StartTextFontSize = StartLightsView.DefaultTextFontSize;

	// Indicador de daño (px sobre 1280×720 y Hz). Se fijan antes de añadir el HUD.
	public float DamageSegmentWidth = 22f;
	public float DamageSegmentHeight = 8f;
	public float DamageSegmentGap = 4f;
	public float DamageIndicatorGap = 24f;   // separación entre el indicador y las esferas de boost
	// Indicador de rebufo, sobre 1280×720 (spec docs/rivales-4-personalidades.md, 4.2)
	public float SlipstreamHeight = 10f;       // alto de los chevrons
	public float SlipstreamGap = 8f;           // por encima de la fila del daño y las esferas
	public float SlipstreamChevronWidth = 5f;
	public float SlipstreamChevronGap = 4f;
	public float SlipstreamLineWidth = 1.5f;
	public float SlipstreamGlowWidth = 4f;
	public float DamageBlinkFrequency = 2f;

	// Radar: diámetro y margen a la parte de abajo de la pantalla (px sobre 1280×720). A la izquierda, alineado con la posición.
	public float RadarDiameter = 120f;
	private const float RadarBottomMargin = 40f;

	// Minimapa: diámetro y hueco entre la línea de BEST y su borde de arriba (px sobre 1280×720). Debajo del cronómetro,
	// centrado con el bloque de LAP, tiempo y BEST (spec docs/rivales-2-clasificacion.md, 3.4).
	public float MinimapDiameter = 112f;
	public float MinimapGap = 32f;

	// Panel de clasificación (px sobre 1280×720 y opacidades). Se fijan antes de añadir el HUD.
	public float StandingsRowHeight = 22f;
	public float StandingsFadeOne = 0.62f;
	public float StandingsFadeTwo = 0.30f;

	private Control _root;
	private float _fadeTime, _fadeLeft = -1f;   // < 0: no se está yendo

	private enum Corner { TopLeft, TopRight, BottomRight }

	private StandingsPanelView _standings;
	private Label _lapLabel;
	private Label _lapTimeLabel;
	private Label _bestLapLabel;
	private HBoxContainer _sectorRow;
	private Label _sectorTimeLabel;
	private Label _sectorDeltaLabel;
	private float _sectorElapsed = -1f;   // < 0: sin tiempo de sector a la vista
	private Label _speedLabel;
	private Label _speedUnitLabel;
	private ColorRect _speedFill;
	private Control _speedBar;
	private BoostChargesView _boostCharges;
	private DamageIndicatorView _damage;
	private SlipstreamIndicatorView _slipstream;
	private bool _damageEnabled;
	private bool _driveHudVisible = true;
	private StartLightsView _startLights;
	private ResultsView _results;
	private VBoxContainer _timeTrialHeader;
	private Label _circuitLabel;
	private TimeTrialView _timeTrial;
	private RadarView _radar;
	private MinimapView _minimap;

	public override void _Ready()
	{
		Layer = 3;   // por encima de la cabina 3D (capa 2), que va por encima de la visión túnel (capa 1)

		// Raíz que ocupa toda la pantalla; todo el HUD cuelga de ella
		var root = new Control
		{
			Name = "HudRoot",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			AnchorLeft = 0f,
			AnchorTop = 0f,
			AnchorRight = 1f,
			AnchorBottom = 1f,
			OffsetLeft = 0f,
			OffsetTop = 0f,
			OffsetRight = 0f,
			OffsetBottom = 0f
		};
		AddChild(root);
		_root = root;

		BuildPositionBlock(root);
		BuildLapBlock(root);
		BuildSectorBlock(root);
		BuildSpeedBlock(root);
		BuildRadar(root);
		BuildMinimap(root);
		BuildStartLights(root);
		BuildTimeTrial(root);
		BuildResults(root);
	}

	// ---------------------------------------------------------------
	// Datos que recibe del juego
	// ---------------------------------------------------------------

	// Velocidad en m/s. Actualiza el número (km/h) y la barra, que va de 0 a barMaxSpeed.
	public void SetSpeed(float metersPerSecond, float barMaxSpeed)
	{
		_speedLabel.Text = Mathf.RoundToInt(metersPerSecond * 3.6f).ToString();

		float speedFraction = barMaxSpeed > 0f ? metersPerSecond / barMaxSpeed : 0f;
		SetBar(_speedFill, speedFraction);
	}

	// Cargas de boost disponibles y máximas, si el cooldown está activo (las atenúa) y si los daños
	// las bloquean (en rojo atenuado)
	public void SetBoostCharges(int charges, int maxCharges, bool cooldownActive, bool blocked = false)
	{
		_boostCharges.SetCharges(charges, maxCharges, cooldownActive, blocked);
		_damage.SetRightInset(BoostChargesView.WidthFor(maxCharges) + DamageIndicatorGap * UiScale.Factor);
	}

	// Fuerza del rebufo de tu nave (0–1): enciende un chevron por tercio; con 0, nada
	public void SetSlipstream(float strength) => _slipstream.SetStrength(strength);

	// RACE: muestra el indicador de daño (en TIME TRIAL no se llama y no se ve)
	public void ShowDamageIndicator()
	{
		_damageEnabled = true;
		_damage.Visible = _driveHudVisible;
	}

	// Velocidad, boost y daño en pantalla. En la vista de cabina salen en el cuadro de mando y aquí se ocultan.
	public void SetDriveHudVisible(bool visible)
	{
		_driveHudVisible = visible;
		_speedBar.Visible = visible;
		_speedLabel.Visible = visible;
		_speedUnitLabel.Visible = visible;
		_boostCharges.Visible = visible;
		_damage.Visible = visible && _damageEnabled;
	}

	// Radar y minimapa en pantalla: la cabina 3D los lleva en las suyas. Con resultados, nunca.
	public void SetRadarVisible(bool visible)
	{
		_radar.Visible = visible && !_results.Visible;
		_minimap.Visible = visible && !_results.Visible;
	}

	// Nivel de daño (0–3) del indicador
	public void SetDamageLevel(int level)
	{
		_damage.SetLevel(level);
	}

	// Bloque de vuelta, ya calculado por quien gestiona la carrera:
	// texto de vuelta (LAP 2/3, LAP 4, OUT LAP), tiempo de la vuelta actual y mejor tiempo (null = sin tiempo).
	public void SetLapInfo(string lapText, double lapTime, double? bestTime)
	{
		_lapLabel.Text = lapText;
		_lapTimeLabel.Text = TimeFormat.Format(lapTime);
		_bestLapLabel.Text = $"BEST {(bestTime.HasValue ? TimeFormat.Format(bestTime.Value) : NoTime)}";
	}

	// TIME TRIAL: arriba a la izquierda, TIME TRIAL y el nombre del circuito en lugar de la posición
	public void SetTimeTrialHeader(string circuitName)
	{
		_standings.Visible = false;
		_timeTrialHeader.Visible = true;
		_circuitLabel.Text = circuitName.ToUpperInvariant();
	}

	// Delta por sector y franja de fin de vuelta de TIME TRIAL
	public TimeTrialView TimeTrial => _timeTrial;

	// El radar: Main lleva su estado; el HUD solo lo dibuja
	public void SetRadar(RadarSweep sweep)
	{
		float radius = RadarDiameter * 0.5f;
		_radar.Setup(sweep, RadarStyle.Hud(RadarPainter.HudPalette(), radius, UiScale.Factor));
	}

	// El minimapa: el trazado ya preparado, cuántos metros caben del centro al borde y las demás naves
	public void SetMinimap(MinimapPath path, float windowRadius, IReadOnlyList<RaceShip> ships)
	{
		float radius = MinimapDiameter * 0.5f;
		_minimap.Setup(path, MinimapStyle.Hud(RadarPainter.HudPalette(), radius, UiScale.Factor), windowRadius, ships);
	}

	// Dónde está la nave y hacia dónde apunta, en (X, Z) del mundo
	public void SetMinimapPose(System.Numerics.Vector2 self, System.Numerics.Vector2 planForward)
	{
		_minimap.SetPose(self, planForward);
	}

	// Sector recién cerrado: se ve SectorTimeVisible s, con la diferencia en cian si mejora y en naranja si empeora
	public void ShowSectorTime(SectorTimeText text)
	{
		_sectorTimeLabel.Text = $"{text.Label}  {text.Time}";
		_sectorDeltaLabel.Text = text.Delta ?? "";
		_sectorDeltaLabel.Visible = text.HasDelta;
		_sectorDeltaLabel.LabelSettings.FontColor = text.IsBetter ? Palette.SectorBetter : Palette.SectorWorse;
		_sectorElapsed = 0f;
		UpdateSectorTime();
	}

	// Todo el HUD se va en "time" segundos y ya no vuelve (nave destruida)
	public void FadeOut(float time)
	{
		if (_fadeLeft >= 0f)
			return;
		_fadeTime = _fadeLeft = Mathf.Max(0.001f, time);
	}

	private void UpdateFade(float delta)
	{
		if (_fadeLeft < 0f || !Visible)
			return;
		_fadeLeft = Mathf.Max(0f, _fadeLeft - delta);
		_root.Modulate = new Color(Palette.White, _fadeLeft / _fadeTime);
		Visible = _fadeLeft > 0f;
	}

	// Se congela con la pausa (el HUD no procesa con el árbol en pausa)
	public override void _Process(double delta)
	{
		UpdateFade((float)delta);
		if (_sectorElapsed < 0f)
			return;
		_sectorElapsed += (float)delta;
		UpdateSectorTime();
	}

	private void UpdateSectorTime()
	{
		float opacity = TimedDisplay.Opacity(_sectorElapsed, SectorTimeVisible, SectorFadeIn, SectorFadeOut);
		_sectorRow.Visible = opacity > 0f;
		_sectorRow.Modulate = new Color(Palette.White, opacity);
		if (_sectorElapsed >= SectorTimeVisible)
			_sectorElapsed = -1f;
	}

	// TIME TRIAL: READY? hasta la salida y GO! justo después, sin semáforo. En RACE el HUD no tiene cuenta atrás: la
	// hacen el semáforo y el marcador de la meta (decisión del usuario, spec circuito-meta-salida, 4.3)
	public void SetReadySequence(ReadySequence ready)
	{
		if (ready == null)
			return;

		bool visible = ready.ShowReady || ready.ShowGo;
		_startLights.Visible = visible;
		if (visible)
			_startLights.SetState(0, 0, ready.ShowGo ? GoText : ReadyText, ready.ShowGo);
	}

	// Se lanza al hacer clic en una opción de la pantalla de resultados, con su identificador
	public event Action<string> ResultsOptionChosen;

	// Muestra la pantalla de resultados de una carrera terminada, con su lista de opciones y qué
	// récords de RACE ha batido. bandHeight, optionFontSize y shipNameFontSize en px sobre 1280×720 (ver ResultsView).
	public void ShowResults(RaceResult result, MenuModel options, float bandHeight, int optionFontSize, int shipNameFontSize,
		bool newTotalRecord, bool newLapRecord)
	{
		if (_results.Visible || result == null)
			return;

		_results.SetResult(result, options, bandHeight, optionFontSize, shipNameFontSize, newTotalRecord, newLapRecord);
		_results.Visible = true;
		_radar.Visible = false;
		_minimap.Visible = false;
	}

	// Vuelve a dibujar la selección de las opciones de resultados (tras moverla con el teclado)
	public void RefreshResultsOptions()
	{
		_results.RefreshOptions();
	}

	// Clasificación: los cinco huecos del panel (null = vacío) y cuántos participantes hay
	public void SetStandings(StandingsRow?[] rows, int total)
	{
		_standings.SetRows(rows, total);
	}

	// ---------------------------------------------------------------
	// Construcción
	// ---------------------------------------------------------------

	private void BuildPositionBlock(Control root)
	{
		// RACE: panel de clasificación (dibuja en coordenadas de pantalla desde el origen)
		_standings = new StandingsPanelView
		{
			Name = "Standings",
			RowHeight = StandingsRowHeight,
			FadeOne = StandingsFadeOne,
			FadeTwo = StandingsFadeTwo
		};
		_standings.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(_standings);

		// TIME TRIAL: en el mismo sitio, oculto en RACE (Share Tech Mono, medidas sobre 1280×720)
		float scale = UiScale.Factor;
		_timeTrialHeader = new VBoxContainer
		{
			Name = "TimeTrialHeader",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Position = new Vector2(Margin, 30f)
		};
		_timeTrialHeader.AddThemeConstantOverride("separation", Mathf.RoundToInt(4f * scale));
		root.AddChild(_timeTrialHeader);

		int titleSize = Mathf.RoundToInt(22f * scale);
		_timeTrialHeader.AddChild(new Label
		{
			Text = "TIME TRIAL",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			LabelSettings = MenuFonts.Settings(MenuFonts.Make(MenuFonts.Mono, 400, titleSize, 0.16f), titleSize,
				Palette.Cyan, Colors.Transparent, 0f)
		});

		int nameSize = Mathf.RoundToInt(14f * scale);
		_circuitLabel = new Label
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			LabelSettings = MenuFonts.Settings(MenuFonts.Make(MenuFonts.Mono, 400, nameSize, 0.16f), nameSize,
				Palette.BlueGray, Colors.Transparent, 0f)
		};
		_timeTrialHeader.AddChild(_circuitLabel);
	}

	// Delta y franja de fin de vuelta de TIME TRIAL, a pantalla completa (solo dibuja arriba en el centro)
	private void BuildTimeTrial(Control root)
	{
		_timeTrial = new TimeTrialView { Name = "TimeTrial" };
		_timeTrial.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(_timeTrial);
	}

	private void BuildLapBlock(Control root)
	{
		_lapLabel = AddLabel(root, "LAP -/-", 28, Palette.Cyan,
			HorizontalAlignment.Right, VerticalAlignment.Center,
			Corner.TopRight, Margin, 30f, 320f, 38f);

		_lapTimeLabel = AddLabel(root, TimeFormat.Format(0), 34, Palette.Cyan,
			HorizontalAlignment.Right, VerticalAlignment.Center,
			Corner.TopRight, Margin, 70f, 320f, 42f);

		_bestLapLabel = AddLabel(root, $"BEST {NoTime}", 22, Palette.BlueGray,
			HorizontalAlignment.Right, VerticalAlignment.Center,
			Corner.TopRight, Margin, 114f, 320f, 30f);
	}

	// Debajo de BEST, alineado a la derecha: S1  0:23.456 y la diferencia
	private void BuildSectorBlock(Control root)
	{
		_sectorRow = new HBoxContainer
		{
			Name = "SectorTime",
			Visible = false,
			Alignment = BoxContainer.AlignmentMode.End,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_sectorRow.AddThemeConstantOverride("separation", 14);
		Place(_sectorRow, Corner.TopRight, Margin, 146f, 320f, 30f);
		root.AddChild(_sectorRow);

		_sectorTimeLabel = new Label
		{
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			LabelSettings = new LabelSettings { FontSize = 22, FontColor = Palette.Cyan }
		};
		_sectorRow.AddChild(_sectorTimeLabel);

		_sectorDeltaLabel = new Label
		{
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			LabelSettings = new LabelSettings { FontSize = 22, FontColor = Palette.SectorBetter }
		};
		_sectorRow.AddChild(_sectorDeltaLabel);
	}

	// De abajo hacia arriba: barra de velocidad, número y unidad, cargas de boost
	private void BuildSpeedBlock(Control root)
	{
		AddBar(root, Palette.Cyan, 36f, out _speedFill);
		_speedBar = _speedFill.GetParent<Control>();

		_speedLabel = AddLabel(root, "0", 56, Palette.Cyan,
			HorizontalAlignment.Right, VerticalAlignment.Bottom,
			Corner.BottomRight, Margin + 80f, 52f, BarWidth - 80f, 64f);

		_speedUnitLabel = AddLabel(root, "KM/H", 20, Palette.BlueGray,
			HorizontalAlignment.Right, VerticalAlignment.Bottom,
			Corner.BottomRight, Margin, 52f, 76f, 64f);

		// Esferas justo encima de la velocidad, alineadas a la derecha del bloque
		_boostCharges = new BoostChargesView
		{
			Name = "BoostCharges",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		Place(_boostCharges, Corner.BottomRight, Margin, 124f, BarWidth, BoostChargesView.Diameter);
		root.AddChild(_boostCharges);

		// Indicador de daño en la misma fila, a la izquierda de las esferas y centrado en vertical con ellas
		float scale = UiScale.Factor;
		_damage = new DamageIndicatorView
		{
			Name = "DamageIndicator",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SegmentWidth = DamageSegmentWidth * scale,
			SegmentHeight = DamageSegmentHeight * scale,
			SegmentGap = DamageSegmentGap * scale,
			BorderWidth = scale,
			BlinkFrequency = DamageBlinkFrequency
		};
		float height = _damage.RequiredHeight;
		float rowCenter = 124f + BoostChargesView.Diameter * 0.5f;
		Place(_damage, Corner.BottomRight, Margin, rowCenter - height * 0.5f, BarWidth, height);
		_damage.SetRightInset(BoostChargesView.WidthFor(3) + DamageIndicatorGap * scale);
		root.AddChild(_damage);

		// Rebufo (spec docs/rivales-4-personalidades.md, 4.2): encima de la fila de daño y esferas, alineado a la derecha,
		// 8 px por encima y 10 de alto (sobre 1280×720). También en cabina: no se oculta con el resto.
		_slipstream = new SlipstreamIndicatorView
		{
			Name = "SlipstreamIndicator",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			ChevronWidth = SlipstreamChevronWidth * scale,
			ChevronGap = SlipstreamChevronGap * scale,
			LineWidth = SlipstreamLineWidth * scale,
			GlowWidth = SlipstreamGlowWidth * scale
		};
		float slipHeight = SlipstreamHeight * scale;
		Place(_slipstream, Corner.BottomRight, Margin, 124f + BoostChargesView.Diameter + SlipstreamGap * scale, BarWidth, slipHeight);
		root.AddChild(_slipstream);
	}

	// Abajo a la izquierda. El origen del nodo es el centro del círculo (ver RadarView).
	private void BuildRadar(Control root)
	{
		float radius = RadarDiameter * 0.5f * UiScale.Factor;
		float bottom = RadarBottomMargin * UiScale.Factor + radius;
		_radar = new RadarView
		{
			Name = "Radar",
			AnchorLeft = 0f,
			AnchorRight = 0f,
			AnchorTop = 1f,
			AnchorBottom = 1f,
			OffsetLeft = Margin + radius,
			OffsetRight = Margin + radius,
			OffsetTop = -bottom,
			OffsetBottom = -bottom
		};
		root.AddChild(_radar);
	}

	// Arriba a la derecha, debajo del cronómetro: centrado en horizontal con la línea más ancha posible del bloque de
	// LAP, tiempo y BEST (calculada una vez, así no se mueve) y con el borde de arriba MinimapGap por debajo de la línea
	// de base de BEST. El origen del nodo es el centro del círculo (ver MinimapView).
	private void BuildMinimap(Control root)
	{
		float scale = UiScale.Factor;
		float radius = MinimapDiameter * 0.5f * scale;
		float blockWidth = Mathf.Max(
			WidestText(_lapLabel, "LAP 8/8", "OUT LAP", "LAP 88"),
			Mathf.Max(WidestText(_lapTimeLabel, "8:88.888"), WidestText(_bestLapLabel, "BEST 8:88.888", $"BEST {NoTime}")));
		float bestBaseline = BaselineOf(_bestLapLabel);
		_minimap = new MinimapView
		{
			Name = "Minimap",
			AnchorLeft = 1f,
			AnchorRight = 1f,
			AnchorTop = 0f,
			AnchorBottom = 0f,
			OffsetLeft = -Margin - blockWidth * 0.5f,
			OffsetRight = -Margin - blockWidth * 0.5f,
			OffsetTop = bestBaseline + MinimapGap * scale + radius,
			OffsetBottom = bestBaseline + MinimapGap * scale + radius
		};
		root.AddChild(_minimap);
	}

	// Ancho del texto más ancho de los posibles con la fuente de esa etiqueta
	private static float WidestText(Label label, params string[] texts)
	{
		Font font = label.LabelSettings.Font ?? label.GetThemeFont("font");
		int size = label.LabelSettings.FontSize;
		float widest = 0f;
		foreach (string text in texts)
			widest = Mathf.Max(widest, font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X);
		return widest;
	}

	// Línea de base de una etiqueta de una línea centrada en vertical en su caja (y desde arriba de la pantalla)
	private static float BaselineOf(Label label)
	{
		Font font = label.LabelSettings.Font ?? label.GetThemeFont("font");
		int size = label.LabelSettings.FontSize;
		float boxHeight = label.OffsetBottom - label.OffsetTop;
		return label.OffsetTop + (boxHeight - font.GetHeight(size)) * 0.5f + font.GetAscent(size);
	}

	private void BuildStartLights(Control root)
	{
		_startLights = new StartLightsView
		{
			Name = "StartLights",
			Visible = false,
			AnchorLeft = 0.5f,
			AnchorRight = 0.5f,
			AnchorTop = 0f,
			AnchorBottom = 0f,
			OffsetLeft = -StartLightsWidth * 0.5f,
			OffsetRight = StartLightsWidth * 0.5f,
			OffsetTop = StartLightsTop,
			OffsetBottom = StartLightsTop + StartLightsView.HeightFor(StartTextFontSize),
			TextFontSize = StartTextFontSize
		};
		root.AddChild(_startLights);
	}

	// A pantalla completa: la franja de resultados atenúa toda la carrera y va centrada en vertical.
	// Se añade la última, así queda por encima del resto del HUD.
	private void BuildResults(Control root)
	{
		_results = new ResultsView { Name = "Results", Visible = false };
		_results.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(_results);
		_results.OptionChosen += id => ResultsOptionChosen?.Invoke(id);
	}

	private static Label AddLabel(Control parent, string text, int fontSize, Color color,
		HorizontalAlignment horizontal, VerticalAlignment vertical,
		Corner corner, float marginX, float marginY, float width, float height)
	{
		var label = new Label
		{
			Text = text,
			HorizontalAlignment = horizontal,
			VerticalAlignment = vertical,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			LabelSettings = new LabelSettings { FontSize = fontSize, FontColor = color }
		};
		Place(label, corner, marginX, marginY, width, height);
		parent.AddChild(label);
		return label;
	}

	// Barra de progreso en la esquina inferior derecha: fondo tenue + relleno de color
	private static void AddBar(Control parent, Color fillColor, float marginY, out ColorRect fill)
	{
		var track = new ColorRect
		{
			Color = Palette.BlueDim,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		Place(track, Corner.BottomRight, Margin, marginY, BarWidth, BarHeight);
		parent.AddChild(track);

		// El relleno arranca con ancho 0 y crece con OffsetRight (ver SetBar)
		fill = new ColorRect
		{
			Color = fillColor,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			AnchorLeft = 0f,
			AnchorTop = 0f,
			AnchorRight = 0f,
			AnchorBottom = 1f,
			OffsetLeft = 0f,
			OffsetTop = 0f,
			OffsetRight = 0f,
			OffsetBottom = 0f
		};
		track.AddChild(fill);
	}

	// Coloca un control a una distancia (marginX, marginY) de una esquina de la pantalla
	private static void Place(Control c, Corner corner, float marginX, float marginY, float width, float height)
	{
		bool right = corner != Corner.TopLeft;
		bool bottom = corner == Corner.BottomRight;

		c.AnchorLeft = right ? 1f : 0f;
		c.AnchorRight = right ? 1f : 0f;
		c.AnchorTop = bottom ? 1f : 0f;
		c.AnchorBottom = bottom ? 1f : 0f;

		if (right)
		{
			c.OffsetRight = -marginX;
			c.OffsetLeft = -marginX - width;
		}
		else
		{
			c.OffsetLeft = marginX;
			c.OffsetRight = marginX + width;
		}

		if (bottom)
		{
			c.OffsetBottom = -marginY;
			c.OffsetTop = -marginY - height;
		}
		else
		{
			c.OffsetTop = marginY;
			c.OffsetBottom = marginY + height;
		}
	}

	// fraction entre 0 y 1
	private static void SetBar(ColorRect fill, float fraction)
	{
		fill.OffsetRight = BarWidth * Mathf.Clamp(fraction, 0f, 1f);
	}
}
