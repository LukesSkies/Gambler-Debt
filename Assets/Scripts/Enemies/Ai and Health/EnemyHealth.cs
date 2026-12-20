/// Tracks an enemy's health, awards hit and kill points, and handles death.
/// Body parts share this health pool. Hit rewards and kill bonuses are calculated separately.

using System.Collections.Generic;
using UnityEngine;

public class EnemyHealth : MonoBehaviour, IDamageable
{
    public float Health { get; set; }

    [SerializeField] private float _health;
    private bool _healthSet;
    private bool _deathHandled;
    private EnemyAI _enemyAI;
    private EnemyStateMachine _enemyStateMachine;
    private bool _isBurning;

    public bool IsBurning => _isBurning;

    // Update the burn state used by Tequila Sunrise when deciding if a target can ignite.
    public void SetBurning(bool burning)
    {
        _isBurning = burning && Health > 0f;
    }

    private readonly Dictionary<Points, Dictionary<int, int>> _damageHitPointsAwarded =
        new Dictionary<Points, Dictionary<int, int>>();

    public enum TypeOfEnemy
    {
        Walking,
        Running,
        Jogging
    }

    public TypeOfEnemy EnemyType;

    private void Awake()
    {
        _enemyAI = GetComponent<EnemyAI>();
        _enemyStateMachine = GetComponent<EnemyStateMachine>();

        _health = GameManager.Instance != null
            ? GameManager.Instance.GetZombieHealth(GameManager.Instance.Round)
            : Mathf.Max(1f, _health);
        Health = _health;
    }

    private void Start()
    {
        _health = GameManager.Instance != null
            ? GameManager.Instance.GetZombieHealth(GameManager.Instance.Round)
            : Mathf.Max(1f, _health);
        Health = _health;
        _healthSet = _health > 0f;
    }

    private void Update()
    {
        if (!_healthSet && _health > 0f)
        {
            Health = _health;
            _healthSet = true;
        }
    }

    private void OnValidate()
    {
        _health = Mathf.Max(0f, _health);
        Health = _health;
    }

    // DAMAGE
    // Use the standard damage path when the caller supplies no scoring details.
    public void TakeDamage(float amount, float damageMultiplier)
    {
        ApplyDamageInternal(
            amount,
            damageMultiplier,
            null,
            null,
            0,
            0,
            0,
            false,
            null,
            false);
    }

    // Pass the attacker, hit allowance and kill reward into the shared damage calculation.
    public void TakeDamageWithScoring(
        float amount,
        float damageMultiplier,
        Points scoringPlayer,
        GunSettings scoringWeapon,
        int hitPointsPerDamageEvent,
        int maximumHitPointsPerEnemy,
        int killRewardPoints,
        bool awardHitPoints,
        PlayerHP bloodReloadOwner = null,
        bool wasBloodReloadAmmo = false)
    {
        ApplyDamageInternal(
            amount,
            damageMultiplier,
            scoringPlayer,
            scoringWeapon,
            hitPointsPerDamageEvent,
            maximumHitPointsPerEnemy,
            killRewardPoints,
            awardHitPoints,
            bloodReloadOwner,
            wasBloodReloadAmmo);
    }

    // Process hits from all damage sources through the same health calculation.
    private void ApplyDamageInternal(
        float amount,
        float damageMultiplier,
        Points scoringPlayer,
        GunSettings scoringWeapon,
        int hitPointsPerDamageEvent,
        int maximumHitPointsPerEnemy,
        int killRewardPoints,
        bool awardHitPoints,
        PlayerHP bloodReloadOwner,
        bool wasBloodReloadAmmo)
    {
        if (_deathHandled || _health <= 0f)
            return;

        bool wasConfusedAtDeath = _enemyAI != null && _enemyAI.IsConfused;
        float finalDamage = Mathf.Max(0f, amount) * Mathf.Max(0f, damageMultiplier);
        if (finalDamage <= 0f)
            return;

        PlayerHP scoringPlayerHP = scoringPlayer != null
            ? scoringPlayer.GetComponentInParent<PlayerHP>()
            : null;
        PlayerHP combatOwner = bloodReloadOwner != null
            ? bloodReloadOwner
            : scoringPlayerHP;

        float actualDamage = Mathf.Min(finalDamage, _health);
        if (combatOwner != null)
            combatOwner.RegisterBloodReloadDamage(actualDamage);

        _health = Mathf.Max(0f, _health - finalDamage);
        Health = _health;

        // A lethal hit earns its kill reward only. Earlier hits still count towards the weapon cap.
        if (_health > 0f && awardHitPoints && scoringPlayer != null && hitPointsPerDamageEvent > 0)
        {
            AwardCappedDamageHitPoints(
                scoringPlayer,
                scoringWeapon,
                hitPointsPerDamageEvent,
                maximumHitPointsPerEnemy);
        }

        if (_health > 0f)
            return;

        _deathHandled = true;

        // Credit the lethal hit once, even if the weapon pays no points.
        if (combatOwner != null)
            combatOwner.RegisterConfirmedKill();

        _isBurning = false;

        if (scoringPlayer != null && killRewardPoints > 0)
            scoringPlayer.AddPoints(killRewardPoints);

        if (PerkSystemManager.Instance != null)
        {
            PerkSystemManager.Instance.NotifyConfirmedEnemyKill();
            PerkSystemManager.Instance.NotifyMindEraserEnemyKilled(
                this,
                wasConfusedAtDeath,
                scoringPlayer != null,
                transform.position);
            PerkSystemManager.Instance.NotifyEnemyDeathForBloodyMaryAndMixer(
                this,
                transform.position);
        }

        Death();
    }

    // Limit hit points separately for each player and damage source. The cap never reduces a kill reward.
    private void AwardCappedDamageHitPoints(
        Points scoringPlayer,
        GunSettings scoringWeapon,
        int pointsPerHit,
        int maximumPointsForThisEnemy)
    {
        if (scoringPlayer == null || pointsPerHit <= 0)
            return;

        // An uncapped source can keep awarding points on every hit.
        if (maximumPointsForThisEnemy <= 0)
        {
            scoringPlayer.AddPoints(pointsPerHit);
            return;
        }

        int weaponKey = scoringWeapon != null ? scoringWeapon.GetInstanceID() : 0;

        if (!_damageHitPointsAwarded.TryGetValue(scoringPlayer, out Dictionary<int, int> pointsBySource))
        {
            pointsBySource = new Dictionary<int, int>();
            _damageHitPointsAwarded.Add(scoringPlayer, pointsBySource);
        }

        pointsBySource.TryGetValue(weaponKey, out int alreadyAwarded);
        int remainingAllowance = Mathf.Max(0, maximumPointsForThisEnemy - alreadyAwarded);
        int pointsToAward = Mathf.Min(pointsPerHit, remainingAllowance);

        if (pointsToAward <= 0)
            return;

        pointsBySource[weaponKey] = alreadyAwarded + pointsToAward;
        scoringPlayer.AddPoints(pointsToAward);
    }

    public void Heal(float amount)
    {
    }

    // DEATH
    // Update the active enemy counts and remove the enemy from its gateway before cleanup.
    private void Death()
    {
        if (ZombieSpawner.Instance != null)
        {
            ZombieSpawner.Instance.CurrentZombieCount--;
            ZombieSpawner.Instance.RoundZombieCount--;

            switch (EnemyType)
            {
                case TypeOfEnemy.Walking:
                    ZombieSpawner.Instance.CurrentWalkingZombieCount--;
                    ZombieSpawner.Instance.RoundZombieWalkingCount--;
                    break;
                case TypeOfEnemy.Running:
                    ZombieSpawner.Instance.CurrentRunningZombieCount--;
                    ZombieSpawner.Instance.RoundZombieRunningCount--;
                    break;
                case TypeOfEnemy.Jogging:
                    ZombieSpawner.Instance.CurrentJoggingZombieCount--;
                    ZombieSpawner.Instance.RoundZombieJoggingCount--;
                    break;
            }
        }

        EnemySpawner spawner = null;
        if (_enemyAI != null)
            spawner = _enemyAI.EnemySpawner;
        if (spawner == null && _enemyStateMachine != null)
            spawner = _enemyStateMachine.EnemySpawner;

        if (spawner != null && spawner.ZombiesInSpawner != null)
            spawner.ZombiesInSpawner.Remove(transform);

        Destroy(gameObject);
    }
}