/// Connects enemy animations to movement, barrier strikes and attack timing.
/// Animation clips call ZombieHit. The AI state determines whether the strike hits a barrier or a
/// character.

using System.Collections;
using UnityEngine;

public class EnemyAnimation : MonoBehaviour
{
    public Animator Animator;
    [SerializeField] private float _resetPosDuration;

    [Header("Player Attack Hitbox")]
    [SerializeField, Min(0.05f)]
    private float _attackColliderActiveDuration = 0.3f;

    private Collider _attackCollider;
    private ZombieAttackCollider _zombieAttackCollider;
    private EnemyAI _enemyStateMachine;
    private Coroutine _attackWindowRoutine;

    private void Awake()
    {
        Animator = GetComponent<Animator>();
        _enemyStateMachine = GetComponentInParent<EnemyAI>();
        FindAttackCollider();
    }

    private void FindAttackCollider()
    {
        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (!string.Equals(children[i].name, "AttackCollider", System.StringComparison.OrdinalIgnoreCase))
                continue;

            _attackCollider = children[i].GetComponent<Collider>();
            if (_attackCollider == null)
                _attackCollider = children[i].GetComponentInChildren<Collider>(true);
            if (_attackCollider != null)
                break;
        }

        if (_attackCollider == null)
        {
            ZombieAttackCollider damageCollider = GetComponentInChildren<ZombieAttackCollider>(true);
            if (damageCollider != null)
                _attackCollider = damageCollider.GetComponent<Collider>();
        }

        _zombieAttackCollider = GetComponentInChildren<ZombieAttackCollider>(true);
    }

    private void Start()
    {
        if (_attackCollider != null)
        {
            _attackCollider.isTrigger = true;
            _attackCollider.enabled = false;
        }
        else
        {
            Debug.LogWarning(
                $"{name}: EnemyAnimation could not find an AttackCollider. The enemy can animate attacks but cannot physically hit the player.",
                this);
        }
    }

    // Choose the travel animation once the spawn point has released the enemy.
    private void SetMovementTrigger()
    {
        if (_enemyStateMachine == null || Animator == null)
            return;

        Animator.applyRootMotion = false;
        if (_enemyStateMachine.ExternalSpawnPresentationActive)
            return;

        _enemyStateMachine.FinishedSpawning = true;
        _enemyStateMachine.SwitchState();
        Animator.applyRootMotion = false;
        StartCoroutine(ResetPos());

        if (_enemyStateMachine.CanRun)
            Animator.SetTrigger("run");
        else if (_enemyStateMachine.CanJog)
            Animator.SetTrigger("jog");
        else
            Animator.SetTrigger("walk");
    }

    // Leave positioning to the spawn point during a scripted entrance.
    private IEnumerator ResetPos()
    {
        float timeElapsed = 0f;
        while (timeElapsed < _resetPosDuration)
        {
            transform.localPosition = Vector3.Lerp(
                transform.localPosition,
                Vector3.zero,
                _resetPosDuration <= 0f ? 1f : timeElapsed / _resetPosDuration);

            timeElapsed += Time.deltaTime;
            yield return null;
        }

        transform.localPosition = Vector3.zero;
    }

    // Use the animation's hit frame to decide what the strike hits.
    private void ZombieHit()
    {
        if (_enemyStateMachine != null && _enemyStateMachine.AttacksBlocked)
            return;

        if (_enemyStateMachine != null && _enemyStateMachine.IsConfusedAndAttackingEnemies)
        {
            if (_zombieAttackCollider != null)
                _zombieAttackCollider.TryDamageConfusedTarget();
            else
                StartPlayerAttackWindow();
            return;
        }

        if (_enemyStateMachine == null || _enemyStateMachine.EnemySpawner == null)
        {
            StartPlayerAttackWindow();
            return;
        }

        EnemySpawner spawner = _enemyStateMachine.EnemySpawner;

        if (_enemyStateMachine.IsBreakingBarrier && spawner.BarrierHealth > 0)
        {
            spawner.ZombieBarrierHit();
            return;
        }

        if (_enemyStateMachine.IsAttackingPlayer || spawner.BarrierHealth <= 0)
            StartPlayerAttackWindow();
    }

    // Restart the hit window so an older timer cannot disable the new swing early.
    private void StartPlayerAttackWindow()
    {
        if (_attackCollider == null)
            return;

        if (_attackWindowRoutine != null)
            StopCoroutine(_attackWindowRoutine);

        _attackWindowRoutine = StartCoroutine(PlayerAttackWindow());
    }

    // Keep the attack collider active only during the swing.
    private IEnumerator PlayerAttackWindow()
    {
        _attackCollider.enabled = true;
        yield return new WaitForSeconds(_attackColliderActiveDuration);

        if (_attackCollider != null)
            _attackCollider.enabled = false;

        _attackWindowRoutine = null;
    }

    // Close the hitbox immediately if the enemy disappears in the middle of a swing.
    private void OnDisable()
    {
        if (_attackWindowRoutine != null)
        {
            StopCoroutine(_attackWindowRoutine);
            _attackWindowRoutine = null;
        }

        if (_attackCollider != null)
            _attackCollider.enabled = false;
    }
}