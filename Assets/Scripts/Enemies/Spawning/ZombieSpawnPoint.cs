/// Spawns enemies in free slots and controls how they enter the map.
/// WaveSpawner selects the node. Its child slots decide where an enemy can appear and its type controls
/// the entrance.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

public enum ZombieSpawnPointType
{
    Barrier,
    GroundRiser,
    FogWalkIn,
    DropIn
}

public sealed class ZombieSpawnPoint : MonoBehaviour
{
    [Header("Spawn Node")]
    [SerializeField] private ZombieSpawnPointType spawnPointType = ZombieSpawnPointType.Barrier;
    [Tooltip("Optional multiplier for this individual node. 1 means normal weight; lower values make this particular node less likely.")]
    [SerializeField, Min(0f)] private float selectionWeightMultiplier = 1f;
    [Tooltip("Cooldown applied after a successful spawn. WaveDirector can impose a longer global cooldown for every node.")]
    [SerializeField, Min(0f)] private float localCooldownSeconds = 3f;

    [Header("Door-Controlled Activation")]
    [Tooltip("Runtime state controlled only by DoorTest. Leave enabled for a spawn point that is not locked behind a purchasable door.")]
    [SerializeField] private bool spawnEnabled = true;

    [Header("Optional Barrier Target Override")]
    [Tooltip("Usually leave empty. For barrier-type spawn points WaveSpawner automatically associates the closest active EnemySpawner (the component on your floating barrier). Set this only when a different barrier should own this node's enemies.")]
    [FormerlySerializedAs("gatewayTarget")]
    [SerializeField] private EnemySpawner barrierTarget;

    [FormerlySerializedAs("zone")]
    [SerializeField, HideInInspector] private SpawnZoneVolume legacyZoneForMigration;

    [Header("Spawn Slots")]
    [SerializeField] private Transform spawnPointParent;
    [SerializeField] private List<Transform> _spawnPoints = new List<Transform>();

    [Header("Ground Riser Presentation")]
    [SerializeField, Min(0f)] private float riseDepth = 1.25f;
    [SerializeField, Min(0.05f)] private float riseDuration = 0.85f;
    [SerializeField]
    private AnimationCurve riseCurve = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(1f, 1f));

    [Header("Fog Walk-In Presentation")]
    [SerializeField, Min(0f)] private float fogReleaseDelay = 0.25f;

    [Header("Drop-In Presentation")]
    [SerializeField, Min(0f)] private float dropHeight = 3.5f;
    [SerializeField, Min(0.05f)] private float dropDuration = 0.7f;
    [SerializeField]
    private AnimationCurve dropCurve = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(1f, 1f));

    private float nextSpawnAllowedTime;
    private EnemySpawner runtimeBarrierTarget;

    public ZombieSpawnPointType SpawnPointType => spawnPointType;
    public bool IsSpawnEnabled => spawnEnabled;
    public float SelectionWeightMultiplier => selectionWeightMultiplier;
    public float LocalCooldownSeconds => localCooldownSeconds;
    public float CooldownRemaining => Mathf.Max(0f, nextSpawnAllowedTime - Time.time);
    public EnemySpawner GatewayTarget => ResolveGatewayTarget();
    public int DiscoveredSlotCount
    {
        get
        {
            ResolveReferences();
            return _spawnPoints != null ? _spawnPoints.Count : 0;
        }
    }

    public Vector3 SpawnReferencePosition
    {
        get
        {
            ResolveReferences();
            Transform slot = FindFirstEmptySlot();
            if (slot != null)
                return slot.position;

            return spawnPointParent != null ? spawnPointParent.position : transform.position;
        }
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void Start()
    {
        ResolveReferences();
        if (_spawnPoints == null || _spawnPoints.Count == 0)
        {
            Debug.LogError(
                $"{name}: No spawn slots were found. Add a child named 'SpawnPoints' and put one or more empty Transform children inside it.",
                this);
        }
    }

    private void OnValidate()
    {
        riseDepth = Mathf.Max(0f, riseDepth);
        riseDuration = Mathf.Max(0.05f, riseDuration);
        fogReleaseDelay = Mathf.Max(0f, fogReleaseDelay);
        dropHeight = Mathf.Max(0f, dropHeight);
        dropDuration = Mathf.Max(0.05f, dropDuration);
        localCooldownSeconds = Mathf.Max(0f, localCooldownSeconds);
        selectionWeightMultiplier = Mathf.Max(0f, selectionWeightMultiplier);

        if (spawnPointParent == null)
        {
            Transform found = FindChildRecursive(transform, "SpawnPoints");
            if (found != null)
                spawnPointParent = found;
        }
    }

    // SPAWN POINT SETUP
    // Locate the slot container and gateway references required by this point.
    private void ResolveReferences()
    {
        if (spawnPointParent == null)
            spawnPointParent = FindChildRecursive(transform, "SpawnPoints");

        if (_spawnPoints == null)
            _spawnPoints = new List<Transform>();

        _spawnPoints.RemoveAll(slot => slot == null);
        if (spawnPointParent != null)
        {
            foreach (Transform child in spawnPointParent)
            {
                if (child != null && !_spawnPoints.Contains(child))
                    _spawnPoints.Add(child);
            }
        }

        if (barrierTarget == null)
            barrierTarget = GetComponentInParent<EnemySpawner>();
    }

    private static Transform FindChildRecursive(Transform parent, string childName)
    {
        if (parent == null)
            return null;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == childName)
                return child;

            Transform nested = FindChildRecursive(child, childName);
            if (nested != null)
                return nested;
        }

        return null;
    }

    // Use the gateway selected for this spawn.
    public void SetRuntimeGatewayTarget(EnemySpawner target)
    {
        if (barrierTarget != null || target == null)
            return;

        if (GetComponentInParent<EnemySpawner>() != null)
            return;

        runtimeBarrierTarget = target;
    }

    // Find the gateway this enemy should approach after the entrance.
    public EnemySpawner ResolveGatewayTarget()
    {
        if (barrierTarget != null)
            return barrierTarget;

        EnemySpawner parentGateway = GetComponentInParent<EnemySpawner>();
        if (parentGateway != null)
            return parentGateway;

        return runtimeBarrierTarget;
    }

    // Allow a door to control when this point becomes available.
    public void SetSpawnEnabled(bool enabled)
    {
        spawnEnabled = enabled;
    }

    public bool WasAssignedToLegacyZone(SpawnZoneVolume zone)
    {
        return zone != null && legacyZoneForMigration == zone;
    }

    public void ClearLegacyZoneAssignment()
    {
        legacyZoneForMigration = null;
    }

    // Check availability and cooldown before choosing a slot.
    public bool CanSpawnNow()
    {
        ResolveReferences();
        if (!isActiveAndEnabled || !spawnEnabled)
            return false;

        return Time.time >= nextSpawnAllowedTime && CheckIfEnemyCanSpawn();
    }

    // Check for a free position before committing to this node.
    public bool CheckIfEnemyCanSpawn()
    {
        ResolveReferences();
        if (!isActiveAndEnabled || !spawnEnabled || _spawnPoints == null || _spawnPoints.Count == 0)
            return false;

        for (int i = 0; i < _spawnPoints.Count; i++)
        {
            Transform slot = _spawnPoints[i];
            if (slot != null && slot.childCount == 0)
                return true;
        }

        return false;
    }

    public void SpawnZombie(bool canRun = false, bool jogging = false)
    {
        TrySpawnZombie(canRun, jogging, 0f, out _);
    }

    // ENEMY CREATION
    // Recheck availability, create the enemy and assign its movement type before starting the entrance.
    public bool TrySpawnZombie(
        bool canRun,
        bool jogging,
        float waveCooldownSeconds,
        out GameObject spawnedEnemy)
    {
        spawnedEnemy = null;
        ResolveReferences();

        if (!CanSpawnNow())
            return false;

        Transform emptySlot = FindFirstEmptySlot();
        if (emptySlot == null)
            return false;

        if (GameManager.Instance == null || GameManager.Instance.Zombie == null)
        {
            Debug.LogError($"{name}: GameManager or GameManager.Zombie is missing. Cannot spawn an enemy.", this);
            return false;
        }

        GameObject zombie = Instantiate(
            GameManager.Instance.Zombie,
            emptySlot.position,
            emptySlot.rotation,
            emptySlot);

        if (zombie == null)
            return false;

        zombie.transform.position = emptySlot.position;
        zombie.transform.rotation = emptySlot.rotation;

        ConfigureEnemyType(zombie, canRun, jogging);
        StartEntrancePresentation(zombie, emptySlot.position);

        spawnedEnemy = zombie;
        nextSpawnAllowedTime = Time.time + Mathf.Max(localCooldownSeconds, waveCooldownSeconds);
        return true;
    }

    // Skip positions that are already occupied.
    private Transform FindFirstEmptySlot()
    {
        if (_spawnPoints == null)
            return null;

        for (int i = 0; i < _spawnPoints.Count; i++)
        {
            Transform slot = _spawnPoints[i];
            if (slot != null && slot.childCount == 0)
                return slot;
        }

        return null;
    }

    // Set the movement type chosen by the spawner.
    private static void ConfigureEnemyType(GameObject zombie, bool canRun, bool jogging)
    {
        NavMeshAgent agent = zombie.GetComponent<NavMeshAgent>();
        EnemyAI enemyAI = zombie.GetComponent<EnemyAI>();
        EnemyHealth enemyHealth = zombie.GetComponent<EnemyHealth>();

        if (agent != null)
        {
            if (canRun && jogging)
                agent.speed = RoundSystem.Instance != null ? RoundSystem.Instance.JoggingZombieSpeed : agent.speed;
            else if (canRun)
                agent.speed = RoundSystem.Instance != null ? RoundSystem.Instance.RunningZombieSpeed : agent.speed;
            else
                agent.speed = RoundSystem.Instance != null ? RoundSystem.Instance.WalkingZombieSpeed : agent.speed;
        }

        if (enemyAI != null)
        {
            enemyAI.CanRun = canRun && !jogging;
            enemyAI.CanJog = canRun && jogging;
        }

        if (enemyHealth != null)
        {
            if (canRun && jogging)
                enemyHealth.EnemyType = EnemyHealth.TypeOfEnemy.Jogging;
            else if (canRun)
                enemyHealth.EnemyType = EnemyHealth.TypeOfEnemy.Running;
            else
                enemyHealth.EnemyType = EnemyHealth.TypeOfEnemy.Walking;
        }
    }

    // ENTRANCE ANIMATION
    // Choose the barrier, vertical or fog entrance and give the AI control when placement finishes.
    private void StartEntrancePresentation(GameObject zombie, Vector3 finalPosition)
    {
        EnemyAI enemyAI = zombie.GetComponent<EnemyAI>();
        if (spawnPointType == ZombieSpawnPointType.Barrier)
            return;

        EnemyAnimation enemyAnimation = zombie.GetComponentInChildren<EnemyAnimation>(true);
        if (enemyAnimation != null && enemyAnimation.Animator != null)
            enemyAnimation.Animator.applyRootMotion = false;

        if (enemyAI != null)
            enemyAI.BeginExternalSpawnPresentation();

        if (spawnPointType == ZombieSpawnPointType.GroundRiser || spawnPointType == ZombieSpawnPointType.DropIn)
        {
            NavMeshAgent agent = zombie.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled)
                agent.enabled = false;

            float height = spawnPointType == ZombieSpawnPointType.GroundRiser ? -riseDepth : dropHeight;
            zombie.transform.position = finalPosition + Vector3.up * height;
            StartCoroutine(AnimateVerticalEntrance(zombie, enemyAI, agent, finalPosition));
            return;
        }

        StartCoroutine(ReleaseFogWalkIn(zombie, enemyAI, fogReleaseDelay));
    }

    // Move the enemy into place before handing movement back to its AI.
    private IEnumerator AnimateVerticalEntrance(
        GameObject zombie,
        EnemyAI enemyAI,
        NavMeshAgent agent,
        Vector3 finalPosition)
    {
        if (zombie == null)
            yield break;

        bool rising = spawnPointType == ZombieSpawnPointType.GroundRiser;
        float duration = rising ? riseDuration : dropDuration;
        AnimationCurve curve = rising ? riseCurve : dropCurve;
        Vector3 startPosition = finalPosition + Vector3.up * (rising ? -riseDepth : dropHeight);

        float elapsed = 0f;
        while (elapsed < duration && zombie != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = curve != null ? Mathf.Clamp01(curve.Evaluate(t)) : t;
            zombie.transform.position = Vector3.LerpUnclamped(startPosition, finalPosition, eased);
            yield return null;
        }

        if (zombie == null)
            yield break;

        Vector3 resolvedPosition = finalPosition;
        if (NavMesh.SamplePosition(finalPosition, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
            resolvedPosition = hit.position;

        zombie.transform.position = resolvedPosition;
        if (agent != null)
        {
            agent.enabled = true;
            if (agent.isOnNavMesh)
                agent.Warp(resolvedPosition);
            else
                Debug.LogWarning($"{name}: Spawn point '{name}' ended outside the NavMesh. Move its SpawnPoints slot onto walkable NavMesh.", this);
        }

        if (enemyAI != null)
            enemyAI.CompleteExternalSpawnPresentation();
    }

    // Let the enemy start walking after its fog entrance.
    private IEnumerator ReleaseFogWalkIn(GameObject zombie, EnemyAI enemyAI, float delay)
    {
        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        if (zombie != null && enemyAI != null)
            enemyAI.CompleteExternalSpawnPresentation();
    }
}