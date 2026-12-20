/// Runs the older enemy behaviour for approaching barriers and chasing players.
/// This controller disables itself when EnemyAI is present so only one script steers the agent.

using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.AI;
using UnityHFSM;
using UnityHFSM.Visualization;

public class EnemyStateMachine : MonoBehaviour
{
    public bool FinishedSpawning;
    public bool EnemyInSpawner;
    public bool CanRun;
    private bool _walkedToBarriers;

    private NavMeshAgent _agent;

    private EnemyAnimation _enemyAnimation;
    public EnemySpawner EnemySpawner;

    private StateMachine _zombieFSM;

    private GameObject _barrierObject;
    private GameObject _player;

    [SerializeField] private Animator _debugAnimator;

    public List<Collider> EnemyColliders;

    // Avoid giving the navigation agent competing orders when EnemyAI is present.
    void Awake()
    {
        if (GetComponentInParent<EnemyAI>() != null || GetComponentInChildren<EnemyAI>(true) != null)
        {
            enabled = false;
            return;
        }

        _agent = GetComponent<NavMeshAgent>();
        _zombieFSM = new StateMachine();
        _enemyAnimation = transform.GetChild(0).GetComponent<EnemyAnimation>();
        EnemySpawner = transform.parent.transform.parent.transform.parent.GetComponent<EnemySpawner>();
        _barrierObject = EnemySpawner.MovePoint;
        _player = GameObject.Find("NewPlayer0");
    }

    // Build the state machine and its transitions here. Update runs the active state's logic.
    private void Start()
    {
        FinishedSpawning = false;
        EnemyInSpawner = true;
        _walkedToBarriers = false;

        _zombieFSM.AddState("Spawn");

        _zombieFSM.AddState("WalkToBarriers",
            onEnter: state => WalkToBarriers(),
            onLogic: state =>
            {
                if (_walkedToBarriers)
                    FinishedWalkingToBarriers();
            });

        _zombieFSM.AddState("BreakingBarriers",
            onEnter: state =>
            {
                _agent.isStopped = true;
                _agent.ResetPath();
                _enemyAnimation.Animator.SetBool("hit", true);
            },
            onLogic: state =>
            {
                if (EnemySpawner.BarrierHealth == 0)
                    BarrierBroken();
            });

        _zombieFSM.AddState("WalkToPlayer",
            onEnter: state =>
            {
                SetWalkTrigger();
            },

            onLogic: state =>
            {
                MoveToPlayer();
            });

        _zombieFSM.AddState("RunToPlayer",
            onEnter: state =>
            {
                SetWalkTrigger();
            },

            onLogic: state =>
            {
                MoveToPlayer();
            });
        _zombieFSM.AddState("HitPlayer",
            onEnter: state =>
            {
                _enemyAnimation.Animator.SetBool("hit", true);
            },

            onExit: state =>
            {
                _enemyAnimation.Animator.SetBool("hit", false);
            });

        _zombieFSM.AddTransition(
            "Spawn",
            "WalkToPlayer",
            transition => FinishedSpawning != false && CanRun != true && EnemySpawner.BarrierHealth <= 0
            );

        _zombieFSM.AddTransition(
            "Spawn",
            "RunToPlayer",
            transition => FinishedSpawning != false && CanRun != false && EnemySpawner.BarrierHealth <= 0
            );

        _zombieFSM.AddTransition(
            "Spawn",
            "WalkToBarriers",
            transition => FinishedSpawning != false && CanRun != true && EnemySpawner.BarrierHealth > 0
            );

        _zombieFSM.AddTransition(
            "WalkToBarriers",
            "BreakingBarriers",
            transition => _walkedToBarriers != false
            );

        _zombieFSM.AddTransition(
            "BreakingBarriers",
            "WalkToPlayer",
            transition => EnemySpawner.BarrierHealth <= 0 && EnemyInSpawner != true && CanRun != true
            );

        _zombieFSM.AddTransition(
            "BreakingBarriers",
            "RunToPlayer",
            transition => EnemySpawner.BarrierHealth <= 0 && EnemyInSpawner != true && CanRun != false
            );

        _zombieFSM.AddTransition(
            "WalkToPlayer",
            "BreakingBarriers",
            transition => EnemySpawner.BarrierHealth > 0
        );

        _zombieFSM.AddTransition(
            "RunToPlayer",
            "BreakingBarriers",
            transition => EnemySpawner.BarrierHealth > 0
        );

        _zombieFSM.AddTransition(
            "HitPlayer",
            "BreakingBarriers",
            transition => EnemySpawner.BarrierHealth > 0
        );

        _zombieFSM.AddTransition(
            "WalkToPlayer",
            "HitPlayer",
            transition => DistanceToPlayer() <= _agent.stoppingDistance + 0.2f
        );

        _zombieFSM.AddTransition(
            "RunToPlayer",
            "HitPlayer",
            transition => DistanceToPlayer() <= _agent.stoppingDistance + 0.2f
        );

        _zombieFSM.AddTransition(
            "HitPlayer",
            "WalkToPlayer",
            transition => DistanceToPlayer() > _agent.stoppingDistance + 0.2f
                       && CanRun != true
        );

        _zombieFSM.AddTransition(
            "HitPlayer",
            "RunToPlayer",
            transition => DistanceToPlayer() > _agent.stoppingDistance + 0.2f
                       && CanRun != false
        );

        _zombieFSM.SetStartState("Spawn");
        _zombieFSM.Init();

#if UNITY_EDITOR
        HfsmAnimatorGraph.CreateAnimatorFromStateMachine(
            _zombieFSM,
            outputFolderPath: "Assets/DebugAnimators",
            animatorName: "StateMachineAnimatorGraph.controller"
        );
#endif
    }

    void Update()
    {
        _zombieFSM.OnLogic();
        print(_zombieFSM.ActiveStateName);

#if UNITY_EDITOR
        HfsmAnimatorGraph.PreviewStateMachineInAnimator(_zombieFSM, _debugAnimator);
#endif
    }

    // BARRIER APPROACH
    // Send the agent towards the gateway before switching to barrier attacks.
    private void WalkToBarriers()
    {
        _agent.SetDestination(_barrierObject.transform.position);
    }

    private void FinishedWalkingToBarriers()
    {
        _agent.ResetPath();
        _enemyAnimation.Animator.SetBool("hit", true);
    }

    // Check whether the route to the player has opened.
    private void BarrierBroken()
    {
        EnemyInSpawner = false;
        _enemyAnimation.Animator.SetTrigger("walk");
    }

    private void SetWalkTrigger()
    {
        _agent.stoppingDistance = 1.5f;
        _enemyAnimation.Animator.SetTrigger("walk");
        _enemyAnimation.Animator.SetBool("hit", false);
    }

    // PLAYER PURSUIT
    // Follow the player once the gateway is clear.
    private void MoveToPlayer()
    {
        if (EnemySpawner != null && EnemySpawner.BarrierHealth > 0)
        {
            _agent.ResetPath();
            _agent.isStopped = true;
            _enemyAnimation.Animator.SetBool("hit", true);
            return;
        }

        if (_player == null || !_agent.isOnNavMesh)
            return;

        _agent.isStopped = false;
        _agent.SetDestination(_player.transform.position);
        transform.LookAt(_player.transform.position);
    }

    // TRIGGER CONTACTS
    // Track trigger contact during the approach to the barrier.
    private void OnTriggerEnter(Collider other)
    {
        if (other.tag == "EnemySpawn")
        {
            EnemyInSpawner = true;
        }
        if (other.name == "MovePoint")
        {
            _walkedToBarriers = true;
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.tag == "EnemySpawn")
        {
            if (FinishedSpawning)
            {
                transform.parent = null;
            }
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.tag == "EnemySpawn")
        {
            EnemyInSpawner = false;
        }
    }

    private float DistanceToPlayer()
    {
        return Vector3.Distance(transform.position, _player.transform.position);
    }

    // BARRIER COLLISION
    // Change collision handling for the enemy's registered body parts.
    public void DisableBarrierCollider(Collider barrier)
    {
        foreach (Collider enemyColliders in EnemyColliders)
        {
            Physics.IgnoreCollision(barrier, enemyColliders, true);
        }
    }

    public void EnableBarrierCollider(Collider barrier)
    {
        foreach (Collider enemyColliders in EnemyColliders)
        {
            Physics.IgnoreCollision(barrier, enemyColliders, false);
        }
    }
}