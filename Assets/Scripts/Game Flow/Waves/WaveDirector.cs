/// Plans each wave's population, enemy health and spawn pace from the round and team performance.
/// WaveManager requests the plan. WaveSpawner uses its counts, timing and movement mix to place enemies.

using System;
using UnityEngine;

public enum WaveAdaptationProfile
{
    Sweeper,
    Baseline,
    BreathingRoom
}

[Serializable]
// Store the settings the spawner needs to run one wave.
public class WaveConfiguration
{
    [Header("Wave")]
    public int roundNumber;
    public int playerCount;
    public int totalDemonCount;
    public int maximumActiveDemons;

    [Header("Population Scaling")]
    public int baselineTotalDemonCount;
    public int populationGrowthBonusDemons;
    public float populationGrowthMultiplier = 1f;

    [Header("Spawning")]
    public float spawnInterval;
    public int spawnBatchLimit;
    public float spawnRetryInterval;

    [Header("Map Spawn Point Selection")]
    public float maximumSpawnDistance = 28f;
    public float spawnPointCooldownSeconds = 4f;
    public float barrierSpawnWeight = 1.5f;
    public float groundRiserSpawnWeight = 0.85f;
    public float fogWalkInSpawnWeight = 0.85f;
    public float dropInSpawnWeight = 0.75f;
    public float tempoSpawnVarietyMultiplier = 1f;
    [Tooltip("Maximum adjacent-zone hops WaveSpawner may search when the player's current zone lacks enough ready spawn points. 0 means unlimited through the configured zone graph.")]
    public int maximumAdjacentZoneExpansionDepth = 0;

    [Header("Demon Health and Attack Damage")]
    public float baseDemonHealth;
    public float baseDemonSwipeDamage;

    [Header("Demon Composition")]
    [Range(0, 100)] public int walkerPercentage;
    [Range(0, 100)] public int joggerPercentage;
    [Range(0, 100)] public int runnerPercentage;

    [Header("Adaptation (debug only)")]
    public WaveAdaptationProfile adaptationProfile;
    [Range(0f, 100f)] public float performanceScore;
}

public sealed class WaveDirector : MonoBehaviour
{
    public static WaveDirector Instance { get; private set; }

    public event Action<WaveConfiguration> ConfigurationChanged;

    [Header("References")]
    [SerializeField] private TempoDirector tempoDirector;

    [Header("Preview Defaults")]
    [SerializeField, Min(1)] private int firstRoundToPreview = 1;
    [SerializeField, Range(1, 4)] private int defaultPlayerCount = 1;

    [Header("Population Baseline")]
    [Tooltip("Solo Round 1 population.")]
    [SerializeField, Min(1)] private int roundOneDemonCount = 6;
    [Tooltip("Base number added to the wave population per round after Round 1, before adaptation.")]
    [SerializeField, Min(0)] private int additionalDemonsPerRound = 2;
    [Tooltip("Fixed population allowance for each active player after the first. Tune from co-op playtests.")]
    [SerializeField, Min(0)] private int additionalDemonsPerExtraPlayer = 2;

    [Header("Adaptive Population Growth")]
    [Tooltip("At a Tempo Score of 0, use this proportion of normal round-to-round population growth.")]
    [SerializeField, Range(0.25f, 1f)] private float minimumPopulationGrowthMultiplier = 0.75f;
    [Tooltip("At a Tempo Score of 100, use this proportion of normal round-to-round population growth.")]
    [SerializeField, Range(1f, 2f)] private float maximumPopulationGrowthMultiplier = 1.35f;

    [Header("Active Demon Cap")]
    [SerializeField, Min(1)] private int baseActiveDemonCap = 4;
    [SerializeField, Min(0)] private int extraActiveCapPerPlayer = 2;
    [SerializeField, Min(1)] private int absoluteMaximumActiveDemons = 12;

    [Header("Spawn Timing")]
    [Tooltip("Round 1 gap between spawn batches, in seconds.")]
    [SerializeField, Min(0.1f)] private float roundOneSpawnInterval = 2f;
    [Tooltip("Compound reduction each round. 0.05 means multiply the previous interval by 0.95.")]
    [SerializeField, Range(0f, 0.5f)] private float spawnIntervalReductionPerRound = 0.05f;
    [Tooltip("The interval must never fall below this value, even at high rounds or with adaptation.")]
    [SerializeField, Min(0.1f)] private float minimumSpawnInterval = 0.4f;
    [SerializeField, Min(0.1f)] private float spawnRetryInterval = 1f;

    [Header("Map Spawn Point Selection")]
    [Tooltip("Spawn nodes must be within this distance of at least one living player.")]
    [SerializeField, Min(1f)] private float maximumSpawnDistance = 28f;
    [Tooltip("Minimum delay before an individual spawn node can be selected again.")]
    [SerializeField, Min(0f)] private float spawnPointCooldownSeconds = 4f;
    [Tooltip("Per-node weight for barrier/window spawners. Keep this higher than every special spawn type.")]
    [SerializeField, Min(0f)] private float barrierSpawnWeight = 1.5f;
    [Tooltip("Per-node weight for enemies rising out of the ground.")]
    [SerializeField, Min(0f)] private float groundRiserSpawnWeight = 0.85f;
    [Tooltip("Per-node weight for enemies walking in from fog or map edges.")]
    [SerializeField, Min(0f)] private float fogWalkInSpawnWeight = 0.85f;
    [Tooltip("Per-node weight for enemies dropping into the map from above.")]
    [SerializeField, Min(0f)] private float dropInSpawnWeight = 0.75f;

    [Header("Zone Spawn Expansion")]
    [Tooltip("Maximum number of adjacent-zone hops to search when local spawn points cannot fill the active enemy capacity. Set to 0 to search all connected zones until enough points are found.")]
    [SerializeField, Min(0)] private int maximumAdjacentZoneExpansionDepth = 0;

    [Header("Spawn Batch Limits")]
    [SerializeField, Min(1)] private int baselineSpawnBatchLimit = 1;
    [SerializeField, Min(1)] private int sweeperSpawnBatchLimit = 2;
    [SerializeField, Min(1)] private int breathingRoomSpawnBatchLimit = 1;

    [Header("Health Progression")]
    [SerializeField, Min(1f)] private float roundOneDemonHealth = 150f;
    [Tooltip("Flat health added each round up to and including Round 9.")]
    [SerializeField, Min(0f)] private float healthIncreasePerRound = 100f;
    [Tooltip("Compound health increase from Round 10 onward. 0.1 means 10% per round.")]
    [SerializeField, Range(0f, 1f)] private float healthIncreasePercentageFromRound10 = 0.10f;

    [Header("Attack Damage Baseline")]
    [Tooltip("Damage from one standard demon swipe. It stays constant unless a separate damage-scaling rule is authored.")]
    [SerializeField, Min(0f)] private float demonSwipeDamage = 50f;

    [Header("Adaptation Thresholds")]
    [Tooltip("Scores below this use the Breathing Room profile; score 50 remains normal population growth.")]
    [SerializeField, Range(0f, 50f)] private float breathingRoomThreshold = 40f;
    [Tooltip("Scores above this use the Sweeper profile.")]
    [SerializeField, Range(50f, 100f)] private float sweeperThreshold = 60f;

    [Header("Sweeper Adjustments")]
    [Tooltip("Maximum spawn interval reduction at a score of 100.")]
    [SerializeField, Range(0f, 0.8f)] private float maximumSweeperIntervalReduction = 0.40f;
    [Tooltip("Maximum proportional increase to the active demon cap.")]
    [SerializeField, Range(0f, 1f)] private float maximumSweeperCapIncrease = 0.20f;

    [Header("Breathing Room Adjustments")]
    [Tooltip("Maximum proportional increase to the baseline spawn interval at a score of 0.")]
    [SerializeField, Range(0f, 2f)] private float maximumBreathingRoomIntervalIncrease = 0.25f;
    [Tooltip("Maximum proportional reduction to the active demon cap at a score of 0.")]
    [SerializeField, Range(0f, 0.8f)] private float maximumBreathingRoomCapReduction = 0.20f;

    [Header("Composition Unlocks")]
    [Tooltip("Joggers may be selected from this round onward.")]
    [SerializeField, Min(1)] private int joggerUnlockRound = 3;
    [Tooltip("Runners may be selected from this round onward. Performance never bypasses this unlock.")]
    [SerializeField, Min(1)] private int runnerUnlockRound = 5;

    [Header("Current Configuration (debug)")]
    [SerializeField] private WaveConfiguration currentConfiguration;

    public WaveConfiguration CurrentConfiguration => currentConfiguration;
    public int DefaultPlayerCount => defaultPlayerCount;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Multiple WaveDirector instances detected. Destroying duplicate.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        if (tempoDirector == null)
            tempoDirector = TempoDirector.Instance != null
                ? TempoDirector.Instance
                : FindFirstObjectByType<TempoDirector>();

        PreviewWave(firstRoundToPreview, defaultPlayerCount);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnValidate()
    {
        roundOneDemonCount = Mathf.Max(1, roundOneDemonCount);
        additionalDemonsPerRound = Mathf.Max(0, additionalDemonsPerRound);
        absoluteMaximumActiveDemons = Mathf.Max(1, absoluteMaximumActiveDemons);
        minimumSpawnInterval = Mathf.Max(0.1f, minimumSpawnInterval);
        roundOneSpawnInterval = Mathf.Max(minimumSpawnInterval, roundOneSpawnInterval);
        maximumSpawnDistance = Mathf.Max(1f, maximumSpawnDistance);
        spawnPointCooldownSeconds = Mathf.Max(0f, spawnPointCooldownSeconds);
        barrierSpawnWeight = Mathf.Max(0f, barrierSpawnWeight);
        groundRiserSpawnWeight = Mathf.Max(0f, groundRiserSpawnWeight);
        fogWalkInSpawnWeight = Mathf.Max(0f, fogWalkInSpawnWeight);
        dropInSpawnWeight = Mathf.Max(0f, dropInSpawnWeight);
        maximumAdjacentZoneExpansionDepth = Mathf.Max(0, maximumAdjacentZoneExpansionDepth);
        breathingRoomThreshold = Mathf.Clamp(breathingRoomThreshold, 0f, 50f);
        sweeperThreshold = Mathf.Clamp(sweeperThreshold, 50f, 100f);
        maximumPopulationGrowthMultiplier = Mathf.Max(1f, maximumPopulationGrowthMultiplier);
        minimumPopulationGrowthMultiplier = Mathf.Min(1f, minimumPopulationGrowthMultiplier);
        runnerUnlockRound = Mathf.Max(joggerUnlockRound, runnerUnlockRound);
    }

    // Calculate a preview without committing it as the active wave.
    public WaveConfiguration PreviewWave(int roundNumber, int playerCount)
    {
        roundNumber = Mathf.Max(1, roundNumber);
        playerCount = Mathf.Clamp(playerCount, 1, 4);

        if (tempoDirector == null)
        {
            tempoDirector = TempoDirector.Instance;
            if (tempoDirector == null)
                tempoDirector = FindFirstObjectByType<TempoDirector>();
        }

        float performanceScore = tempoDirector != null ? tempoDirector.TempoScore : 50f;

        currentConfiguration = CreateConfiguration(roundNumber, playerCount, performanceScore);
        ConfigurationChanged?.Invoke(currentConfiguration);

        Debug.Log(
            $"Wave Director prepared Round {roundNumber}: " +
            $"{currentConfiguration.totalDemonCount} demons, " +
            $"cap {currentConfiguration.maximumActiveDemons}, " +
            $"interval {currentConfiguration.spawnInterval:F2}s, " +
            $"health {currentConfiguration.baseDemonHealth:F0}, " +
            $"swipe damage {currentConfiguration.baseDemonSwipeDamage:F0}, " +
            $"growth {currentConfiguration.populationGrowthMultiplier:F2}x, " +
            $"profile {currentConfiguration.adaptationProfile}."
        );

        return currentConfiguration;
    }

    // WAVE PLAN
    // Combine the round baseline, player count and tempo profile into a plan the spawner can execute.
    public WaveConfiguration CreateConfiguration(int roundNumber, int playerCount, float performanceScore)
    {
        roundNumber = Mathf.Max(1, roundNumber);
        playerCount = Mathf.Clamp(playerCount, 1, 4);
        performanceScore = Mathf.Clamp(performanceScore, 0f, 100f);

        WaveAdaptationProfile profile = GetAdaptationProfile(performanceScore);
        float growthMultiplier = CalculatePopulationGrowthMultiplier(performanceScore);

        WaveConfiguration config = new WaveConfiguration
        {
            roundNumber = roundNumber,
            playerCount = playerCount,
            performanceScore = performanceScore,
            adaptationProfile = profile,
            populationGrowthMultiplier = growthMultiplier,
            baseDemonHealth = CalculateDemonHealth(roundNumber),
            baseDemonSwipeDamage = demonSwipeDamage,
            spawnRetryInterval = spawnRetryInterval,
            maximumSpawnDistance = maximumSpawnDistance,
            spawnPointCooldownSeconds = spawnPointCooldownSeconds,
            barrierSpawnWeight = barrierSpawnWeight,
            groundRiserSpawnWeight = groundRiserSpawnWeight,
            fogWalkInSpawnWeight = fogWalkInSpawnWeight,
            dropInSpawnWeight = dropInSpawnWeight,
            tempoSpawnVarietyMultiplier = tempoDirector != null ? tempoDirector.SpawnVarietyMultiplier : 1f,
            maximumAdjacentZoneExpansionDepth = maximumAdjacentZoneExpansionDepth
        };

        int playerAllowance = (playerCount - 1) * additionalDemonsPerExtraPlayer;
        int baselineRoundGrowth = Mathf.RoundToInt((roundNumber - 1) * additionalDemonsPerRound);
        int adaptedRoundGrowth = Mathf.RoundToInt(
            (roundNumber - 1) * additionalDemonsPerRound * growthMultiplier
        );

        config.baselineTotalDemonCount = roundOneDemonCount + baselineRoundGrowth + playerAllowance;
        config.totalDemonCount = Mathf.Max(1, roundOneDemonCount + adaptedRoundGrowth + playerAllowance);
        config.populationGrowthBonusDemons = config.totalDemonCount - config.baselineTotalDemonCount;

        float roundInterval = roundOneSpawnInterval * Mathf.Pow(
            1f - spawnIntervalReductionPerRound,
            roundNumber - 1
        );
        roundInterval = Mathf.Max(minimumSpawnInterval, roundInterval);

        int baselineCap = baseActiveDemonCap + (playerCount - 1) * extraActiveCapPerPlayer;
        baselineCap = Mathf.Clamp(baselineCap, 1, absoluteMaximumActiveDemons);

        float varietyMultiplier = tempoDirector != null ? tempoDirector.SpawnVarietyMultiplier : 1f;
        config.tempoSpawnVarietyMultiplier = varietyMultiplier;
        float maximumSpecialNodeWeight = barrierSpawnWeight * 0.95f;
        config.groundRiserSpawnWeight = Mathf.Min(groundRiserSpawnWeight * varietyMultiplier, maximumSpecialNodeWeight);
        config.fogWalkInSpawnWeight = Mathf.Min(fogWalkInSpawnWeight * varietyMultiplier, maximumSpecialNodeWeight);
        config.dropInSpawnWeight = Mathf.Min(dropInSpawnWeight * varietyMultiplier, maximumSpecialNodeWeight);

        config.spawnInterval = ApplySpawnIntervalProfile(roundInterval, performanceScore, profile);
        config.maximumActiveDemons = ApplyActiveCapProfile(baselineCap, performanceScore, profile);
        config.maximumActiveDemons = Mathf.Clamp(
            config.maximumActiveDemons,
            1,
            Mathf.Min(absoluteMaximumActiveDemons, config.totalDemonCount)
        );
        config.spawnBatchLimit = Mathf.Clamp(
            GetSpawnBatchLimit(profile),
            1,
            config.maximumActiveDemons
        );

        CalculateComposition(
            roundNumber,
            profile,
            out config.walkerPercentage,
            out config.joggerPercentage,
            out config.runnerPercentage
        );

        return config;
    }

    // Calculate the next round for the debug display without starting it.
    public WaveConfiguration PreviewNextWave()
    {
        int nextRound = currentConfiguration != null
            ? currentConfiguration.roundNumber + 1
            : firstRoundToPreview;
        int players = currentConfiguration != null
            ? currentConfiguration.playerCount
            : defaultPlayerCount;

        return PreviewWave(nextRound, players);
    }

    // Apply the health growth rules for the requested round.
    private float CalculateDemonHealth(int roundNumber)
    {
        if (roundNumber <= 9)
        {
            return roundOneDemonHealth + ((roundNumber - 1) * healthIncreasePerRound);
        }

        float roundNineHealth = roundOneDemonHealth + (8f * healthIncreasePerRound);
        int roundsAfterNine = roundNumber - 9;
        return roundNineHealth * Mathf.Pow(1f + healthIncreasePercentageFromRound10, roundsAfterNine);
    }

    // POPULATION GROWTH
    // Scale population growth for the requested round before applying the final count.
    private float CalculatePopulationGrowthMultiplier(float score)
    {
        if (score < 50f)
        {
            float t = Mathf.InverseLerp(0f, 50f, score);
            return Mathf.Lerp(minimumPopulationGrowthMultiplier, 1f, t);
        }

        float highT = Mathf.InverseLerp(50f, 100f, score);
        return Mathf.Lerp(1f, maximumPopulationGrowthMultiplier, highT);
    }

    // Select the pressure adjustment for the team's tempo score.
    private WaveAdaptationProfile GetAdaptationProfile(float score)
    {
        if (score > sweeperThreshold)
            return WaveAdaptationProfile.Sweeper;
        if (score < breathingRoomThreshold)
            return WaveAdaptationProfile.BreathingRoom;
        return WaveAdaptationProfile.Baseline;
    }

    // Adjust the delay between spawns within the allowed limits.
    private float ApplySpawnIntervalProfile(float baselineInterval, float score, WaveAdaptationProfile profile)
    {
        if (profile == WaveAdaptationProfile.Sweeper)
        {
            float strength = Mathf.InverseLerp(sweeperThreshold, 100f, score);
            float reduction = maximumSweeperIntervalReduction * strength;
            return Mathf.Max(minimumSpawnInterval, baselineInterval * (1f - reduction));
        }

        if (profile == WaveAdaptationProfile.BreathingRoom)
        {
            float strength = 1f - Mathf.InverseLerp(0f, breathingRoomThreshold, score);
            float increase = maximumBreathingRoomIntervalIncrease * strength;
            return baselineInterval * (1f + increase);
        }

        return baselineInterval;
    }

    // Limit how many enemies can be alive at once.
    private int ApplyActiveCapProfile(int baselineCap, float score, WaveAdaptationProfile profile)
    {
        if (profile == WaveAdaptationProfile.Sweeper)
        {
            float strength = Mathf.InverseLerp(sweeperThreshold, 100f, score);
            int adjusted = Mathf.RoundToInt(baselineCap * (1f + maximumSweeperCapIncrease * strength));
            return Mathf.Clamp(adjusted, 1, absoluteMaximumActiveDemons);
        }

        if (profile == WaveAdaptationProfile.BreathingRoom)
        {
            float strength = 1f - Mathf.InverseLerp(0f, breathingRoomThreshold, score);
            int adjusted = Mathf.RoundToInt(baselineCap * (1f - maximumBreathingRoomCapReduction * strength));
            return Mathf.Max(1, adjusted);
        }

        return baselineCap;
    }

    // Limit how many enemies can enter together.
    private int GetSpawnBatchLimit(WaveAdaptationProfile profile)
    {
        switch (profile)
        {
            case WaveAdaptationProfile.Sweeper:
                return sweeperSpawnBatchLimit;
            case WaveAdaptationProfile.BreathingRoom:
                return breathingRoomSpawnBatchLimit;
            default:
                return baselineSpawnBatchLimit;
        }
    }

    // Divide the population between enemy movement types.
    private void CalculateComposition(
        int roundNumber,
        WaveAdaptationProfile profile,
        out int walkers,
        out int joggers,
        out int runners)
    {
        if (roundNumber < joggerUnlockRound)
        {
            walkers = 100;
            joggers = 0;
            runners = 0;
        }
        else if (roundNumber < runnerUnlockRound)
        {
            walkers = 80;
            joggers = 20;
            runners = 0;
        }
        else if (roundNumber < 10)
        {
            walkers = 80;
            joggers = 15;
            runners = 5;
        }
        else
        {
            walkers = 65;
            joggers = 25;
            runners = 10;
        }

        if (profile == WaveAdaptationProfile.Sweeper)
        {
            if (roundNumber >= 10)
            {
                walkers = 60;
                joggers = 28;
                runners = 12;
            }
            else if (roundNumber >= runnerUnlockRound)
            {
                walkers = 75;
                joggers = 20;
                runners = 5;
            }
            else if (roundNumber >= joggerUnlockRound)
            {
                walkers = 75;
                joggers = 25;
                runners = 0;
            }
        }
        else if (profile == WaveAdaptationProfile.BreathingRoom)
        {
            if (roundNumber >= runnerUnlockRound)
            {
                runners = Mathf.FloorToInt(runners * 0.5f);
                joggers = Mathf.FloorToInt(joggers * 0.75f);
                walkers = 100 - joggers - runners;
            }
            else if (roundNumber >= joggerUnlockRound)
            {
                joggers = Mathf.FloorToInt(joggers * 0.5f);
                runners = 0;
                walkers = 100 - joggers;
            }
        }

        joggers = Mathf.Clamp(joggers, 0, 100);
        runners = Mathf.Clamp(runners, 0, 100 - joggers);
        walkers = 100 - joggers - runners;
    }
}