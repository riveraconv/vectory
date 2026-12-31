using System;
using System.Collections.Generic;

namespace Vectory.Circuit
{
    /// <summary>Estado de una carrera.</summary>
    public enum RaceState
    {
        /// <summary>Antes de la salida: nave quieta, cronómetro a 0.</summary>
        PreStart,
        /// <summary>Desde la salida hasta completar la última vuelta.</summary>
        Running,
        /// <summary>Última vuelta completada: cronómetro parado.</summary>
        Finished,
        /// <summary>La nave ha quedado destruida: cronómetro y vueltas parados, sin posición ni resultado.</summary>
        Destroyed
    }

    /// <summary>
    /// Lógica de carrera: vueltas, sectores, cronómetro y mejores tiempos.
    /// No depende de Godot ni de la geometría del circuito.
    /// Quien detecte los cruces llama a CheckpointCrossed / FinishLineCrossed
    /// y en cada frame a Tick. Start() da la salida (PreStart → Running).
    ///
    /// Sectores: cada vuelta se divide en CheckpointCount + 1 sectores.
    ///   Sector 0: meta -> checkpoint 0
    ///   Sector i: checkpoint i-1 -> checkpoint i
    ///   Último sector (CheckpointCount): último checkpoint -> meta
    /// (los índices son base 0; el que los muestre debe sumar 1).
    ///
    /// Salida desde parrilla: la parrilla está detrás de la meta, así que la nave cruza
    /// la meta poco después de salir. Ese primer cruce no completa ninguna vuelta (aún no
    /// se han pasado los checkpoints) y la vuelta 1 y su sector 0 se cronometran desde Start().
    ///
    /// Vueltas libres (TIME TRIAL): con totalLaps = UnlimitedLaps no hay última vuelta y nunca
    /// se pasa a Finished.
    ///
    /// Tiempos de paso: tiempo de vuelta en el momento de cruzar cada checkpoint de la vuelta en curso
    /// (CurrentLapSplits); al completar la vuelta pasan a LastLapSplits.
    /// </summary>
    public sealed class RaceTracker
    {
        /// <summary>Valor de totalLaps para vueltas libres (sin última vuelta).</summary>
        public const int UnlimitedLaps = -1;

        private readonly double?[] _bestSectorTimes;
        private readonly int?[] _bestSectorLaps;
        private readonly List<double> _currentLapSplits = new();
        private double[] _lastLapSplits = Array.Empty<double>();

        public int CheckpointCount { get; }

        /// <summary>Vueltas de la carrera (UnlimitedLaps = vueltas libres).</summary>
        public int TotalLaps { get; }

        public bool HasLapLimit => TotalLaps != UnlimitedLaps;
        public int ParticipantCount { get; }

        /// <summary>Sectores por vuelta (checkpoints + 1, porque la meta también limita sectores).</summary>
        public int SectorCount => CheckpointCount + 1;

        public int CurrentLap { get; private set; }
        public int NextCheckpointIndex { get; private set; }

        /// <summary>Sector en el que está la nave ahora (índice base 0).</summary>
        public int CurrentSectorIndex => NextCheckpointIndex;

        public double CurrentLapTime { get; private set; }
        public double CurrentSectorTime { get; private set; }
        public double TotalTime { get; private set; }

        public double? LastLapTime { get; private set; }
        public double? BestLapTime { get; private set; }

        /// <summary>Número de la vuelta más rápida (null si aún no se ha completado ninguna).</summary>
        public int? BestLapNumber { get; private set; }

        /// <summary>Tiempo del último sector completado.</summary>
        public double? LastSectorTime { get; private set; }

        /// <summary>
        /// Mejor tiempo que tenía el último sector completado justo antes de completarlo
        /// (null si era la primera vez). Para la diferencia del panel del checkpoint y del HUD.
        /// </summary>
        public double? LastSectorPreviousBest { get; private set; }

        /// <summary>Mejor tiempo de cada sector en esta carrera (null si aún no se ha completado).</summary>
        public IReadOnlyList<double?> BestSectorTimes { get; }

        /// <summary>Vuelta en la que se hizo el mejor tiempo de cada sector (con empate, la anterior).</summary>
        public IReadOnlyList<int?> BestSectorLaps { get; }

        /// <summary>Tiempos de paso de la vuelta en curso: tiempo de vuelta al cruzar cada checkpoint ya pasado.</summary>
        public IReadOnlyList<double> CurrentLapSplits => _currentLapSplits;

        /// <summary>Tiempos de paso de la última vuelta completada (uno por checkpoint; vacío si aún no hay).</summary>
        public IReadOnlyList<double> LastLapSplits => _lastLapSplits;

        public bool IsRunning { get; private set; }
        public bool IsFinished { get; private set; }
        public bool IsDestroyed { get; private set; }

        public RaceState State => IsDestroyed ? RaceState.Destroyed
            : IsFinished ? RaceState.Finished : IsRunning ? RaceState.Running : RaceState.PreStart;

        /// <summary>Posición final (null hasta terminar).</summary>
        public int? FinalPosition { get; private set; }

        /// <summary>Resultado de la carrera (null hasta terminar).</summary>
        public RaceResult Result { get; private set; }

        /// <summary>Nombre de la nave que corre: solo lo lleva el resultado.</summary>
        public string ShipName { get; init; } = "";

        /// <summary>Se lanza al pasar un checkpoint en el orden correcto (índice del checkpoint).</summary>
        public event Action<int> CheckpointPassed;

        /// <summary>
        /// Se lanza al completar un sector (vuelta, índice de sector, tiempo, ¿es el mejor de ese sector?).
        /// Va antes que LapCompleted cuando el sector es el último de la vuelta.
        /// </summary>
        public event Action<int, int, double, bool> SectorCompleted;

        /// <summary>Se lanza al completar una vuelta (número de vuelta, tiempo, ¿es la mejor?).</summary>
        public event Action<int, double, bool> LapCompleted;

        /// <summary>Se lanza al completar la última vuelta (tiempo total).</summary>
        public event Action<double> RaceFinished;

        public RaceTracker(int checkpointCount, int totalLaps = 3, int participantCount = 1)
        {
            if (checkpointCount < 1)
                throw new ArgumentOutOfRangeException(nameof(checkpointCount), "Debe haber al menos 1 checkpoint.");
            if (totalLaps < 1 && totalLaps != UnlimitedLaps)
                throw new ArgumentOutOfRangeException(nameof(totalLaps), "Debe haber al menos 1 vuelta (o UnlimitedLaps).");
            if (participantCount < 1)
                throw new ArgumentOutOfRangeException(nameof(participantCount), "Debe haber al menos 1 participante.");

            CheckpointCount = checkpointCount;
            TotalLaps = totalLaps;
            ParticipantCount = participantCount;

            _bestSectorTimes = new double?[checkpointCount + 1];
            _bestSectorLaps = new int?[checkpointCount + 1];
            BestSectorTimes = Array.AsReadOnly(_bestSectorTimes);
            BestSectorLaps = Array.AsReadOnly(_bestSectorLaps);
        }

        /// <summary>Da la salida (o reinicia la carrera). Llamar al acabar la cuenta atrás.</summary>
        public void Start()
        {
            CurrentLap = 1;
            NextCheckpointIndex = 0;
            CurrentLapTime = 0;
            CurrentSectorTime = 0;
            TotalTime = 0;
            LastLapTime = null;
            BestLapTime = null;
            BestLapNumber = null;
            LastSectorTime = null;
            LastSectorPreviousBest = null;
            Array.Clear(_bestSectorTimes, 0, _bestSectorTimes.Length);
            Array.Clear(_bestSectorLaps, 0, _bestSectorLaps.Length);
            _currentLapSplits.Clear();
            _lastLapSplits = Array.Empty<double>();
            FinalPosition = null;
            Result = null;
            IsFinished = false;
            IsDestroyed = false;
            IsRunning = true;
        }

        /// <summary>
        /// La nave ha quedado destruida: se acaba su carrera en este momento, como una abandonada.
        /// False si no estaba en marcha (no cambia nada).
        /// </summary>
        public bool Destroy()
        {
            if (!IsRunning)
                return false;

            IsRunning = false;
            IsDestroyed = true;
            return true;
        }

        /// <summary>Avanza el cronómetro. Pasar el delta de tiempo de cada frame, en segundos.</summary>
        public void Tick(double delta)
        {
            if (!IsRunning || delta <= 0)
                return;

            CurrentLapTime += delta;
            CurrentSectorTime += delta;
            TotalTime += delta;
        }

        /// <summary>
        /// Un paso de la carrera en marcha, con el detector ya actualizado: cronómetro, checkpoints y meta.
        /// </summary>
        public void Advance(LineCrossingDetector detector, IReadOnlyList<int> checkpointIndices, int finishIndex, double delta)
        {
            Tick(delta);

            for (int i = 0; i < checkpointIndices.Count; i++)
            {
                if (detector.Crossed(checkpointIndices[i]))
                    CheckpointCrossed(i);
            }

            if (detector.Crossed(finishIndex))
                FinishLineCrossed();
        }

        /// <summary>
        /// Registra el cruce de un checkpoint. Solo cuenta si es el siguiente
        /// en orden; cualquier otro se ignora. Completa el sector que termina ahí.
        /// </summary>
        public void CheckpointCrossed(int index)
        {
            if (!IsRunning || index != NextCheckpointIndex)
                return;

            int lap = CurrentLap;
            bool sectorIsBest = RegisterSector(index, lap, out double sectorTime);

            _currentLapSplits.Add(CurrentLapTime);
            NextCheckpointIndex++;

            CheckpointPassed?.Invoke(index);
            SectorCompleted?.Invoke(lap, index, sectorTime, sectorIsBest);
        }

        /// <summary>
        /// Registra el cruce de la meta. Solo completa el último sector y la vuelta
        /// si se han pasado todos los checkpoints en orden.
        /// </summary>
        public void FinishLineCrossed()
        {
            if (!IsRunning || NextCheckpointIndex < CheckpointCount)
                return;

            int completedLap = CurrentLap;
            int lastSector = CheckpointCount;
            bool sectorIsBest = RegisterSector(lastSector, completedLap, out double sectorTime);

            double lapTime = CurrentLapTime;
            bool lapIsBest = BestLapTime == null || lapTime < BestLapTime.Value;

            LastLapTime = lapTime;
            if (lapIsBest)
            {
                BestLapTime = lapTime;
                BestLapNumber = completedLap;
            }

            _lastLapSplits = _currentLapSplits.ToArray();
            _currentLapSplits.Clear();

            bool raceOver = HasLapLimit && completedLap >= TotalLaps;
            if (raceOver)
            {
                IsRunning = false;
                IsFinished = true;

                // Sin rivales, el jugador siempre llega el primero
                FinalPosition = 1;
                Result = BuildResult();
            }
            else
            {
                CurrentLap++;
                NextCheckpointIndex = 0;
                CurrentLapTime = 0;
            }

            SectorCompleted?.Invoke(completedLap, lastSector, sectorTime, sectorIsBest);
            LapCompleted?.Invoke(completedLap, lapTime, lapIsBest);

            if (raceOver)
                RaceFinished?.Invoke(TotalTime);
        }

        // Cierra el sector actual: guarda su tiempo, actualiza el mejor (y su vuelta) y reinicia el contador.
        // Con empate se queda el anterior.
        private bool RegisterSector(int sectorIndex, int lap, out double sectorTime)
        {
            sectorTime = CurrentSectorTime;
            LastSectorPreviousBest = _bestSectorTimes[sectorIndex];

            bool isBest = _bestSectorTimes[sectorIndex] == null || sectorTime < _bestSectorTimes[sectorIndex].Value;
            if (isBest)
            {
                _bestSectorTimes[sectorIndex] = sectorTime;
                _bestSectorLaps[sectorIndex] = lap;
            }

            LastSectorTime = sectorTime;
            CurrentSectorTime = 0;
            return isBest;
        }

        private RaceResult BuildResult()
        {
            var sectors = new SectorBest[SectorCount];
            for (int i = 0; i < SectorCount; i++)
                sectors[i] = new SectorBest(_bestSectorTimes[i] ?? 0, _bestSectorLaps[i] ?? 0);

            return new RaceResult(FinalPosition ?? 1, ParticipantCount, TotalTime,
                BestLapTime ?? 0, BestLapNumber ?? 0, Array.AsReadOnly(sectors), ShipName);
        }
    }
}
