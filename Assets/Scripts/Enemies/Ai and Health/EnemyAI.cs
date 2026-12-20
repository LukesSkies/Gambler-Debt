/// Guides enemies through gateways and controls how they chase and attack players.
/// EnemySpawner controls passage through the gateway. EnemyAnimation resolves hits during swings.

using UnityEngine;
using UnityEngine.AI;

public class EnemyAI : MonoBehaviour
{
    public enum EnemyStates
    {
        Spawn,
        WalkToBarriers,
        BreakingBarriers,
        GuardingBarrier,
        WalkToPlayer,
        RunToPlayer,
        JogToPlayer,
        HitPlayer,
    }

    [Header("AI State")]
    [SerializeField] private EnemyStates _enemyState;

    [Header("Player Attack Distance")]
    [Tooltip("How close the enemy's root must get horizontally before a normal post-gateway bite begins.")]
    [SerializeField, Min(0.25f)] private float playerAttackStartDistance = 0.9f;

    [Tooltip("Distance at which an enemy already attacking the player starts moving again after the gateway has been destroyed.")]
    [SerializeField, Min(0.5f)] private float playerAttackResumeDistance = 1.2f;

    [Header("Gateway Holding")]
    [Tooltip("How close an enemy must be to its MovePoint before it is considered to have reached the gateway, even if the MovePoint trigger fails to fire.")]
    [SerializeField, Min(0.1f)] private float gatewayArrivalDistance = 0.35f;

    private NavMeshAgent _agent;
    private EnemyAnimation _enemyAnimation;
    private EnemyHealth _enemyHealth;
    [SerializeField] private GameObject _barrierObject;
    private GameObject _player;

    public EnemySpawner EnemySpawner;

    public bool FinishedSpawning;
    public bool EnemyInSpawner;
    public bool CanRun;
    public bool CanJog;
    [SerializeField] private bool _walkedToBarriers;
    private bool _lastKnownBarrierBroken;
    private bool _externalSpawnPresentationActive;

    [Header("Confused AI")]
    [SerializeField, Min(0.5f)] private float confusedTargetSearchRadius = 12f;
    [SerializeField, Min(0.05f)] private float confusedTargetRefreshInterval = 0.35f;
    [SerializeField, Min(0.1f)] private float confusedAttackDistance = 1.15f;

    private float _confusedUntilTime;
    private float _nextConfusedTargetRefresh;
    private EnemyHealth _confusedTarget;
    private bool _isAttackingConfusedTarget;

    private Vector3 _knockbackDirection;
    private float _knockbackSpeed;
    private float _knockbackUntilTime;
    private float _staggerUntilTime;
    private bool _wasConfusedLastFrame;

    // Animation events and already-open attack colliders must respect both interruptions.
    public bool AttacksBlocked => Time.time < _staggerUntilTime || Time.time < _knockbackUntilTime;
    public EnemyHealth CombatHealth => _enemyHealth;
    public bool ExternalSpawnPresentationActive => _externalSpawnPresentationActive;
    public bool IsConfused => Time.time < _confusedUntilTime;
    public EnemyHealth ConfusedTarget => _confusedTarget;
    public bool IsConfusedAndAttackingEnemies =>
        IsConfused &&
        PerkSystemManager.Instance != null &&
        PerkSystemManager.Instance.GetOwnedTier(PerkEffectType.MindEraser) >= 2 &&
        _isAttackingConfusedTarget &&
        _confusedTarget != null &&
        _confusedTarget.Health > 0f;

    public bool IsBreakingBarrier => _enemyState == EnemyStates.BreakingBarriers;

    public bool IsAttackingPlayer =>
        _enemyState == EnemyStates.GuardingBarrier ||
        _enemyState == EnemyStates.WalkToPlayer ||
        _enemyState == EnemyStates.RunToPlayer ||
        _enemyState == EnemyStates.JogToPlayer ||
        _enemyState == EnemyStates.HitPlayer;

    public bool IsGuardingBarrier => _enemyState == EnemyStates.GuardingBarrier;

    // Locate the navigation agent, body components and gateway in the spawn hierarchy.
    private void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        _enemyAnimation = GetComponentInChildren<EnemyAnimation>(true);
        _enemyHealth = GetComponent<EnemyHealth>();
        if (_enemyHealth == null)
            _enemyHealth = GetComponentInChildren<EnemyHealth>(true);

        EnemySpawner = GetComponentInParent<EnemySpawner>();
        if (EnemySpawner == null)
        {
            Transform ancestor = transform;
            for (int i = 0; i < 4 && ancestor != null && EnemySpawner == null; i++)
            {
                EnemySpawner = ancestor.GetComponent<EnemySpawner>();
                ancestor = ancestor.parent;
            }
        }

        if (EnemySpawner == null)
        {
            ZombieSpawnPoint sourceSpawnPoint = GetComponentInParent<ZombieSpawnPoint>();
            if (sourceSpawnPoint != null)
                EnemySpawner = sourceSpawnPoint.ResolveGatewayTarget();
        }

        if (EnemySpawner != null)
        {
            _barrierObject = EnemySpawner.MovePoint;
            EnemySpawner.RegisterEnemyForBarrierCollision(this);
        }
        else
        {
            Debug.LogError(
                $"{name}: EnemyAI has no gateway target. Assign a Gateway Target on its ZombieSpawnPoint or parent it beneath an EnemySpawner.",
                this);
        }

        FindPlayer();
    }

    // Enter the spawn state and register for collision updates at the assigned gateway.
    private void Start()
    {
        _enemyState = EnemyStates.Spawn;
        _walkedToBarriers = false;
        if (EnemySpawner != null)
        {
            _barrierObject = EnemySpawner.MovePoint;
            _lastKnownBarrierBroken = EnemySpawner.BarrierHealth <= 0;
            EnemySpawner.RegisterEnemyForBarrierCollision(this);
        }
    }

    // STATE UPDATES
    // Resolve stagger, knockback and confusion before choosing the normal gateway or chase behaviour.
    private void Update()
    {
        // Apply the push first so a longer stagger cannot swallow the whole knockback.
        if (Time.time < _knockbackUntilTime)
        {
            UpdateKnockbackMovement();
            return;
        }

        if (Time.time < _staggerUntilTime)
        {
            StopAgentAtCurrentPosition();
            SetConfusedIdleAnimation();
            return;
        }

        if (EnemySpawner == null || _agent == null || _enemyAnimation == null)
            return;

        if (_player == null)
            FindPlayer();

        if (IsConfused)
        {
            _wasConfusedLastFrame = true;
            UpdateConfusedAI();
            return;
        }

        if (_wasConfusedLastFrame)
        {
            _wasConfusedLastFrame = false;
            _confusedTarget = null;
            _isAttackingConfusedTarget = false;
            ResumeNormalAIAfterConfusion();
        }

        bool barrierIsBroken = EnemySpawner.BarrierHealth <= 0;

        if (_lastKnownBarrierBroken && !barrierIsBroken)
        {
            _walkedToBarriers = false;
            EnemySpawner.ReleasePlayerAttackRole(this);
            EnterBarrierApproachState();
        }
        _lastKnownBarrierBroken = barrierIsBroken;

        UpdateGatewayPlayerAttackAssignment();

        switch (_enemyState)
        {
            case EnemyStates.Spawn:
                break;

            case EnemyStates.WalkToBarriers:
                MoveToGatewayAndCheckArrival();
                SetMovementAnimationForTravel();
                break;

            case EnemyStates.BreakingBarriers:
                StopAgentAtCurrentPosition();
                SetAttackAnimation(true);
                if (EnemySpawner.BarrierHealth <= 0)
                    SwitchState();
                break;

            case EnemyStates.GuardingBarrier:
                StopAgentAtCurrentPosition();
                FacePlayer();
                SetAttackAnimation(true);
                if (EnemySpawner.BarrierHealth <= 0)
                    SwitchState();
                break;

            case EnemyStates.WalkToPlayer:
            case EnemyStates.RunToPlayer:
            case EnemyStates.JogToPlayer:
                ApproachPlayer();
                break;

            case EnemyStates.HitPlayer:
                if (EnemySpawner.BarrierHealth > 0)
                {
                    ReturnToGatewayHoldState();
                    break;
                }

                StopAgentAtCurrentPosition();
                FacePlayer();
                SetAttackAnimation(true);

                if (HorizontalDistanceToPlayer() > playerAttackResumeDistance)
                    EnterPlayerApproachState();
                break;
        }
    }

    // STAGGER AND CONFUSION
    // Temporarily interrupt the enemy's normal movement and attack decisions.
    public void ApplyStagger(float duration)
    {
        if (duration <= 0f)
            return;

        _staggerUntilTime = Mathf.Max(_staggerUntilTime, Time.time + duration);
        StopAgentAtCurrentPosition();
        SetConfusedIdleAnimation();
    }

    // Extend the confusion timer and force a fresh target search on the next AI update.
    public void ApplyMindEraserConfusion(float duration)
    {
        if (duration <= 0f)
            return;

        _confusedUntilTime = Mathf.Max(_confusedUntilTime, Time.time + duration);
        _confusedTarget = null;
        _nextConfusedTargetRefresh = 0f;
        _isAttackingConfusedTarget = false;
    }

    public void ClearMindEraserConfusion()
    {
        _confusedUntilTime = 0f;
        _confusedTarget = null;
        _isAttackingConfusedTarget = false;
    }

    // Look for an enemy to attack while Mind Eraser is active.
    private void UpdateConfusedAI()
    {
        if (!FinishedSpawning || _externalSpawnPresentationActive)
        {
            StopAgentAtCurrentPosition();
            _isAttackingConfusedTarget = false;
            return;
        }

        int mindEraserTier = PerkSystemManager.Instance != null
            ? PerkSystemManager.Instance.GetOwnedTier(PerkEffectType.MindEraser)
            : 0;

        if (mindEraserTier < 2)
        {
            _confusedTarget = null;
            _isAttackingConfusedTarget = false;
            StopAgentAtCurrentPosition();
            SetConfusedIdleAnimation();
            return;
        }

        if (_confusedTarget == null || _confusedTarget.Health <= 0f ||
            Time.time >= _nextConfusedTargetRefresh)
        {
            _confusedTarget = FindNearestConfusionTarget();
            _nextConfusedTargetRefresh = Time.time + Mathf.Max(0.05f, confusedTargetRefreshInterval);
        }

        if (_confusedTarget == null)
        {
            _isAttackingConfusedTarget = false;
            StopAgentAtCurrentPosition();
            SetConfusedIdleAnimation();
            return;
        }

        float distance = HorizontalDistanceTo(_confusedTarget.transform.position);
        if (distance <= confusedAttackDistance)
        {
            _isAttackingConfusedTarget = true;
            StopAgentAtCurrentPosition();
            FacePosition(_confusedTarget.transform.position);
            SetAttackAnimation(true);
            return;
        }

        _isAttackingConfusedTarget = false;
        if (_agent.isOnNavMesh)
        {
            _agent.isStopped = false;
            _agent.stoppingDistance = Mathf.Max(0.1f, confusedAttackDistance * 0.75f);
            _agent.SetDestination(_confusedTarget.transform.position);
        }

        FacePosition(_confusedTarget.transform.position);
        SetAttackAnimation(false);
        SetMovementAnimationForTravel();
    }

    // Choose the closest eligible enemy for a confused attack.
    private EnemyHealth FindNearestConfusionTarget()
    {
        EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        EnemyHealth nearest = null;
        float nearestSqrDistance = confusedTargetSearchRadius * confusedTargetSearchRadius;

        for (int i = 0; i < enemies.Length; i++)
        {
            EnemyHealth candidate = enemies[i];
            if (candidate == null || candidate == _enemyHealth || candidate.Health <= 0f)
                continue;

            float sqrDistance = (candidate.transform.position - transform.position).sqrMagnitude;
            if (sqrDistance < nearestSqrDistance)
            {
                nearestSqrDistance = sqrDistance;
                nearest = candidate;
            }
        }

        return nearest;
    }

    // Return control to the normal movement state when confusion ends.
    private void ResumeNormalAIAfterConfusion()
    {
        if (!FinishedSpawning || _externalSpawnPresentationActive)
            return;

        if (EnemySpawner != null && EnemySpawner.BarrierHealth > 0)
        {
            if (_walkedToBarriers)
                ReturnToGatewayHoldState();
            else
                EnterBarrierApproachState();
        }
        else
        {
            EnterPlayerApproachState();
        }
    }

    // KNOCKBACK
    // Start a timed push away from the impact once the spawn entrance has finished.
    public void ApplyKnockback(Vector3 sourcePosition, float force, float duration)
    {
        if (force <= 0f || duration <= 0f || _agent == null || !_agent.isActiveAndEnabled ||
            !_agent.isOnNavMesh || _externalSpawnPresentationActive)
            return;

        Vector3 direction = transform.position - sourcePosition;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
            direction = -transform.forward;

        _knockbackDirection = direction.normalized;
        _knockbackSpeed = force;
        _knockbackUntilTime = Mathf.Max(_knockbackUntilTime, Time.time + duration);
        _agent.ResetPath();
        _agent.velocity = Vector3.zero;
        _agent.isStopped = false;
        _isAttackingConfusedTarget = false;
        SetAttackAnimation(false);
    }

    private void SetConfusedIdleAnimation()
    {
        if (_enemyAnimation == null || _enemyAnimation.Animator == null)
            return;

        _enemyAnimation.Animator.SetBool("hit", false);
        _enemyAnimation.Animator.SetBool("isRunning", false);
        _enemyAnimation.Animator.SetBool("isStumbling", false);
    }

    // Move the enemy along the stored push direction while knockback is active.
    private void UpdateKnockbackMovement()
    {
        if (_agent != null && _agent.isOnNavMesh)
        {
            _agent.isStopped = false;
            // Let the NavMesh constrain the push at walls and ledges.
            _agent.Move(_knockbackDirection * _knockbackSpeed * Time.deltaTime);
            if (!_agent.updatePosition)
                transform.position = _agent.nextPosition;
        }

        SetMovementAnimationForTravel();
    }

    private float HorizontalDistanceTo(Vector3 position)
    {
        Vector3 current = transform.position;
        current.y = 0f;
        position.y = 0f;
        return Vector3.Distance(current, position);
    }

    private void FacePosition(Vector3 position)
    {
        Vector3 direction = position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            targetRotation,
            Mathf.Clamp01(Time.deltaTime * 12f));
    }

    // Check whether this enemy can attack the player from the gateway.
    private void UpdateGatewayPlayerAttackAssignment()
    {
        if (EnemySpawner == null || !_walkedToBarriers || _enemyState == EnemyStates.Spawn)
            return;

        if (EnemySpawner.BarrierHealth > 0)
        {
            bool shouldGuardAndAttackPlayer = EnemySpawner.TryClaimPlayerAttackRole(this);

            if (shouldGuardAndAttackPlayer)
            {
                if (!IsGuardingBarrier)
                    EnterBarrierGuardState();
            }
            else if (IsGuardingBarrier ||
                     _enemyState == EnemyStates.WalkToPlayer ||
                     _enemyState == EnemyStates.RunToPlayer ||
                     _enemyState == EnemyStates.JogToPlayer ||
                     _enemyState == EnemyStates.HitPlayer)
            {
                EnemySpawner.ReleasePlayerAttackRole(this);
                EnterBreakingBarrierState();
            }
        }
        else
        {
            EnemySpawner.ReleasePlayerAttackRole(this);
            if (!IsMovingToOrAttackingPlayer())
                EnterPlayerApproachState();
        }
    }

    // Let the spawn animation control movement during the entrance.
    public void BeginExternalSpawnPresentation()
    {
        _externalSpawnPresentationActive = true;
        FinishedSpawning = false;
    }

    // Return movement to the AI when the spawn point finishes placing the enemy.
    public void CompleteExternalSpawnPresentation()
    {
        if (!_externalSpawnPresentationActive)
            return;

        _externalSpawnPresentationActive = false;
        FinishedSpawning = true;
        SwitchState();
    }

    // After the entrance, check the barrier again to decide whether to hold position or pursue the
    // player.
    public void SwitchState()
    {
        if (!FinishedSpawning || _externalSpawnPresentationActive)
            return;

        if (EnemySpawner == null || _agent == null)
            return;

        if (EnemySpawner.BarrierHealth > 0)
        {
            ReturnToGatewayHoldState();
            return;
        }

        EnemySpawner.ReleasePlayerAttackRole(this);
        if (_player == null)
            FindPlayer();

        if (_player != null)
            EnterPlayerApproachState();
    }

    // Choose a gateway position again when a repaired barrier blocks the route.
    private void ReturnToGatewayHoldState()
    {
        if (EnemySpawner == null || EnemySpawner.BarrierHealth <= 0)
            return;

        if (!_walkedToBarriers)
        {
            EnterBarrierApproachState();
            return;
        }

        if (EnemySpawner.TryClaimPlayerAttackRole(this))
            EnterBarrierGuardState();
        else
            EnterBreakingBarrierState();
    }

    private void EnterBarrierApproachState()
    {
        _enemyState = EnemyStates.WalkToBarriers;
        _barrierObject = EnemySpawner != null ? EnemySpawner.MovePoint : _barrierObject;

        if (_agent.isOnNavMesh)
        {
            _agent.isStopped = false;
            _agent.stoppingDistance = 0.05f;
            if (_barrierObject != null)
                _agent.SetDestination(_barrierObject.transform.position);
        }

        SetMovementAnimationForTravel();
    }

    // Check arrival as the enemy approaches its assigned gateway.
    private void MoveToGatewayAndCheckArrival()
    {
        if (_barrierObject == null || !_agent.isOnNavMesh)
            return;

        _agent.isStopped = false;
        _agent.stoppingDistance = 0.05f;

        if (!_agent.pathPending &&
            (!_agent.hasPath || _agent.remainingDistance > _agent.stoppingDistance + gatewayArrivalDistance))
        {
            _agent.SetDestination(_barrierObject.transform.position);
        }

        float distanceToMovePoint = Vector3.Distance(transform.position, _barrierObject.transform.position);
        bool reachedByDistance = distanceToMovePoint <= gatewayArrivalDistance;
        bool reachedByPath = !_agent.pathPending && _agent.hasPath &&
                             _agent.remainingDistance <= _agent.stoppingDistance + gatewayArrivalDistance;

        if (!_walkedToBarriers && (reachedByDistance || reachedByPath))
        {
            _walkedToBarriers = true;
            SwitchState();
        }
    }

    // Prepare the enemy to strike the barrier from its assigned position.
    private void EnterBreakingBarrierState()
    {
        _enemyState = EnemyStates.BreakingBarriers;
        StopAgentAtCurrentPosition();
        SetAttackAnimation(true);
    }

    // Hold position at the barrier while attacking the player.
    private void EnterBarrierGuardState()
    {
        _enemyState = EnemyStates.GuardingBarrier;
        StopAgentAtCurrentPosition();
        FacePlayer();
        SetAttackAnimation(true);
    }

    // PLAYER PURSUIT
    // Leave the gateway role and begin pursuing the player.
    private void EnterPlayerApproachState()
    {
        if (EnemySpawner != null && EnemySpawner.BarrierHealth > 0)
        {
            ReturnToGatewayHoldState();
            return;
        }

        if (_player == null)
            FindPlayer();
        if (_player == null)
            return;

        float distance = HorizontalDistanceToPlayer();
        if (distance <= playerAttackStartDistance)
        {
            _enemyState = EnemyStates.HitPlayer;
            StopAgentAtCurrentPosition();
            FacePlayer();
            SetAttackAnimation(true);
            return;
        }

        if (CanJog)
            _enemyState = EnemyStates.JogToPlayer;
        else if (CanRun)
            _enemyState = EnemyStates.RunToPlayer;
        else
            _enemyState = EnemyStates.WalkToPlayer;

        if (_agent.isOnNavMesh)
        {
            _agent.isStopped = false;
            _agent.stoppingDistance = 0.45f;
        }

        SetAttackAnimation(false);
        SetMovementAnimationForTravel();
        MoveToPlayer();
    }

    // Return to the gateway if repaired. Otherwise close the distance until the player is in attack
    // range.
    private void ApproachPlayer()
    {
        if (EnemySpawner != null && EnemySpawner.BarrierHealth > 0)
        {
            ReturnToGatewayHoldState();
            return;
        }

        if (_player == null)
        {
            FindPlayer();
            if (_player == null)
                return;
        }

        if (HorizontalDistanceToPlayer() <= playerAttackStartDistance)
        {
            _enemyState = EnemyStates.HitPlayer;
            StopAgentAtCurrentPosition();
            FacePlayer();
            SetAttackAnimation(true);
            return;
        }

        if (_agent.isOnNavMesh)
        {
            _agent.isStopped = false;
            _agent.stoppingDistance = 0.45f;
        }

        SetAttackAnimation(false);
        SetMovementAnimationForTravel();
        MoveToPlayer();
    }

    // Update the navigation destination as the player moves.
    private void MoveToPlayer()
    {
        if (EnemySpawner != null && EnemySpawner.BarrierHealth > 0)
        {
            ReturnToGatewayHoldState();
            return;
        }

        if (_player == null || !_agent.isOnNavMesh)
            return;

        _agent.SetDestination(_player.transform.position);
        FacePlayer();
    }

    private bool IsMovingToOrAttackingPlayer()
    {
        return _enemyState == EnemyStates.WalkToPlayer ||
               _enemyState == EnemyStates.RunToPlayer ||
               _enemyState == EnemyStates.JogToPlayer ||
               _enemyState == EnemyStates.HitPlayer;
    }

    private void FacePlayer()
    {
        if (_player == null)
            return;

        Vector3 direction = _player.transform.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            targetRotation,
            Mathf.Clamp01(Time.deltaTime * 12f));
    }

    // Stop the agent from following its previous path.
    private void StopAgentAtCurrentPosition()
    {
        if (_agent == null || !_agent.isActiveAndEnabled || !_agent.isOnNavMesh)
            return;

        _agent.isStopped = true;
        _agent.ResetPath();
    }

    private void SetAttackAnimation(bool attacking)
    {
        if (_enemyAnimation == null || _enemyAnimation.Animator == null)
            return;

        _enemyAnimation.Animator.SetBool("hit", attacking);
        if (attacking)
        {
            _enemyAnimation.Animator.SetBool("isRunning", false);
            _enemyAnimation.Animator.SetBool("isStumbling", false);
        }
    }

    private void SetMovementAnimationForTravel()
    {
        if (_enemyAnimation == null || _enemyAnimation.Animator == null)
            return;

        _enemyAnimation.Animator.SetBool("hit", false);
        _enemyAnimation.Animator.SetBool("isRunning", CanRun && !CanJog);
        _enemyAnimation.Animator.SetBool("isStumbling", !CanRun && !CanJog);
    }

    private float HorizontalDistanceToPlayer()
    {
        if (_player == null)
            return float.MaxValue;

        Vector3 enemyPosition = transform.position;
        Vector3 playerPosition = _player.transform.position;
        enemyPosition.y = 0f;
        playerPosition.y = 0f;
        return Vector3.Distance(enemyPosition, playerPosition);
    }

    private void FindPlayer()
    {
        _player = GameObject.Find("NewPlayer0");
        if (_player == null)
        {
            PlayerMove playerMove = FindFirstObjectByType<PlayerMove>();
            if (playerMove != null)
                _player = playerMove.gameObject;
        }
    }

    // Recheck the barrier when MovePoint is reached and track whether the enemy is inside the spawn
    // area.
    private void OnTriggerEnter(Collider other)
    {
        if (other.name == "MovePoint")
        {
            _walkedToBarriers = true;
            SwitchState();
        }

        if (other.CompareTag("EnemySpawn"))
            EnemyInSpawner = true;
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.CompareTag("EnemySpawn") && FinishedSpawning)
            transform.parent = null;
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("EnemySpawn"))
            EnemyInSpawner = false;
    }

    // Register this enemy for the gateway's collision rules.
    private void OnEnable()
    {
        if (EnemySpawner != null)
            EnemySpawner.RegisterEnemyForBarrierCollision(this);
    }

    // Stop tracking this enemy for barrier collisions.
    private void OnDisable()
    {
        if (EnemySpawner != null)
            EnemySpawner.UnregisterEnemyForBarrierCollision(this);
    }

    private void OnDestroy()
    {
        if (EnemySpawner != null)
            EnemySpawner.UnregisterEnemyForBarrierCollision(this);
    }
}