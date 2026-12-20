/// Spawns each wave near the players while respecting zone connections and enemy limits.
/// WaveDirector sets the budget. SpawnZoneVolume narrows the search and ZombieSpawnPoint creates each
/// enemy.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
public sealed class WaveSpawner : MonoBehaviour
{
    private enum EnemyKind
    {
        Walker,
        Jogger,
        Runner
    }

    [Header("Existing Game References")]
    [SerializeField] private ZombieSpawner zombieSpawner;

    [Header("Spawn Point Discovery")]
    [FormerlySerializedAs("findSpawnPointsWhenListIsEmpty")]
    [SerializeField] private bool includeAllSceneSpawnPointsWhenNoZonesExist = true;
    [SerializeField] private bool allowAllZonesWhenNoPlayerZoneFound;

    [Header("Spawn Selection Debug")]
    [SerializeField] private int discoveredSpawnPointCount;
    [SerializeField] private int activePlayerCount;
    [SerializeField] private int currentPlayerZoneCount;
    [SerializeField] private int searchedZoneCount;
    [SerializeField] private int adjacentZoneCountUsed;
    [SerializeField] private int eligibleSpawnPointCount;
    [SerializeField] private int targetSpawnPointPoolSize;
    [SerializeField] private string lastSelectedSpawnPoint;
    [SerializeField] private ZombieSpawnPointType lastSelectedSpawnType;
    [SerializeField] private float lastSelectedNodeCooldown;

    private WaveDirector waveDirector;
    private TempoDirector tempoDirector;
    private WaveConfiguration configuration;

    private readonly List<ZombieSpawnPoint> allSpawnPoints = new List<ZombieSpawnPoint>();
    private readonly List<ZombieSpawnPoint> candidatePoints = new List<ZombieSpawnPoint>();
    private readonly List<ZombieSpawnPoint> zoneSpawnPointBuffer = new List<ZombieSpawnPoint>();
    private readonly HashSet<ZombieSpawnPoint> candidateSet = new HashSet<ZombieSpawnPoint>();

    private readonly List<PlayerMove> activePlayers = new List<PlayerMove>();
    private readonly List<SpawnZoneVolume> allZones = new List<SpawnZoneVolume>();
    private readonly HashSet<SpawnZoneVolume> playerZones = new HashSet<SpawnZoneVolume>();
    private readonly List<SpawnZoneVolume> playerZoneList = new List<SpawnZoneVolume>();
    private readonly HashSet<SpawnZoneVolume> visitedZones = new HashSet<SpawnZoneVolume>();
    private readonly HashSet<SpawnZoneVolume> nextFrontierSet = new HashSet<SpawnZoneVolume>();
    private readonly List<SpawnZoneVolume> frontier = new List<SpawnZoneVolume>();
    private readonly List<SpawnZoneVolume> nextFrontier = new List<SpawnZoneVolume>();

    private EnemySpawner[] sceneGateways;
    private int spawnedCount;
    private int walkerQuota;
    private int joggerQuota;
    private int runnerQuota;
    private float nextSpawnTime;
    private bool wasAtActiveCap;
    private bool waveActive;
    private bool warnedAboutMissingPlayerZone;
    private bool warnedAboutMissingSpawnPoints;
    private bool zonesConfigured;

    public int SpawnedCount => spawnedCount;
    public int TotalWaveEnemyCount => configuration != null
        ? Mathf.Max(0, configuration.totalDemonCount)
        : 0;
    public int RemainingToSpawn => configuration != null
        ? Mathf.Max(0, configuration.totalDemonCount - spawnedCount)
        : 0;
    public bool IsWaveActive => waveActive && configuration != null;

    public int ActiveEnemyCount => zombieSpawner != null
        ? Mathf.Max(0, zombieSpawner.CurrentZombieCount)
        : 0;

    public bool IsWaveCleared
    {
        get
        {
            return waveActive &&
                   configuration != null &&
                   spawnedCount >= configuration.totalDemonCount &&
                   zombieSpawner != null &&
                   zombieSpawner.RoundZombieCount <= 0 &&
                   zombieSpawner.CurrentZombieCount <= 0;
        }
    }

    private void Awake()
    {
        FindZombieSpawner();
    }

    // Use the same directors that WaveManager selected for the active run.
    public void ConfigureDirectors(WaveDirector director, TempoDirector tempo)
    {
        waveDirector = director;
        tempoDirector = tempo;
    }

    // Respect the total population, active cap and spawn delay before attempting another batch.
    private void Update()
    {
        if (!waveActive || configuration == null || zombieSpawner == null)
            return;

        if (spawnedCount >= configuration.totalDemonCount)
            return;

        int activeCount = Mathf.Max(0, zombieSpawner.CurrentZombieCount);
        int activeCap = Mathf.Max(1, configuration.maximumActiveDemons);

        if (activeCount >= activeCap)
        {
            wasAtActiveCap = true;
            return;
        }

        if (wasAtActiveCap)
        {
            wasAtActiveCap = false;
            nextSpawnTime = Time.time + Mathf.Max(0.01f, configuration.spawnInterval);
            return;
        }

        if (Time.time < nextSpawnTime)
            return;

        int availableCapacity = activeCap - activeCount;
        int batchSize = Mathf.Clamp(configuration.spawnBatchLimit, 1, activeCap);
        int batchCount = Mathf.Min(
            batchSize,
            Mathf.Min(availableCapacity, configuration.totalDemonCount - spawnedCount));

        bool spawnedAnything = false;
        for (int i = 0; i < batchCount; i++)
        {
            if (!SpawnOneEnemy())
            {
                nextSpawnTime = Time.time + Mathf.Max(0.1f, configuration.spawnRetryInterval);
                return;
            }

            spawnedAnything = true;
        }

        if (spawnedAnything)
            nextSpawnTime = Time.time + Mathf.Max(0.01f, configuration.spawnInterval);
    }

    // Load the wave plan and prepare the remaining enemy counts.
    public bool BeginWave(WaveConfiguration waveConfiguration)
    {
        if (waveConfiguration == null)
        {
            Debug.LogError("WaveSpawner.BeginWave received a null configuration.", this);
            return false;
        }

        if (waveDirector != null && waveDirector.CurrentConfiguration != waveConfiguration)
        {
            Debug.LogWarning(
                "WaveSpawner received a configuration that is not the WaveDirector's current configuration. Spawn values will still use the supplied configuration.",
                this);
        }

        FindZombieSpawner();
        if (zombieSpawner == null)
        {
            Debug.LogError("WaveSpawner needs the existing ZombieSpawner in the scene.", this);
            return false;
        }

        zombieSpawner.enabled = false;

        configuration = waveConfiguration;
        spawnedCount = 0;
        wasAtActiveCap = false;
        waveActive = true;
        warnedAboutMissingPlayerZone = false;
        warnedAboutMissingSpawnPoints = false;

        CalculateTypeQuotas(
            configuration.totalDemonCount,
            configuration.walkerPercentage,
            configuration.joggerPercentage,
            configuration.runnerPercentage,
            out walkerQuota,
            out joggerQuota,
            out runnerQuota);

        zombieSpawner.CurrentZombieCount = 0;
        zombieSpawner.CurrentWalkingZombieCount = 0;
        zombieSpawner.CurrentJoggingZombieCount = 0;
        zombieSpawner.CurrentRunningZombieCount = 0;
        zombieSpawner.RoundZombieCount = configuration.totalDemonCount;
        zombieSpawner.RoundZombieWalkingCount = walkerQuota;
        zombieSpawner.RoundZombieJoggingCount = joggerQuota;
        zombieSpawner.RoundZombieRunningCount = runnerQuota;
        zombieSpawner.StartZombieSpawer = false;
        zombieSpawner.ZombieSpawnerTimer = 0f;

        RefreshSceneReferences();
        nextSpawnTime = Time.time + Mathf.Max(0.01f, configuration.spawnInterval);

        float score = tempoDirector != null ? tempoDirector.TempoScore : configuration.performanceScore;
        Debug.Log(
            $"WaveSpawner executing Round {configuration.roundNumber}: " +
            $"{configuration.totalDemonCount} total, {configuration.maximumActiveDemons} active cap, " +
            $"Tempo {score:F0}, {configuration.walkerPercentage}% Walkers / " +
            $"{configuration.joggerPercentage}% Joggers / {configuration.runnerPercentage}% Runners. " +
            $"Spawn distance {configuration.maximumSpawnDistance:F1}m, " +
            $"node cooldown {configuration.spawnPointCooldownSeconds:F1}s, " +
            $"adjacent-zone search depth {configuration.maximumAdjacentZoneExpansionDepth} (0 = unlimited).",
            this);

        return true;
    }

    // Stop the old spawn loop while keeping its counters available.
    public void TakeOverLegacySpawner()
    {
        FindZombieSpawner();
        if (zombieSpawner != null)
            zombieSpawner.enabled = false;
    }

    // Stop issuing new spawns when progression ends.
    public void StopWave()
    {
        waveActive = false;
    }

    // Try another point if a chosen slot fills before the enemy can spawn.
    private bool SpawnOneEnemy()
    {
        RefreshSceneReferences();
        RefreshPlayers();
        BuildPlayerZones();
        BuildCandidatePool();

        eligibleSpawnPointCount = candidatePoints.Count;
        if (candidatePoints.Count == 0)
            return false;

        while (candidatePoints.Count > 0)
        {
            ZombieSpawnPoint selectedPoint = PickWeightedSpawnPoint(candidatePoints);
            if (selectedPoint == null)
                return false;

            EnemySpawner gateway = ResolveGatewayForNode(selectedPoint);
            if (gateway != null)
                selectedPoint.SetRuntimeGatewayTarget(gateway);

            EnemyKind kind = ChooseNextEnemyKind();
            bool canRun = kind != EnemyKind.Walker;
            bool jogging = kind == EnemyKind.Jogger;

            if (selectedPoint.TrySpawnZombie(
                    canRun,
                    jogging,
                    configuration.spawnPointCooldownSeconds,
                    out GameObject enemy))
            {
                lastSelectedSpawnPoint = selectedPoint.name;
                lastSelectedSpawnType = selectedPoint.SpawnPointType;
                lastSelectedNodeCooldown = selectedPoint.CooldownRemaining;
                RegisterSpawnedEnemy(enemy, kind);
                return true;
            }

            // Avoid retrying a blocked point during the same spawn attempt.
            candidatePoints.Remove(selectedPoint);
        }

        return false;
    }

    // Find the zones occupied by the current players.
    private void BuildPlayerZones()
    {
        playerZones.Clear();
        playerZoneList.Clear();
        zonesConfigured = allZones.Count > 0;

        if (!zonesConfigured)
            return;

        for (int p = 0; p < activePlayers.Count; p++)
        {
            PlayerMove player = activePlayers[p];
            if (player == null)
                continue;

            Vector3 playerPosition = GetPlayerWorldPosition(player);
            for (int z = 0; z < allZones.Count; z++)
            {
                SpawnZoneVolume zone = allZones[z];
                if (zone != null && zone.isActiveAndEnabled && zone.ContainsPosition(playerPosition))
                    playerZones.Add(zone);
            }
        }

        foreach (SpawnZoneVolume zone in playerZones)
            playerZoneList.Add(zone);

        SortZonesByPlayerDistance(playerZoneList);
        currentPlayerZoneCount = playerZoneList.Count;

        if (playerZoneList.Count == 0 && allowAllZonesWhenNoPlayerZoneFound)
        {
            for (int i = 0; i < allZones.Count; i++)
            {
                SpawnZoneVolume zone = allZones[i];
                if (zone != null && zone.isActiveAndEnabled && !playerZoneList.Contains(zone))
                    playerZoneList.Add(zone);
            }

            SortZonesByPlayerDistance(playerZoneList);
        }
        else if (playerZoneList.Count == 0 && !warnedAboutMissingPlayerZone)
        {
            warnedAboutMissingPlayerZone = true;
            Debug.LogWarning(
                "WaveSpawner found SpawnZoneVolume objects, but no active player is inside any zone. Check zone collider bounds and player positions. No zone-based spawns will be selected until a player enters a zone.",
                this);
        }
    }

    // Start in occupied zones and expand to neighbours only when more points are needed.
    private void BuildCandidatePool()
    {
        candidatePoints.Clear();
        candidateSet.Clear();
        visitedZones.Clear();
        nextFrontierSet.Clear();
        frontier.Clear();
        nextFrontier.Clear();
        searchedZoneCount = 0;
        adjacentZoneCountUsed = 0;

        int availableEnemyCapacity = configuration != null
            ? Mathf.Max(0, configuration.maximumActiveDemons - ActiveEnemyCount)
            : 0;

        targetSpawnPointPoolSize = Mathf.Min(RemainingToSpawn, availableEnemyCapacity);
        if (targetSpawnPointPoolSize <= 0)
            return;

        if (!zonesConfigured)
        {
            if (!includeAllSceneSpawnPointsWhenNoZonesExist)
                return;

            for (int i = 0; i < allSpawnPoints.Count; i++)
                TryAddCandidate(allSpawnPoints[i]);

            return;
        }

        for (int i = 0; i < playerZoneList.Count; i++)
            frontier.Add(playerZoneList[i]);

        int depth = 0;
        int maximumDepth = Mathf.Max(0, configuration.maximumAdjacentZoneExpansionDepth);
        while (frontier.Count > 0)
        {
            for (int i = 0; i < frontier.Count; i++)
            {
                SpawnZoneVolume zone = frontier[i];
                if (zone == null || !zone.isActiveAndEnabled || !visitedZones.Add(zone))
                    continue;

                searchedZoneCount++;
                if (!playerZones.Contains(zone))
                    adjacentZoneCountUsed++;

                zoneSpawnPointBuffer.Clear();
                zone.CollectSpawnPoints(zoneSpawnPointBuffer, allSpawnPoints, false);
                for (int p = 0; p < zoneSpawnPointBuffer.Count; p++)
                    TryAddCandidate(zoneSpawnPointBuffer[p]);
            }

            if (candidatePoints.Count >= targetSpawnPointPoolSize)
                break;

            if (maximumDepth > 0 && depth >= maximumDepth)
                break;

            nextFrontier.Clear();
            nextFrontierSet.Clear();
            for (int i = 0; i < frontier.Count; i++)
            {
                SpawnZoneVolume zone = frontier[i];
                if (zone == null)
                    continue;

                zone.AddAdjacentZonesTo(nextFrontierSet);

                for (int a = 0; a < allZones.Count; a++)
                {
                    SpawnZoneVolume possibleReverseNeighbour = allZones[a];
                    if (possibleReverseNeighbour != null &&
                        possibleReverseNeighbour.isActiveAndEnabled &&
                        possibleReverseNeighbour.HasAdjacentZone(zone))
                    {
                        nextFrontierSet.Add(possibleReverseNeighbour);
                    }
                }
            }

            foreach (SpawnZoneVolume adjacent in nextFrontierSet)
            {
                if (adjacent != null && !visitedZones.Contains(adjacent))
                    nextFrontier.Add(adjacent);
            }

            SortZonesByPlayerDistance(nextFrontier);
            frontier.Clear();
            frontier.AddRange(nextFrontier);
            depth++;
        }
    }

    // Check that the point is ready before adding it to the draw.
    private void TryAddCandidate(ZombieSpawnPoint point)
    {
        if (point == null || !point.isActiveAndEnabled || !point.IsSpawnEnabled)
            return;

        if (!point.CanSpawnNow())
            return;

        float maximumDistance = Mathf.Max(0f, configuration.maximumSpawnDistance);
        if (maximumDistance > 0f && activePlayers.Count > 0 &&
            GetNearestPlayerDistance(point.SpawnReferencePosition) > maximumDistance)
        {
            return;
        }

        if (GetNodeWeight(point) <= 0f || !candidateSet.Add(point))
            return;

        candidatePoints.Add(point);
    }

    // ZONE DISTANCE
    // Try zones closest to the players first when the local pool needs more points.
    private void SortZonesByPlayerDistance(List<SpawnZoneVolume> zones)
    {
        zones.Sort((a, b) => GetNearestPlayerDistance(a.WorldCenter)
            .CompareTo(GetNearestPlayerDistance(b.WorldCenter)));
    }

    private static Vector3 GetPlayerWorldPosition(PlayerMove player)
    {
        if (player == null)
            return Vector3.zero;

        return player.transform.position;
    }

    // Update the player list used for distance checks.
    private void RefreshPlayers()
    {
        activePlayers.Clear();
        PlayerMove[] foundPlayers = FindObjectsByType<PlayerMove>(FindObjectsSortMode.None);
        for (int i = 0; i < foundPlayers.Length; i++)
        {
            PlayerMove player = foundPlayers[i];
            if (player != null && player.isActiveAndEnabled && !activePlayers.Contains(player))
                activePlayers.Add(player);
        }

        activePlayerCount = activePlayers.Count;
    }

    // Measure from the closest player so co-op teammates can occupy separate areas.
    private float GetNearestPlayerDistance(Vector3 position)
    {
        if (activePlayers.Count == 0)
            return 0f;

        float nearest = float.MaxValue;
        for (int i = 0; i < activePlayers.Count; i++)
        {
            PlayerMove player = activePlayers[i];
            if (player == null)
                continue;

            float distance = Vector3.Distance(position, GetPlayerWorldPosition(player));
            if (distance < nearest)
                nearest = distance;
        }

        return nearest;
    }

    // Combine the configured entrance weight with this point's individual selection multiplier.
    private float GetNodeWeight(ZombieSpawnPoint point)
    {
        float typeWeight;
        switch (point.SpawnPointType)
        {
            case ZombieSpawnPointType.GroundRiser:
                typeWeight = configuration.groundRiserSpawnWeight;
                break;
            case ZombieSpawnPointType.FogWalkIn:
                typeWeight = configuration.fogWalkInSpawnWeight;
                break;
            case ZombieSpawnPointType.DropIn:
                typeWeight = configuration.dropInSpawnWeight;
                break;
            case ZombieSpawnPointType.Barrier:
            default:
                typeWeight = configuration.barrierSpawnWeight;
                break;
        }

        if (point.SpawnPointType != ZombieSpawnPointType.Barrier)
            typeWeight = Mathf.Min(typeWeight, configuration.barrierSpawnWeight * 0.95f);

        return Mathf.Max(0f, typeWeight) * Mathf.Max(0f, point.SelectionWeightMultiplier);
    }

    // Give points with higher weights a greater chance of selection.
    private ZombieSpawnPoint PickWeightedSpawnPoint(List<ZombieSpawnPoint> pool)
    {
        float totalWeight = 0f;
        for (int i = 0; i < pool.Count; i++)
            totalWeight += GetNodeWeight(pool[i]);

        if (totalWeight <= 0f)
            return null;

        float roll = Random.value * totalWeight;
        for (int i = 0; i < pool.Count; i++)
        {
            ZombieSpawnPoint point = pool[i];
            roll -= GetNodeWeight(point);
            if (roll <= 0f)
                return point;
        }

        return pool[pool.Count - 1];
    }

    // Find the gateway assigned to this spawn point.
    private EnemySpawner ResolveGatewayForNode(ZombieSpawnPoint point)
    {
        EnemySpawner target = point.ResolveGatewayTarget();
        if (target != null)
            return target;

        if (sceneGateways == null)
            sceneGateways = FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None);

        EnemySpawner nearest = null;
        float nearestDistance = float.MaxValue;
        for (int i = 0; i < sceneGateways.Length; i++)
        {
            EnemySpawner gateway = sceneGateways[i];
            if (gateway == null || !gateway.isActiveAndEnabled)
                continue;

            Vector3 targetPosition = gateway.MovePoint != null
                ? gateway.MovePoint.transform.position
                : gateway.transform.position;
            float distance = (targetPosition - point.SpawnReferencePosition).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = gateway;
            }
        }

        return nearest;
    }

    // Update wave counters after a successful spawn.
    private void RegisterSpawnedEnemy(GameObject enemy, EnemyKind kind)
    {
        if (enemy == null)
            return;

        spawnedCount++;
        zombieSpawner.CurrentZombieCount++;

        switch (kind)
        {
            case EnemyKind.Walker:
                zombieSpawner.CurrentWalkingZombieCount++;
                break;
            case EnemyKind.Jogger:
                zombieSpawner.CurrentJoggingZombieCount++;
                break;
            case EnemyKind.Runner:
                zombieSpawner.CurrentRunningZombieCount++;
                break;
        }

        WaveEnemyRecorderBridge recorderBridge = enemy.GetComponent<WaveEnemyRecorderBridge>();
        if (recorderBridge == null)
            recorderBridge = enemy.AddComponent<WaveEnemyRecorderBridge>();

        recorderBridge.Configure(configuration.baseDemonHealth, configuration.baseDemonSwipeDamage, 0);
    }

    // Choose from the movement types still needed this wave.
    private EnemyKind ChooseNextEnemyKind()
    {
        int pendingWalkers = Mathf.Max(
            0,
            zombieSpawner.RoundZombieWalkingCount - zombieSpawner.CurrentWalkingZombieCount);
        int pendingJoggers = Mathf.Max(
            0,
            zombieSpawner.RoundZombieJoggingCount - zombieSpawner.CurrentJoggingZombieCount);
        int pendingRunners = Mathf.Max(
            0,
            zombieSpawner.RoundZombieRunningCount - zombieSpawner.CurrentRunningZombieCount);

        int pendingTotal = pendingWalkers + pendingJoggers + pendingRunners;
        if (pendingTotal <= 0)
            return EnemyKind.Walker;

        int roll = Random.Range(0, pendingTotal);
        if (roll < pendingWalkers)
            return EnemyKind.Walker;

        roll -= pendingWalkers;
        if (roll < pendingJoggers)
            return EnemyKind.Jogger;

        return EnemyKind.Runner;
    }

    // Collect enabled spawn points from the scene and the older spawner list without adding duplicates.
    private void RefreshSceneReferences()
    {
        FindZombieSpawner();

        allSpawnPoints.Clear();
        ZombieSpawnPoint[] foundPoints = FindObjectsByType<ZombieSpawnPoint>(FindObjectsSortMode.None);
        for (int i = 0; i < foundPoints.Length; i++)
        {
            ZombieSpawnPoint point = foundPoints[i];
            if (point != null && point.isActiveAndEnabled && !allSpawnPoints.Contains(point))
                allSpawnPoints.Add(point);
        }

        if (zombieSpawner != null && zombieSpawner.ActiveSpawners != null)
        {
            for (int i = 0; i < zombieSpawner.ActiveSpawners.Count; i++)
            {
                GameObject spawnerObject = zombieSpawner.ActiveSpawners[i];
                if (spawnerObject == null || !spawnerObject.activeInHierarchy)
                    continue;

                ZombieSpawnPoint point = spawnerObject.GetComponent<ZombieSpawnPoint>();
                if (point != null && point.isActiveAndEnabled && !allSpawnPoints.Contains(point))
                    allSpawnPoints.Add(point);
            }
        }

        allZones.Clear();
        SpawnZoneVolume[] foundZones = FindObjectsByType<SpawnZoneVolume>(FindObjectsSortMode.None);
        for (int i = 0; i < foundZones.Length; i++)
        {
            SpawnZoneVolume zone = foundZones[i];
            if (zone != null && zone.isActiveAndEnabled)
                allZones.Add(zone);
        }

        sceneGateways = FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None);
        discoveredSpawnPointCount = allSpawnPoints.Count;

        if (waveActive && allSpawnPoints.Count == 0 && !warnedAboutMissingSpawnPoints)
        {
            warnedAboutMissingSpawnPoints = true;
            Debug.LogError(
                "WaveSpawner found no active ZombieSpawnPoint components in the scene. Check that each spawn node has ZombieSpawnPoint enabled and its GameObject is active.",
                this);
        }
    }

    private void FindZombieSpawner()
    {
        if (zombieSpawner == null)
            zombieSpawner = FindFirstObjectByType<ZombieSpawner>();
    }

    // Round the movement mix to whole enemies and distribute the remainder so the quotas match the wave
    // total.
    private static void CalculateTypeQuotas(
        int total,
        int walkerPercent,
        int joggerPercent,
        int runnerPercent,
        out int walkers,
        out int joggers,
        out int runners)
    {
        float walkerExact = total * Mathf.Clamp(walkerPercent, 0, 100) / 100f;
        float joggerExact = total * Mathf.Clamp(joggerPercent, 0, 100) / 100f;
        float runnerExact = total * Mathf.Clamp(runnerPercent, 0, 100) / 100f;

        walkers = Mathf.FloorToInt(walkerExact);
        joggers = Mathf.FloorToInt(joggerExact);
        runners = Mathf.FloorToInt(runnerExact);

        int unassigned = Mathf.Max(0, total - walkers - joggers - runners);
        float walkerRemainder = walkerExact - walkers;
        float joggerRemainder = joggerExact - joggers;
        float runnerRemainder = runnerExact - runners;

        while (unassigned > 0)
        {
            if (walkerRemainder >= joggerRemainder && walkerRemainder >= runnerRemainder)
            {
                walkers++;
                walkerRemainder = -1f;
            }
            else if (joggerRemainder >= runnerRemainder)
            {
                joggers++;
                joggerRemainder = -1f;
            }
            else
            {
                runners++;
                runnerRemainder = -1f;
            }

            unassigned--;
        }

        while (walkers + joggers + runners > total)
        {
            if (walkers >= joggers && walkers >= runners && walkers > 0)
                walkers--;
            else if (joggers >= runners && joggers > 0)
                joggers--;
            else if (runners > 0)
                runners--;
            else
                break;
        }
    }
}