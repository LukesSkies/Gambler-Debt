/// Scores completed waves and uses team performance to set the break between waves.
/// WavePerformanceRecorder signals completion. WaveBaselineManager supplies the comparisons and learns
/// after scoring.

using UnityEngine;

public sealed class TempoDirector : MonoBehaviour
{
    public static TempoDirector Instance { get; private set; }

    [Header("References")]
    [SerializeField] private WaveBaselineManager baselineManager;

    [SerializeField] private WavePerformanceRecorder recorder;

    [Header("Intermission (seconds)")]
    [SerializeField, Min(0f)] private float minimumIntermission = 5f;

    [SerializeField, Min(0f)] private float defaultIntermission = 12f;

    [SerializeField, Min(0f)] private float maximumIntermission = 25f;

    [Header("Score Smoothing")]
    [SerializeField] private bool useScoreSmoothing = true;

    [Range(0f, 1f)]
    [SerializeField] private float previousScoreInfluence = 0.25f;

    [Header("Latest Results (debug values)")]
    [SerializeField, Range(0f, 100f)] private float tempoScore = 50f;

    [SerializeField, Min(0f)] private float nextIntermissionSeconds = 12f;

    [SerializeField, Min(0f)] private float lastExpectedRoundDuration;

    [SerializeField, Min(0f)] private float lastExpectedKillCadence;

    [SerializeField, Min(0)] private int completedWavesEvaluated;

    private float previousSmoothedScore = 50f;
    private bool hasPreviousScore;

    private WavePerformanceRecorder subscribedRecorder;

    public float TempoScore => tempoScore;

    public float SpawnVarietyMultiplier => Mathf.Lerp(0.75f, 1.15f, Mathf.Clamp01(tempoScore / 100f));

    public float NextIntermissionSeconds => nextIntermissionSeconds;
    public float LastExpectedRoundDuration => lastExpectedRoundDuration;
    public float LastExpectedKillCadence => lastExpectedKillCadence;
    public int CompletedWavesEvaluated => completedWavesEvaluated;
    public WaveBaselineManager BaselineManager => baselineManager;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Multiple TempoDirector instances detected. Destroying duplicate.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        FindBaselineManager();
    }

    private void OnEnable()
    {
        FindBaselineManager();
        SubscribeToRecorder();
    }

    private void Start()
    {
        FindBaselineManager();
        SubscribeToRecorder();
    }

    // Retry missing references if the wave systems load later.
    private void Update()
    {
        if (baselineManager == null)
            FindBaselineManager();

        if (subscribedRecorder == null)
            SubscribeToRecorder();
    }

    private void OnDisable()
    {
        UnsubscribeFromRecorder();
    }

    private void OnDestroy()
    {
        UnsubscribeFromRecorder();

        if (Instance == this)
            Instance = null;
    }

    private void OnValidate()
    {
        minimumIntermission = Mathf.Max(0f, minimumIntermission);
        maximumIntermission = Mathf.Max(minimumIntermission, maximumIntermission);
        defaultIntermission = Mathf.Clamp(
            defaultIntermission,
            minimumIntermission,
            maximumIntermission);

        previousScoreInfluence = Mathf.Clamp01(previousScoreInfluence);
    }

    private void FindBaselineManager()
    {
        if (baselineManager == null)
        {
            baselineManager = WaveBaselineManager.Instance != null
                ? WaveBaselineManager.Instance
                : FindFirstObjectByType<WaveBaselineManager>();
        }
    }

    // Listen for completed waves so each result is evaluated once.
    private void SubscribeToRecorder()
    {
        if (recorder == null)
        {
            recorder = WavePerformanceRecorder.Instance != null
                ? WavePerformanceRecorder.Instance
                : FindFirstObjectByType<WavePerformanceRecorder>();
        }

        if (recorder == null || recorder == subscribedRecorder)
            return;

        UnsubscribeFromRecorder();
        subscribedRecorder = recorder;
        subscribedRecorder.WaveCompleted += EvaluateCompletedWave;
    }

    // Detach from the same recorder instance even if a scene change replaced the singleton.
    private void UnsubscribeFromRecorder()
    {
        if (subscribedRecorder != null)
            subscribedRecorder.WaveCompleted -= EvaluateCompletedWave;

        subscribedRecorder = null;
    }

    // PERFORMANCE SCORING
    // Ask the baseline manager for the current comparisons without committing a new tempo score.
    public WaveMetricScores GetMetricScores(WavePerformanceSnapshot snapshot)
    {
        FindBaselineManager();

        if (baselineManager != null)
            return baselineManager.GetMetricScores(snapshot);

        return CreateNeutralScores();
    }

    // Combine the recorded metrics and smooth the result across waves.
    public void EvaluateCompletedWave(WavePerformanceSnapshot snapshot)
    {
        if (snapshot == null)
            return;

        FindBaselineManager();

        if (baselineManager == null)
        {
            Debug.LogWarning("TempoDirector cannot evaluate the wave because WaveBaselineManager is missing.");
            return;
        }

        lastExpectedRoundDuration = baselineManager.EstimateExpectedRoundDuration(snapshot);
        lastExpectedKillCadence = baselineManager.EstimateExpectedKillCadence(snapshot);

        WaveMetricScores metrics = baselineManager.GetMetricScores(snapshot);

        float weightedScore = 0f;
        float totalWeight = 0f;

        AddMetric(metrics.roundTime, 0.25f, ref weightedScore, ref totalWeight, metrics.hasRoundTime);
        AddMetric(metrics.killCadence, 0.30f, ref weightedScore, ref totalWeight, metrics.hasKillCadence);
        AddMetric(metrics.timeToFirstDamage, 0.05f, ref weightedScore, ref totalWeight, metrics.hasFirstDamage);
        AddMetric(metrics.movementPercentage, 0.05f, ref weightedScore, ref totalWeight, metrics.hasMovementSamples);
        AddMetric(metrics.damageTaken, 0.15f, ref weightedScore, ref totalWeight, metrics.hasDamageTaken);
        AddMetric(metrics.damageDealt, 0.10f, ref weightedScore, ref totalWeight, metrics.hasDamageDealt);
        AddMetric(metrics.points, 0.10f, ref weightedScore, ref totalWeight, metrics.hasPoints);

        // Only include available metrics in the average. Use a neutral score if none are available.
        float rawScore = totalWeight > 0f
            ? weightedScore / totalWeight
            : 50f;

        rawScore = Mathf.Clamp(rawScore, 0f, 100f);

        tempoScore = useScoreSmoothing && hasPreviousScore
            ? Mathf.Lerp(rawScore, previousSmoothedScore, previousScoreInfluence)
            : rawScore;

        previousSmoothedScore = tempoScore;
        hasPreviousScore = true;

        nextIntermissionSeconds = CalculateIntermission(tempoScore);
        completedWavesEvaluated++;

        // Score this wave before letting it change the next wave's targets.
        baselineManager.LearnFromCompletedWave(snapshot);

        Debug.Log(
            $"Tempo Director: Round {snapshot.roundNumber} complete. " +
            $"Duration score {metrics.roundTime:F0}, " +
            $"per-player kill cadence {(metrics.hasKillCadence ? metrics.killCadence.ToString("F0") : "n/a")}, " +
            $"first damage {(metrics.hasFirstDamage ? metrics.timeToFirstDamage.ToString("F0") : "n/a")}, " +
            $"damage taken {metrics.damageTaken:F0}, damage dealt {metrics.damageDealt:F0}, points {metrics.points:F0}, " +
            $"overall {tempoScore:F1}/100; next intermission {nextIntermissionSeconds:F1}s; " +
            $"baseline waves learned {baselineManager.CompletedWavesLearned}.");
    }

    // Use the tempo score to set the time before the next wave.
    private float CalculateIntermission(float score)
    {
        if (score < 50f)
        {
            float t = Mathf.InverseLerp(0f, 50f, score);
            return Mathf.Lerp(maximumIntermission, defaultIntermission, t);
        }

        float highT = Mathf.InverseLerp(50f, 100f, score);
        return Mathf.Lerp(defaultIntermission, minimumIntermission, highT);
    }

    // Clear the previous run's score history.
    public void ResetForNewRun()
    {
        FindBaselineManager();

        if (baselineManager != null)
            baselineManager.ResetToDefaults();

        tempoScore = 50f;
        nextIntermissionSeconds = defaultIntermission;
        lastExpectedRoundDuration = 0f;
        lastExpectedKillCadence = 0f;
        completedWavesEvaluated = 0;
        previousSmoothedScore = 50f;
        hasPreviousScore = false;
    }

    // Include this metric according to its configured weight.
    private static void AddMetric(
        float score,
        float weight,
        ref float weightedScore,
        ref float totalWeight,
        bool available)
    {
        if (!available || weight <= 0f)
            return;

        weightedScore += Mathf.Clamp(score, 0f, 100f) * weight;
        totalWeight += weight;
    }

    private static WaveMetricScores CreateNeutralScores()
    {
        return new WaveMetricScores
        {
            roundTime = 50f,
            killCadence = 50f,
            timeToFirstDamage = 50f,
            movement = 50f,
            movementPercentage = 50f,
            damageTaken = 50f,
            damageDealt = 50f,
            points = 50f
        };
    }
}