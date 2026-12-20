/// Applies damage during an enemy's attack window to a player or a confusion target.
/// EnemyAnimation opens the hitbox briefly. Both new contacts and targets already inside can register a
/// hit.

using System.Collections.Generic;
using UnityEngine;

public class ZombieAttackCollider : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _zombieDamage = 50f;
    [SerializeField, Min(0.1f)] private float _damageCooldown = 0.85f;

    private readonly Dictionary<int, float> _nextDamageTimeByTarget = new Dictionary<int, float>();
    private EnemyAI _ownerEnemyAI;

    private void Awake()
    {
        _ownerEnemyAI = GetComponentInParent<EnemyAI>();
    }

    // Check for the enemy targeted by Mind Eraser.
    public void TryDamageConfusedTarget()
    {
        if (_ownerEnemyAI == null || _ownerEnemyAI.AttacksBlocked || !_ownerEnemyAI.IsConfusedAndAttackingEnemies)
            return;

        EnemyHealth targetEnemy = _ownerEnemyAI.ConfusedTarget;
        if (targetEnemy == null || targetEnemy.Health <= 0f)
            return;

        int enemyId = targetEnemy.GetInstanceID();
        if (_nextDamageTimeByTarget.TryGetValue(enemyId, out float nextDamageTime) &&
            Time.time < nextDamageTime)
            return;

        targetEnemy.TakeDamage(_zombieDamage, 1f);
        _nextDamageTimeByTarget[enemyId] = Time.time + _damageCooldown;
    }

    // Check a player who enters during the active part of the attack.
    private void OnTriggerEnter(Collider other)
    {
        TryDamagePlayer(other);
    }

    // Catch targets already inside the hitbox when the swing starts.
    private void OnTriggerStay(Collider other)
    {
        TryDamagePlayer(other);
    }

    // Validate the target and the hit timing before sending damage to PlayerHP.
    private void TryDamagePlayer(Collider other)
    {
        if (other == null || (_ownerEnemyAI != null && _ownerEnemyAI.AttacksBlocked))
            return;

        if (_ownerEnemyAI != null && _ownerEnemyAI.IsConfusedAndAttackingEnemies)
        {
            EnemyHealth targetEnemy = other.GetComponentInParent<EnemyHealth>();
            if (targetEnemy == null || targetEnemy.Health <= 0f ||
                targetEnemy != _ownerEnemyAI.ConfusedTarget)
                return;

            int enemyId = targetEnemy.GetInstanceID();
            if (_nextDamageTimeByTarget.TryGetValue(enemyId, out float enemyNextDamageTime) &&
                Time.time < enemyNextDamageTime)
                return;

            targetEnemy.TakeDamage(_zombieDamage, 1f);
            _nextDamageTimeByTarget[enemyId] = Time.time + _damageCooldown;
            return;
        }

        PlayerHP playerHP = other.GetComponentInParent<PlayerHP>();
        if (playerHP == null || !playerHP.isActiveAndEnabled)
            return;

        int playerId = playerHP.GetInstanceID();
        if (_nextDamageTimeByTarget.TryGetValue(playerId, out float nextDamageTime) &&
            Time.time < nextDamageTime)
        {
            return;
        }

        playerHP.TakeDamage(_zombieDamage);
        _nextDamageTimeByTarget[playerId] = Time.time + _damageCooldown;
    }
}