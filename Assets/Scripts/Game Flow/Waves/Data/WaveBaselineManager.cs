/// Estimates expected wave performance and adjusts those estimates using completed waves.
/// TempoDirector requests scores before updating these averages. Use ResetToDefaults to clear learned
/// values.

using UnityEngine;

public struct WaveMetricScores
{
    public float roundTime;
    public float killCadence;
    public float timeToFirstDamage;
    public float movement;
    public float movementPercentage;
    public float damageTaken;
    public float damageDealt;
    public float points;

    public bool hasRoundTime;
    public bool hasKillCadence;
    public bool hasFirstDamage;
    public bool hasMovementSamples;
    public bool hasDamageTaken;
    public bool hasDamageDealt;
    public bool hasPoints;
}

public sealed class WaveBaselineManager : MonoBehaviour
{
    public static WaveBaselineManager Instance { get; private set; }

    [Header("Round 1 Reference Workload")]
    [SerializeField, Min(1)] private int roundOneDemonCount = 6;

    [SerializeField, Min(1f)] private float roundOneDemonHealth = 150f;

    [SerializeField, Min(0f)] private float roundOneDemonSwipeDamage = 50f;

    [SerializeField, Min(0.1f)] private float roundOneSpawnInterval = 2f;

    [SerializeField, Min(1)] private int roundOneMaximumActiveDemons = 4;

    [Header("Round 1 Performance Defaults")]
    [SerializeField, Min(1f)] private float roundOneExpectedDuration = 40f;

    [SerializeField, Min(0.1f)] private float roundOneExpectedKillCadence = 5f;

    [SerializeField, Min(0.1f)] private float expectedFirstDamageTime = 5f;

    [SerializeField, Range(0f, 100f)] private float expectedMovementPercentage = 60f;

    [SerializeField, Min(0f)] private float roundOneExpectedDamageTaken = 150f;

    [SerializeField, Min(0f)] private float maximumPointsPerRoundOneDemon = 210f;

    [Header("Workload Scaling")]
    [SerializeField, Range(0f, 1f)] private float healthWorkloadExponent = 0.5f;

    [SerializeField, Range(0f, 1f)] private float playerWorkloadExponent = 0.5f;

    [SerializeField, Range(0f, 1.5f)] private float damageExposureExponent = 0.75f;

    [SerializeField, Range(0f, 1.5f)] private float swipeDamageExponent = 0.75f;

    [Header("Learning")]
    [SerializeField, Range(0.01f, 1f)] private float learningRate = 0.20f;

    [SerializeField, Range(1f, 10f)] private float maximumObservedRatio = 4f;

    [Header("Learned Averages (runtime debug values)")]
    [SerializeField, Min(0.01f)] private float averageDurationRatio = 1f;

    [SerializeField, Min(0.01f)] private float averageKillCadenceRatio = 1f;

    [SerializeField, Min(0.01f)] private float averageFirstDamageRatio = 1f;

    [SerializeField, Min(0.01f)] private float averageDamageTakenRatio = 1f;

    [SerializeField, Range(0f, 100f)] private float averageMovementPercentage = 60f;

    [SerializeField, Min(0)] private int completedWavesLearned;

    public int CompletedWavesLearned => completedWavesLearned;
    public float AverageMovementPercentage => averageMovementPercentage;
    public float AverageDurationRatio => averageDurationRatio;
    public float AverageKillCadenceRatio => averageKillCadenceRatio;
    public float AverageFirstDamageRatio => averageFirstDamageRatio;
    public float AverageDamageTakenRatio => averageDamageTakenRatio;

    private bool initialized;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Multiple WaveBaselineManager instances detected. Destroying duplicate.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ResetToDefaults();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnValidate()
    {
        roundOneDemonCount = Mathf.Max(1, roundOneDemonCount);
        roundOneDemonHealth = Mathf.Max(1f, roundOneDemonHealth);
        roundOneSpawnInterval = Mathf.Max(0.1f, roundOneSpawnInterval);
        roundOneMaximumActiveDemons = Mathf.Max(1, roundOneMaximumActiveDemons);
        roundOneExpectedDuration = Mathf.Max(1f, roundOneExpectedDuration);
        roundOneExpectedDamageTaken = Mathf.Max(0f, roundOneExpectedDamageTaken);
        maximumPointsPerRoundOneDemon = Mathf.Max(0f, maximumPointsPerRoundOneDemon);
        roundOneExpectedKillCadence = Mathf.Max(0.1f, roundOneExpectedKillCadence);
        learningRate = Mathf.Clamp(learningRate, 0.01f, 1f);
        maximumObservedRatio = Mathf.Max(1f, maximumObservedRatio);
    }

    // Restore the starting estimates for a fresh run.
    public void ResetToDefaults()
    {
        averageDurationRatio = 1f;
        averageKillCadenceRatio = 1f;
        averageFirstDamageRatio = 1f;
        averageDamageTakenRatio = 1f;
        averageMovementPercentage = expectedMovementPercentage;
        completedWavesLearned = 0;
        initialized = true;
    }

    // Compare recorded performance with the expected values for this wave.
    public WaveMetricScores GetMetricScores(WavePerformanceSnapshot snapshot)
    {
        EnsureInitialized();

        WaveMetricScores scores = NeutralScores();
        if (snapshot == null)
            return scores;

        float expectedDuration = EstimateExpectedRoundDuration(snapshot);
        float expectedKillCadence = EstimateExpectedKillCadence(snapshot);
        float expectedDamageTaken = EstimateExpectedDamageTaken(snapshot);
        float expectedTotalEnemyHealth = EstimateExpectedTotalEnemyHealth(snapshot);
        float expectedMaximumPoints = EstimateExpectedMaximumPoints(snapshot);
        float expectedFirstHit = EstimateExpectedFirstDamageTime(snapshot);

        scores.hasRoundTime = snapshot.duration > 0f && expectedDuration > 0f;
        if (scores.hasRoundTime)
        {
            float normalizedDuration = SafeRatio(snapshot.duration, expectedDuration);
            scores.roundTime = ScoreLowerIsBetter(normalizedDuration, averageDurationRatio);
        }

        scores.hasKillCadence = snapshot.hasKillCadence && expectedKillCadence > 0f;
        if (scores.hasKillCadence)
        {
            float normalizedCadence = SafeRatio(
                snapshot.averageTimeBetweenKills,
                expectedKillCadence);

            scores.killCadence = ScoreLowerIsBetter(
                normalizedCadence,
                averageKillCadenceRatio);
        }

        // Until the first hit lands, show the elapsed wave time.
        float observedFirstHitTime = snapshot.hasFirstDamage
            ? snapshot.firstDamageTime
            : snapshot.duration;

        scores.hasFirstDamage = snapshot.hasFirstDamage;

        if (expectedFirstHit > 0f)
        {
            float normalizedFirstHit = SafeRatio(
                observedFirstHitTime,
                expectedFirstHit);

            scores.timeToFirstDamage = ScoreLowerIsBetter(
                normalizedFirstHit,
                averageFirstDamageRatio);
        }

        scores.hasMovementSamples = snapshot.activeCombatTime > 0f;
        if (scores.hasMovementSamples)
        {
            // Use the percentage of time spent moving as the score.
            float movementScore = Mathf.Clamp(
                snapshot.movementPercentage,
                0f,
                100f);

            scores.movement = movementScore;
            scores.movementPercentage = movementScore;
        }

        scores.hasDamageTaken = snapshot.duration >= 0f;
        if (scores.hasDamageTaken)
        {
            float learnedExpectedDamage = expectedDamageTaken * averageDamageTakenRatio;
            scores.damageTaken = ScoreDamageTaken(
                snapshot.damageTaken,
                learnedExpectedDamage);
        }

        scores.hasDamageDealt = expectedTotalEnemyHealth > 0f;
        if (scores.hasDamageDealt)
        {
            float damageCompletionRatio = SafeRatio(
                snapshot.damageDealt,
                expectedTotalEnemyHealth);

            scores.damageDealt = Mathf.Clamp01(damageCompletionRatio) * 100f;
        }

        scores.hasPoints = expectedMaximumPoints > 0f;
        if (scores.hasPoints)
        {
            float pointsOpportunityRatio = SafeRatio(
                snapshot.pointsEarned,
                expectedMaximumPoints);

            scores.points = Mathf.Clamp01(pointsOpportunityRatio) * 100f;
        }

        return scores;
    }

    // Update the estimates after scoring so the wave cannot change its own target.
    public void LearnFromCompletedWave(WavePerformanceSnapshot snapshot)
    {
        EnsureInitialized();
        if (snapshot == null)
            return;

        float expectedDuration = EstimateExpectedRoundDuration(snapshot);
        float expectedKillCadence = EstimateExpectedKillCadence(snapshot);
        float expectedDamageTaken = EstimateExpectedDamageTaken(snapshot);
        float expectedFirstHit = EstimateExpectedFirstDamageTime(snapshot);

        if (snapshot.duration > 0f && expectedDuration > 0f)
        {
            LearnRatio(
                ref averageDurationRatio,
                snapshot.duration / expectedDuration);
        }

        if (snapshot.hasKillCadence && expectedKillCadence > 0f)
        {
            LearnRatio(
                ref averageKillCadenceRatio,
                snapshot.averageTimeBetweenKills / expectedKillCadence);
        }

        if (snapshot.hasFirstDamage && expectedFirstHit > 0f)
        {
            LearnRatio(
                ref averageFirstDamageRatio,
                snapshot.firstDamageTime / expectedFirstHit);
        }

        if (snapshot.isComplete &&
            snapshot.damageTaken > 0f &&
            expectedDamageTaken > 0f)
        {
            LearnRatio(
                ref averageDamageTakenRatio,
                snapshot.damageTaken / expectedDamageTaken);
        }

        if (snapshot.activeCombatTime > 0f)
        {
            averageMovementPercentage = Mathf.Lerp(
                averageMovementPercentage,
                Mathf.Clamp(snapshot.movementPercentage, 0f, 100f),
                learningRate);
        }

        completedWavesLearned++;
    }

    // TIME ESTIMATES
    // Estimate how long the team should need for the planned wave workload.
    public float EstimateExpectedRoundDuration(WavePerformanceSnapshot snapshot)
    {
        if (snapshot == null)
            return roundOneExpectedDuration;

        int players = Mathf.Clamp(snapshot.playerCount, 1, 4);
        int demons = GetExpectedDemonCount(snapshot);
        float health = GetExpectedDemonHealth(snapshot);

        float healthRatio = Mathf.Max(
            0.01f,
            health / roundOneDemonHealth);

        float healthScale = Mathf.Pow(
            healthRatio,
            healthWorkloadExponent);

        float playerScale = Mathf.Pow(
            players,
            playerWorkloadExponent);

        float workloadDuration = roundOneExpectedDuration
            * (demons / (float)roundOneDemonCount)
            * healthScale
            / Mathf.Max(1f, playerScale);

        int batchSize = Mathf.Max(1, snapshot.configuredSpawnBatchLimit);
        int batchCount = Mathf.CeilToInt(demons / (float)batchSize);

        float spawnInterval = snapshot.configuredSpawnInterval > 0f
            ? snapshot.configuredSpawnInterval
            : roundOneSpawnInterval;

        float spawnScheduleDuration = Mathf.Max(0, batchCount - 1) * spawnInterval;

        return Mathf.Max(
            1f,
            Mathf.Max(workloadDuration, spawnScheduleDuration));
    }

    // Estimate the gap between kills for the current team and population.
    public float EstimateExpectedKillCadence(WavePerformanceSnapshot snapshot)
    {
        float health = GetExpectedDemonHealth(snapshot);
        float healthRatio = Mathf.Max(0.01f, health / roundOneDemonHealth);
        float healthScale = Mathf.Pow(healthRatio, healthWorkloadExponent);

        int players = Mathf.Clamp(snapshot.playerCount, 1, 4);
        int activeCap = GetExpectedActiveCap(snapshot);
        float activeCapPerPlayer = activeCap / (float)players;

        float targetAvailabilityScale = Mathf.Sqrt(
            roundOneMaximumActiveDemons / Mathf.Max(0.5f, activeCapPerPlayer));

        targetAvailabilityScale = Mathf.Clamp(targetAvailabilityScale, 0.5f, 2f);

        return Mathf.Max(
            0.1f,
            roundOneExpectedKillCadence * healthScale * targetAvailabilityScale);
    }

    // Estimate the time until the team first damages an enemy.
    private float EstimateExpectedFirstDamageTime(WavePerformanceSnapshot snapshot)
    {
        int players = Mathf.Clamp(snapshot.playerCount, 1, 4);
        return Mathf.Max(
            0.1f,
            expectedFirstDamageTime / Mathf.Sqrt(players));
    }

    // DAMAGE AND POINT ESTIMATES
    // Use the full wave workload so the same damage total keeps its score as time passes.
    private float EstimateExpectedDamageTaken(WavePerformanceSnapshot snapshot)
    {
        int players = Mathf.Clamp(snapshot.playerCount, 1, 4);
        int demons = GetExpectedDemonCount(snapshot);
        float demonHealth = GetExpectedDemonHealth(snapshot);

        float populationHealthRatio =
            (demons / (float)roundOneDemonCount) *
            Mathf.Max(0.01f, demonHealth / roundOneDemonHealth);

        float workloadScale = Mathf.Pow(
            Mathf.Max(0.1f, populationHealthRatio),
            damageExposureExponent);

        float swipeDamage = snapshot.configuredDemonSwipeDamage > 0f
            ? snapshot.configuredDemonSwipeDamage
            : roundOneDemonSwipeDamage;

        float swipeScale = roundOneDemonSwipeDamage > 0f
            ? Mathf.Pow(
                Mathf.Max(0.01f, swipeDamage / roundOneDemonSwipeDamage),
                swipeDamageExponent)
            : 1f;

        int activeCap = GetExpectedActiveCap(snapshot);
        float activeCapScale = Mathf.Sqrt(
            activeCap / (float)roundOneMaximumActiveDemons);

        return roundOneExpectedDamageTaken
            * players
            * workloadScale
            * swipeScale
            * activeCapScale;
    }

    // Estimate the total health the team needs to remove.
    private float EstimateExpectedTotalEnemyHealth(WavePerformanceSnapshot snapshot)
    {
        return GetExpectedDemonCount(snapshot) * GetExpectedDemonHealth(snapshot);
    }

    // Estimate the scoring opportunities available from the planned enemies.
    private float EstimateExpectedMaximumPoints(WavePerformanceSnapshot snapshot)
    {
        float health = GetExpectedDemonHealth(snapshot);
        float healthRatio = Mathf.Max(0.01f, health / roundOneDemonHealth);

        return maximumPointsPerRoundOneDemon
            * GetExpectedDemonCount(snapshot)
            * healthRatio;
    }

    // ROUND POPULATION AND HEALTH
    // Use the wave population to scale estimates for the amount of combat ahead.
    private int GetExpectedDemonCount(WavePerformanceSnapshot snapshot)
    {
        if (snapshot.configuredDemonCount > 0)
            return snapshot.configuredDemonCount;

        return Mathf.Max(
            1,
            roundOneDemonCount
            + (Mathf.Max(1, snapshot.roundNumber) - 1) * 2
            + (Mathf.Clamp(snapshot.playerCount, 1, 4) - 1) * 2);
    }

    private float GetExpectedDemonHealth(WavePerformanceSnapshot snapshot)
    {
        if (snapshot.configuredDemonHealth > 0f)
            return snapshot.configuredDemonHealth;

        int round = Mathf.Max(1, snapshot.roundNumber);

        if (round <= 9)
            return roundOneDemonHealth + (round - 1) * 100f;

        float roundNineHealth = roundOneDemonHealth + 8f * 100f;
        return roundNineHealth * Mathf.Pow(1.1f, round - 9);
    }

    // Use the simultaneous enemy limit when estimating pressure on the team.
    private int GetExpectedActiveCap(WavePerformanceSnapshot snapshot)
    {
        return snapshot.configuredMaximumActiveDemons > 0
            ? snapshot.configuredMaximumActiveDemons
            : roundOneMaximumActiveDemons;
    }

    // Adjust the learned ratio towards the latest observation.
    private void LearnRatio(ref float average, float observedRatio)
    {
        float minimum = 1f / maximumObservedRatio;
        float clamped = Mathf.Clamp(
            observedRatio,
            minimum,
            maximumObservedRatio);

        average = Mathf.Max(
            0.01f,
            Mathf.Lerp(average, clamped, learningRate));
    }

    // Guard against missing or zero reference values.
    private static float SafeRatio(float actual, float expected)
    {
        if (expected <= 0f)
            return 1f;

        return Mathf.Max(0f, actual) / expected;
    }

    // METRIC SCORING
    // Award full marks for taking no damage and reduce the score as damage rises above the estimate.
    private static float ScoreDamageTaken(float actualDamage, float expectedDamage)
    {
        actualDamage = Mathf.Max(0f, actualDamage);

        if (actualDamage <= 0f)
            return 100f;

        if (expectedDamage <= 0f)
            return 0f;

        float ratio = actualDamage / expectedDamage;

        if (ratio < 1f)
        {
            return Mathf.Lerp(
                100f,
                50f,
                Mathf.Clamp01(ratio));
        }

        return Mathf.Lerp(
            49f,
            0f,
            Mathf.Clamp01(ratio - 1f));
    }

    // Give a higher score when the measured value falls below the estimate.
    private static float ScoreLowerIsBetter(float actualRatio, float averageRatio)
    {
        if (averageRatio <= 0f)
            return 50f;

        return Mathf.Clamp(
            100f - (Mathf.Max(0f, actualRatio) / averageRatio) * 50f,
            0f,
            100f);
    }

    // Use neutral scores when a comparison is unavailable.
    private static WaveMetricScores NeutralScores()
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

    private void EnsureInitialized()
    {
        if (!initialized)
            ResetToDefaults();
    }
}
