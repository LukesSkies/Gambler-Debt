/// Controls one gateway's barrier, collision rules, attack positions and repairs.
/// The floating symbol is the repair target. PlayerBlockWall stays in place even at zero health.

using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class EnemySpawner : MonoBehaviour, IHoldInteractable
{
    [Header("Gateway Objects")]
    [Tooltip("Floating symbol shown to the player. It needs a Renderer and a non-trigger Collider for the interaction raycast.")]
    public GameObject Barrier;

    [Tooltip("Move point/trigger that tells enemies where to stop and attack the symbol.")]
    public GameObject MovePoint;

    [Tooltip("Permanent wall collider behind the symbol. Keep its collider enabled. It blocks both player and enemies while BarrierHealth is above zero. Enemies can pass only after the symbol reaches zero health; the player remains blocked.")]
    public GameObject PlayerBlockWall;

    [Header("Gateway Health")]
    [Range(0, 100)]
    public int BarrierHealth = 100;

    [SerializeField, Min(1)]
    private int enemyDamagePerHit = 20;

    [Tooltip("The old gateway used 5 health points. This converts old saved values (0-5) to the new 0-100 scale once.")]
    [SerializeField]
    private bool convertLegacyFivePointHealth = true;

    [Header("Repair Interaction")]
    [SerializeField, Min(0.1f)]
    private float repairBeatDuration = 0.5f;

    [SerializeField, Range(1, 100)]
    private int repairPercentPerBeat = 17;

    [SerializeField, Min(0.5f)]
    private float repairInteractionDistance = 1.5f;

    [Header("Repair Danger")]
    [Tooltip("When the gateway is damaged and a player is this close, up to Maximum Player Attackers at Gateway enemies pursue the player. Everyone else keeps damaging the symbol.")]
    [SerializeField, Min(0.5f)]
    private float playerDangerRadius = 1.6f;

    [Header("Enemy Target Distribution")]
    [Tooltip("Maximum number of enemies allowed to leave the gateway and attack the player while this gateway is damaged. All other enemies continue breaking the symbol. Recommended: 2.")]
    [SerializeField, Range(1, 4)]
    private int maximumPlayerAttackersAtGateway = 2;

    [Header("Compatibility")]
    public List<Transform> ZombiesInSpawner = new List<Transform>();
    public bool BarriersEnabled;
    public bool OpenSpawn;

    private const int MaximumBarrierHealth = 100;
    private Collider _barrierCollider;
    private Renderer _barrierRenderer;
    private Material _barrierMaterial;
    private Collider[] _playerBlockWallColliders = new Collider[0];
    private Transform _playerTransform;
    private readonly Dictionary<int, float> _repairTimers = new Dictionary<int, float>();
    private readonly HashSet<EnemyAI> _playerAttackers = new HashSet<EnemyAI>();
    private readonly Dictionary<EnemyAI, Collider[]> _registeredEnemyColliders =
        new Dictionary<EnemyAI, Collider[]>();
    private bool _playerInDangerRadius;
    private float _nextPlayerDangerCheckTime;
    private bool _warnedAboutMissingPoints;
    private bool _playerSymbolCollisionConfigured;

    private void Awake()
    {
        CacheGatewayReferences();

        if (ZombiesInSpawner == null)
            ZombiesInSpawner = new List<Transform>();

        if (convertLegacyFivePointHealth && BarrierHealth > 0 && BarrierHealth <= 5)
        {
            BarrierHealth = Mathf.RoundToInt((BarrierHealth / 5f) * MaximumBarrierHealth);
            convertLegacyFivePointHealth = false;
        }
        else
        {
            convertLegacyFivePointHealth = false;
        }

        BarrierHealth = Mathf.Clamp(BarrierHealth, 0, MaximumBarrierHealth);
        BarriersEnabled = BarrierHealth > 0;

        FindPlayer();
        ConfigurePlayerSymbolCollision();
        UpdateBarrierVisuals();
        KeepPlayerBlockWallEnabled();
    }

    // Register the repair symbol with GameManager and warn if the ray cannot hit its collider.
    private void Start()
    {
        CacheGatewayReferences();

        if (GameManager.Instance != null && _barrierCollider != null)
        {
            GameManager.Instance.ZombieSpawnBarriers.Add(_barrierCollider.gameObject);
        }

        if (_barrierCollider == null)
        {
            Debug.LogWarning(
                $"{name}: The floating Barrier symbol needs a Collider so the player's interaction ray can target it.",
                this);
        }
        else if (_barrierCollider.isTrigger)
        {
            _barrierCollider.isTrigger = false;
        }

        if (PlayerBlockWall == null || _playerBlockWallColliders.Length == 0)
        {
            Debug.LogWarning(
                $"{name}: No PlayerBlockWall collider is assigned. Add a separate child object named 'PlayerBlockWall' with a Collider, then assign it here.",
                this);
        }

        KeepPlayerBlockWallEnabled();
    }

    // Find the repair symbol and the separate wall that blocks players.
    private void CacheGatewayReferences()
    {
        if (Barrier == null)
        {
            Transform barrierTransform = transform.Find("Mesh/Barrier");
            if (barrierTransform != null)
                Barrier = barrierTransform.gameObject;
        }

        if (MovePoint == null)
        {
            Transform movePointTransform = transform.Find("Mesh/MovePoint");
            if (movePointTransform != null)
                MovePoint = movePointTransform.gameObject;
        }

        if (PlayerBlockWall == null)
        {
            Transform wallTransform = transform.Find("Mesh/PlayerBlockWall");
            if (wallTransform == null)
                wallTransform = transform.Find("PlayerBlockWall");

            if (wallTransform != null)
                PlayerBlockWall = wallTransform.gameObject;
        }

        if (Barrier != null)
        {
            _barrierCollider = Barrier.GetComponent<Collider>();
            if (_barrierCollider == null)
                _barrierCollider = Barrier.GetComponentInChildren<Collider>(true);

            _barrierRenderer = Barrier.GetComponent<Renderer>();
            if (_barrierRenderer == null)
                _barrierRenderer = Barrier.GetComponentInChildren<Renderer>(true);

            if (_barrierRenderer != null && _barrierMaterial == null)
                _barrierMaterial = _barrierRenderer.material;
        }

        if (PlayerBlockWall != null)
            _playerBlockWallColliders = PlayerBlockWall.GetComponentsInChildren<Collider>(true);
        else
            _playerBlockWallColliders = new Collider[0];
    }

    private void FindPlayer()
    {
        GameObject playerObject = GameObject.Find("NewPlayer0");

        if (playerObject == null)
        {
            PlayerMove playerMove = FindFirstObjectByType<PlayerMove>();
            if (playerMove != null)
                playerObject = playerMove.gameObject;
        }

        _playerTransform = playerObject != null ? playerObject.transform : null;
        ConfigurePlayerSymbolCollision();
    }

    // COLLISION RULES
    // Keep the repair symbol from physically blocking the player.
    private void ConfigurePlayerSymbolCollision()
    {
        if (_barrierCollider == null || _playerSymbolCollisionConfigured)
            return;

        for (int i = 0; i < _playerBlockWallColliders.Length; i++)
        {
            if (_playerBlockWallColliders[i] == _barrierCollider)
            {
                Debug.LogWarning(
                    $"{name}: Barrier and PlayerBlockWall share the same Collider. Use separate colliders so the player remains blocked by the wall.",
                    this);
                _playerSymbolCollisionConfigured = true;
                return;
            }
        }

        PlayerMove[] players = FindObjectsByType<PlayerMove>(FindObjectsSortMode.None);
        for (int playerIndex = 0; playerIndex < players.Length; playerIndex++)
        {
            if (players[playerIndex] == null)
                continue;

            Collider[] playerColliders = players[playerIndex].GetComponentsInChildren<Collider>(true);
            for (int colliderIndex = 0; colliderIndex < playerColliders.Length; colliderIndex++)
            {
                if (playerColliders[colliderIndex] != null &&
                    playerColliders[colliderIndex] != _barrierCollider)
                {
                    Physics.IgnoreCollision(_barrierCollider, playerColliders[colliderIndex], true);
                }
            }
        }

        if (players.Length == 0 && _playerTransform != null)
        {
            Collider[] playerColliders = _playerTransform.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < playerColliders.Length; i++)
            {
                if (playerColliders[i] != null && playerColliders[i] != _barrierCollider)
                    Physics.IgnoreCollision(_barrierCollider, playerColliders[i], true);
            }
        }

        _playerSymbolCollisionConfigured = players.Length > 0 || _playerTransform != null;
    }

    private void Update()
    {
        KeepPlayerBlockWallEnabled();

        IsPlayerCloseEnoughToForceAttack();
        if (BarrierHealth >= MaximumBarrierHealth || !_playerInDangerRadius)
            _playerAttackers.Clear();
        else
            _playerAttackers.RemoveWhere(enemy => enemy == null || !enemy.isActiveAndEnabled);
    }

    // Keep players out of the spawn area even when the barrier breaks.
    private void KeepPlayerBlockWallEnabled()
    {
        bool wallWasRestored = false;

        if (PlayerBlockWall != null && !PlayerBlockWall.activeSelf)
        {
            PlayerBlockWall.SetActive(true);
            wallWasRestored = true;
        }

        for (int i = 0; i < _playerBlockWallColliders.Length; i++)
        {
            if (_playerBlockWallColliders[i] != null &&
                !_playerBlockWallColliders[i].enabled)
            {
                _playerBlockWallColliders[i].enabled = true;
                wallWasRestored = true;
            }
        }

        if (wallWasRestored)
            UpdateRegisteredEnemyGatewayCollisionRules();
    }

    // Track enemies whose collision rules need to change with the barrier.
    public void RegisterEnemyForBarrierCollision(EnemyAI enemy)
    {
        if (enemy == null)
            return;

        CacheGatewayReferences();

        Collider[] enemyColliders = enemy.GetComponentsInChildren<Collider>(true);
        _registeredEnemyColliders[enemy] = enemyColliders;
        ApplyEnemyGatewayCollisionRules(enemyColliders);
    }

    // Remove the collider references and free the enemy's attack role.
    public void UnregisterEnemyForBarrierCollision(EnemyAI enemy)
    {
        if (enemy == null)
            return;

        _registeredEnemyColliders.Remove(enemy);
        ReleasePlayerAttackRole(enemy);
    }

    // Let registered enemies pass through the wall only while the barrier is broken.
    private void ApplyEnemyGatewayCollisionRules(Collider[] enemyColliders)
    {
        if (enemyColliders == null)
            return;

        bool enemiesMayPassThroughWall = BarrierHealth <= 0;

        for (int wallIndex = 0; wallIndex < _playerBlockWallColliders.Length; wallIndex++)
        {
            Collider wallCollider = _playerBlockWallColliders[wallIndex];
            if (wallCollider == null)
                continue;

            for (int enemyIndex = 0; enemyIndex < enemyColliders.Length; enemyIndex++)
            {
                Collider enemyCollider = enemyColliders[enemyIndex];
                if (enemyCollider == null || enemyCollider == wallCollider)
                    continue;

                Physics.IgnoreCollision(
                    wallCollider,
                    enemyCollider,
                    enemiesMayPassThroughWall);
            }
        }

        if (_barrierCollider != null)
        {
            for (int i = 0; i < enemyColliders.Length; i++)
            {
                if (enemyColliders[i] != null && enemyColliders[i] != _barrierCollider)
                    Physics.IgnoreCollision(_barrierCollider, enemyColliders[i], true);
            }
        }
    }

    // Reapply the current barrier state to every registered enemy and remove stale entries.
    private void UpdateRegisteredEnemyGatewayCollisionRules()
    {
        if (_registeredEnemyColliders.Count == 0)
            return;

        List<EnemyAI> staleEnemies = null;

        foreach (KeyValuePair<EnemyAI, Collider[]> entry in _registeredEnemyColliders)
        {
            if (entry.Key == null)
            {
                if (staleEnemies == null)
                    staleEnemies = new List<EnemyAI>();
                staleEnemies.Add(entry.Key);
                continue;
            }

            ApplyEnemyGatewayCollisionRules(entry.Value);
        }

        if (staleEnemies != null)
        {
            for (int i = 0; i < staleEnemies.Count; i++)
                _registeredEnemyColliders.Remove(staleEnemies[i]);
        }
    }

    // BARRIER DAMAGE AND REPAIR
    // Subtract one strike and release all guard roles when the barrier breaks.
    public void ZombieBarrierHit()
    {
        if (BarrierHealth <= 0)
            return;

        BarrierHealth = Mathf.Max(0, BarrierHealth - Mathf.Max(1, enemyDamagePerHit));
        BarriersEnabled = BarrierHealth > 0;
        if (BarrierHealth <= 0)
            _playerAttackers.Clear();
        UpdateBarrierVisuals();
    }

    // Restore one repair step without exceeding maximum health.
    public void ZombieBarrierGain()
    {
        if (BarrierHealth >= MaximumBarrierHealth)
            return;

        BarrierHealth = Mathf.Min(
            MaximumBarrierHealth,
            BarrierHealth + Mathf.Max(1, repairPercentPerBeat));

        BarriersEnabled = BarrierHealth > 0;
        UpdateBarrierVisuals();
    }

    public void ZombieBarrierHealth()
    {
        UpdateBarrierVisuals();
    }

    // Update enemy collision rules even when there is no renderer to show the barrier.
    private void UpdateBarrierVisuals()
    {
        BarrierHealth = Mathf.Clamp(BarrierHealth, 0, MaximumBarrierHealth);
        BarriersEnabled = BarrierHealth > 0;

        UpdateRegisteredEnemyGatewayCollisionRules();

        if (_barrierRenderer == null)
            return;

        float normalizedHealth = BarrierHealth / (float)MaximumBarrierHealth;

        if (_barrierMaterial != null && _barrierMaterial.HasProperty("_Transparency"))
        {
            _barrierMaterial.SetFloat("_Transparency", normalizedHealth);
            _barrierRenderer.enabled = true;
        }
        else
        {
            _barrierRenderer.enabled = BarrierHealth > 0;
        }
    }

    // GATEWAY ATTACKS
    // Cache the distance check so enemies at this gateway can share the same result.
    public bool IsPlayerCloseEnoughToForceAttack()
    {
        if (BarrierHealth >= MaximumBarrierHealth)
        {
            _playerInDangerRadius = false;
            return false;
        }

        if (Time.time < _nextPlayerDangerCheckTime)
            return _playerInDangerRadius;

        _nextPlayerDangerCheckTime = Time.time + 0.1f;
        Vector3 gatewayPosition = Barrier != null ? Barrier.transform.position : transform.position;

        PlayerMove[] players = FindObjectsByType<PlayerMove>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] == null || !players[i].isActiveAndEnabled)
                continue;

            if (HorizontalDistance(players[i].transform.position, gatewayPosition) <= playerDangerRadius)
            {
                _playerInDangerRadius = true;
                return true;
            }
        }

        if (_playerTransform == null)
            FindPlayer();

        _playerInDangerRadius = _playerTransform != null &&
            HorizontalDistance(_playerTransform.position, gatewayPosition) <= playerDangerRadius;
        return _playerInDangerRadius;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    // Leave at least one enemy breaking the barrier when others attack the player.
    public bool TryClaimPlayerAttackRole(EnemyAI enemy)
    {
        if (enemy == null)
            return false;

        if (BarrierHealth <= 0 || BarrierHealth >= MaximumBarrierHealth ||
            !IsPlayerCloseEnoughToForceAttack())
        {
            ReleasePlayerAttackRole(enemy);
            return false;
        }

        _playerAttackers.RemoveWhere(existing => existing == null || !existing.isActiveAndEnabled);

        if (_playerAttackers.Contains(enemy))
            return true;

        int activeEnemyCount = 0;
        foreach (KeyValuePair<EnemyAI, Collider[]> entry in _registeredEnemyColliders)
        {
            if (entry.Key != null && entry.Key.isActiveAndEnabled)
                activeEnemyCount++;
        }

        int maximumThatStillLeavesABreaker = Mathf.Max(0, activeEnemyCount - 1);
        int maximum = Mathf.Min(
            Mathf.Max(0, maximumPlayerAttackersAtGateway),
            maximumThatStillLeavesABreaker);

        if (maximum <= 0 || _playerAttackers.Count >= maximum)
            return false;

        _playerAttackers.Add(enemy);
        return true;
    }

    public void ReleasePlayerAttackRole(EnemyAI enemy)
    {
        if (enemy != null)
            _playerAttackers.Remove(enemy);
    }

    public bool IsPlayerAttackRoleAssigned(EnemyAI enemy)
    {
        return enemy != null && _playerAttackers.Contains(enemy);
    }

    // REPAIR TARGETS
    // Accept the barrier itself and colliders belonging to its children.
    public bool IsBarrierInteractionCollider(Collider candidate)
    {
        if (candidate == null)
            return false;

        if (_barrierCollider == candidate)
            return true;

        if (Barrier == null)
            return false;

        Transform candidateTransform = candidate.transform;
        return candidateTransform == Barrier.transform ||
               candidateTransform.IsChildOf(Barrier.transform);
    }

    // Identify gateway parts the repair ray can look past.
    public bool IsNonBlockingGatewayInteractionCollider(Collider candidate)
    {
        if (candidate == null)
            return false;

        Transform candidateTransform = candidate.transform;

        if (MovePoint != null &&
            (candidateTransform == MovePoint.transform ||
             candidateTransform.IsChildOf(MovePoint.transform)))
        {
            return true;
        }

        if (PlayerBlockWall != null &&
            (candidateTransform == PlayerBlockWall.transform ||
             candidateTransform.IsChildOf(PlayerBlockWall.transform)))
        {
            return true;
        }

        for (int i = 0; i < _playerBlockWallColliders.Length; i++)
        {
            if (_playerBlockWallColliders[i] == candidate)
                return true;
        }

        return false;
    }

    public float RepairInteractionDistance => repairInteractionDistance;

    // Check whether the interaction ray hit a repairable part of this gateway.
    private bool IsValidRepairRayTarget(NewPlayerInteraction playerInteraction)
    {
        if (playerInteraction == null || Barrier == null ||
            !playerInteraction.HasCurrentRaycastHit)
        {
            return false;
        }

        return IsBarrierInteractionCollider(playerInteraction.CurrentHitCollider) &&
               playerInteraction.CurrentHitDistance <= repairInteractionDistance;
    }

    // PLAYER INTERACTION
    // Show the repair prompt only when the player's ray reaches a damaged barrier.
    public bool CanInteract(TextMeshProUGUI interactText, NewPlayerInteraction playerInteraction)
    {
        if (!_playerSymbolCollisionConfigured)
        {
            FindPlayer();
            ConfigurePlayerSymbolCollision();
        }

        if (playerInteraction == null || BarrierHealth >= MaximumBarrierHealth)
        {
            if (interactText != null)
                interactText.gameObject.SetActive(false);
            return false;
        }

        if (!IsValidRepairRayTarget(playerInteraction))
        {
            if (interactText != null)
                interactText.gameObject.SetActive(false);
            return false;
        }

        if (interactText != null)
        {
            string buttonName = playerInteraction.GetInteractButtonDisplayName();
            interactText.richText = true;
            interactText.text = $"Hold <color=#FFD700>{buttonName}</color> to repair gateway";
            interactText.gameObject.SetActive(true);
        }

        return true;
    }

    public bool Interact(NewPlayerInteraction playerInteraction)
    {
        return false;
    }

    // Track time per player and reward only the percentage actually restored on each repair step.
    public void HoldInteract(NewPlayerInteraction playerInteraction, float deltaTime)
    {
        if (playerInteraction == null || BarrierHealth >= MaximumBarrierHealth)
        {
            StopHoldInteract(playerInteraction);
            return;
        }

        if (!IsValidRepairRayTarget(playerInteraction))
        {
            StopHoldInteract(playerInteraction);
            return;
        }

        int playerId = playerInteraction.GetInstanceID();
        if (!_repairTimers.TryGetValue(playerId, out float timer))
            timer = 0f;

        timer += Mathf.Max(0f, deltaTime);

        while (timer >= repairBeatDuration && BarrierHealth < MaximumBarrierHealth)
        {
            timer -= repairBeatDuration;

            int previousHealth = BarrierHealth;
            BarrierHealth = Mathf.Min(
                MaximumBarrierHealth,
                BarrierHealth + Mathf.Max(1, repairPercentPerBeat));

            int restoredPercent = BarrierHealth - previousHealth;
            if (restoredPercent > 0)
            {
                Points playerPoints = playerInteraction.GetComponent<Points>();
                if (playerPoints != null)
                {
                    BarrierRepairRewardTracker.AwardRepairPoints(
                        playerPoints,
                        restoredPercent);
                }
                else if (!_warnedAboutMissingPoints)
                {
                    _warnedAboutMissingPoints = true;
                    Debug.LogWarning(
                        $"{name}: The repairing player has no Points component. Barrier repairs will work, but no repair points can be awarded.",
                        this);
                }

                UpdateBarrierVisuals();
            }
        }

        if (BarrierHealth >= MaximumBarrierHealth)
        {
            timer = 0f;
            BarriersEnabled = true;
        }

        _repairTimers[playerId] = timer;
    }

    // Discard unfinished repair time when the player releases the button or looks away.
    public void StopHoldInteract(NewPlayerInteraction playerInteraction)
    {
        if (playerInteraction == null)
            return;

        _repairTimers.Remove(playerInteraction.GetInstanceID());
    }
}