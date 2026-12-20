/// Records combat, movement and points during a wave and builds a summary for scoring.
/// Enemy and player bridges submit events. TempoDirector uses the completed snapshot to evaluate
/// performance.

using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class WavePerformanceRecorder : MonoBehaviour
{
    public static WavePerformanceRecorder Instance { get; private set; }

    [Header("Live Wave Statistics (read-only during play)")]
    [SerializeField] private int currentRound;
    [SerializeField, Range(1, 4)] private int playerCount = 1;
    [SerializeField] private float damageDealt;
    [SerializeField] private float damageTaken;
    [SerializeField] private int pointsEarned;

    private float waveStartTime;
    private float waveEndTime;
    private float accumulatedMovementTime;
    private float movementSampleTime;

    private bool hasStarted;
    private bool hasEnded;
    private bool hasFirstDamage;
    private float firstDamageTime;

    private sealed class PlayerKillHistory
    {
        public bool hasKill;
        public float lastKillElapsedTime;
        public float intervalSum;
        public int intervalCount;
    }

    private readonly Dictionary<int, PlayerKillHistory> playerKillHistory = new Dictionary<int, PlayerKillHistory>();
    private int killIntervalCount;

    private int configuredDemonCount;
    private float configuredDemonHealth;
    private float configuredSpawnInterval;
    private int configuredSpawnBatchLimit;
    private int configuredMaximumActiveDemons;
    private float configuredDemonSwipeDamage;

    public event Action<WavePerformanceSnapshot> WaveCompleted;

    public int CurrentRound => currentRound;
    public int PlayerCount => playerCount;
    public float DamageDealt => damageDealt;
    public float DamageTaken => damageTaken;
    public int PointsEarned => pointsEarned;

    public bool HasStarted => hasStarted;
    public bool HasEnded => hasEnded;
    public bool HasMovementSamples => movementSampleTime > 0f;
    public bool HasFirstDamage => hasFirstDamage;
    public float FirstDamageTime => firstDamageTime;

    public float MovementTime => playerCount > 0 ? accumulatedMovementTime / playerCount : 0f;

    public float ActiveCombatTime => movementSampleTime;

    public bool HasKillCadence => killIntervalCount > 0;

    public float AverageTimeBetweenKills
    {
        get
        {
            float sumOfPlayerAverages = 0f;
            int playersWithCadence = 0;

            foreach (PlayerKillHistory history in playerKillHistory.Values)
            {
                if (history.intervalCount <= 0)
                    continue;

                sumOfPlayerAverages += history.intervalSum / history.intervalCount;
                playersWithCadence++;
            }

            return playersWithCadence > 0 ? sumOfPlayerAverages / playersWithCadence : 0f;
        }
    }

    public float ElapsedTime
    {
        get
        {
            if (!hasStarted)
                return 0f;

            float endTime = hasEnded ? waveEndTime : Time.time;
            return Mathf.Max(0f, endTime - waveStartTime);
        }
    }

    public float MovementPercentage => ElapsedTime > 0f
        ? Mathf.Clamp(accumulatedMovementTime / (ElapsedTime * Mathf.Max(1, playerCount)) * 100f, 0f, 100f)
        : 0f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Multiple WavePerformanceRecorder instances detected. Destroying duplicate.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // Start a fresh set of measurements for this wave.
    public void BeginWave(WaveConfiguration configuration)
    {
        if (configuration == null)
        {
            Debug.LogError("WavePerformanceRecorder.BeginWave received a null WaveConfiguration.");
            return;
        }

        BeginWave(
            configuration.roundNumber,
            configuration.playerCount,
            configuration.totalDemonCount,
            configuration.baseDemonHealth,
            configuration.spawnInterval,
            configuration.spawnBatchLimit,
            configuration.maximumActiveDemons,
            configuration.baseDemonSwipeDamage);
    }

    // Reset the timers, kill history and damage totals before recording the new round.
    public void BeginWave(
        int roundNumber,
        int activePlayerCount = 1,
        int demonCount = 0,
        float demonHealth = 150f,
        float spawnInterval = 2f,
        int spawnBatchLimit = 1,
        int maximumActiveDemons = 0,
        float demonSwipeDamage = 0f)
    {
        if (hasStarted && !hasEnded)
        {
            Debug.LogWarning(
                $"Starting Round {roundNumber} while Round {currentRound} is still being recorded. " +
                "The previous recording will be discarded.");
        }

        currentRound = Mathf.Max(1, roundNumber);
        playerCount = Mathf.Clamp(activePlayerCount, 1, 4);
        configuredDemonCount = Mathf.Max(0, demonCount);
        configuredDemonHealth = demonCount > 0 ? Mathf.Max(1f, demonHealth) : 0f;
        configuredSpawnInterval = Mathf.Max(0f, spawnInterval);
        configuredSpawnBatchLimit = Mathf.Max(1, spawnBatchLimit);
        configuredMaximumActiveDemons = Mathf.Max(0, maximumActiveDemons);
        configuredDemonSwipeDamage = Mathf.Max(0f, demonSwipeDamage);

        damageDealt = 0f;
        damageTaken = 0f;
        pointsEarned = 0;
        accumulatedMovementTime = 0f;
        movementSampleTime = 0f;
        hasFirstDamage = false;
        firstDamageTime = 0f;

        playerKillHistory.Clear();
        killIntervalCount = 0;

        waveStartTime = Time.time;
        waveEndTime = waveStartTime;
        hasStarted = true;
        hasEnded = false;

        Debug.Log($"Recorder: Round {currentRound} started for {playerCount} player(s).");
    }

    // COMBAT EVENTS
    // Accumulate damage and keep the time of the first successful hit for wave scoring.
    public void RecordDamageDealt(int playerId, float actualDamage)
    {
        if (!CanRecord() || actualDamage <= 0f)
            return;

        damageDealt += actualDamage;
        if (!hasFirstDamage)
        {
            hasFirstDamage = true;
            firstDamageTime = ElapsedTime;
        }
    }

    public void RecordDamageDealt(float actualDamage) => RecordDamageDealt(0, actualDamage);

    // Track incoming damage separately from damage dealt.
    public void RecordDamageTaken(float actualDamage)
    {
        if (!CanRecord() || actualDamage <= 0f)
            return;

        damageTaken += actualDamage;
    }

    // Record when enemies die so the director can measure the pace of kills.
    public void RecordKill(int playerId)
    {
        if (!CanRecord())
            return;

        float elapsedAtKill = ElapsedTime;
        if (!playerKillHistory.TryGetValue(playerId, out PlayerKillHistory history))
        {
            history = new PlayerKillHistory();
            playerKillHistory.Add(playerId, history);
        }

        if (history.hasKill)
        {
            float interval = Mathf.Max(0f, elapsedAtKill - history.lastKillElapsedTime);
            history.intervalSum += interval;
            history.intervalCount++;
            killIntervalCount++;
        }

        history.hasKill = true;
        history.lastKillElapsedTime = elapsedAtKill;
    }

    public void RecordKill() => RecordKill(0);

    // POINTS AND MOVEMENT
    // Count gains during the active wave so purchases do not reduce the earned total.
    public void RecordPointsEarned(int points)
    {
        if (!CanRecord() || points <= 0)
            return;

        pointsEarned += points;
    }

    // Accumulate both moving and observed time so stationary frames count in the percentage.
    public void RecordMovement(bool isMoving, float deltaTime)
    {
        if (!CanRecord() || deltaTime <= 0f)
            return;

        movementSampleTime += deltaTime;
        if (isMoving)
            accumulatedMovementTime += deltaTime;
    }

    // Finish the wave and publish its results to listeners.
    public void EndWave()
    {
        if (!CanRecord())
            return;

        waveEndTime = Time.time;
        hasEnded = true;
        WavePerformanceSnapshot snapshot = BuildSnapshot();

        Debug.Log(
            $"Round {currentRound} recorded: {snapshot.duration:F1}s, " +
            $"average per-player kill cadence: {FormatKillTime(snapshot)}, " +
            $"damage taken: {snapshot.damageTaken:F0}, points: {snapshot.pointsEarned}.");

        WaveCompleted?.Invoke(snapshot);
    }

    // Read the current totals without ending the wave.
    public WavePerformanceSnapshot GetCurrentSnapshot()
    {
        if (!hasStarted)
            return null;

        return BuildSnapshot();
    }

    // WAVE SUMMARY
    // Combine totals and kill timings into the values consumed by the debug UI and tempo director.
    private WavePerformanceSnapshot BuildSnapshot()
    {
        return new WavePerformanceSnapshot
        {
            roundNumber = currentRound,
            playerCount = playerCount,
            duration = ElapsedTime,
            isComplete = hasEnded,
            damageDealt = damageDealt,
            damageTaken = damageTaken,
            pointsEarned = pointsEarned,
            hasFirstDamage = hasFirstDamage,
            firstDamageTime = firstDamageTime,
            hasKillCadence = HasKillCadence,
            averageTimeBetweenKills = AverageTimeBetweenKills,
            movementTime = MovementTime,
            activeCombatTime = movementSampleTime,
            movementPercentage = MovementPercentage,
            configuredDemonCount = configuredDemonCount,
            configuredDemonHealth = configuredDemonHealth,
            configuredSpawnInterval = configuredSpawnInterval,
            configuredSpawnBatchLimit = configuredSpawnBatchLimit,
            configuredMaximumActiveDemons = configuredMaximumActiveDemons,
            configuredDemonSwipeDamage = configuredDemonSwipeDamage
        };
    }

    public void BeginNextWave() => BeginWave(currentRound + 1, playerCount);

    // Check whether the recorder is accepting events.
    private bool CanRecord() => hasStarted && !hasEnded;

    private static string FormatKillTime(WavePerformanceSnapshot snapshot)
    {
        return snapshot.hasKillCadence
            ? $"{snapshot.averageTimeBetweenKills:F2}s"
            : "not enough per-player kill intervals";
    }
}

[Serializable]
// Group the measurements read by the scoring system and debug displays.
public sealed class WavePerformanceSnapshot
{
    public int roundNumber;
    public int playerCount;
    public float duration;
    public bool isComplete;

    public float damageDealt;
    public float damageTaken;
    public int pointsEarned;

    public bool hasFirstDamage;
    public float firstDamageTime;

    public bool hasKillCadence;
    public float averageTimeBetweenKills;

    public float movementTime;
    public float activeCombatTime;
    public float movementPercentage;

    public int configuredDemonCount;
    public float configuredDemonHealth;
    public float configuredSpawnInterval;
    public int configuredSpawnBatchLimit;
    public int configuredMaximumActiveDemons;
    public float configuredDemonSwipeDamage;
}
