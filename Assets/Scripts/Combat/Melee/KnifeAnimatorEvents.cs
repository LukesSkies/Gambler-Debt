/// Resolves knife hits on the animation cue and restores the weapon after the swing.
/// PlayerCurrentGun starts the swing. The hit event can damage enemies or request a free slot machine
/// spin.

using System;
using System.Collections.Generic;
using UnityEngine;

public class KnifeAnimatorEvents : MonoBehaviour
{
    [Header("Melee Damage")]
    [Tooltip("Base damage dealt by one knife strike. Round 1 enemies have at least 150 health in the current GameManager progression.")]
    [SerializeField, Min(1f)] private float meleeDamage = 150f;

    [Tooltip("Maximum distance from the camera to an enemy directly in front of the player.")]
    [SerializeField, Min(0.1f)] private float meleeRange = 1.8f;

    [Tooltip("Small radius around the forward knife ray for normal single-target melee.")]
    [SerializeField, Range(0f, 0.35f)] private float meleeSphereRadius = 0.12f;

    [Tooltip("Layers the melee trace can hit. Leave on Everything unless your enemy colliders use a dedicated layer mask.")]
    [SerializeField] private LayerMask meleeHitLayers = ~0;

    [Header("The Bouncer Tier 1 Arc")]
    [Tooltip("Radius of the overlap area positioned slightly in front of the camera.")]
    [SerializeField, Min(0.1f)] private float bouncerArcRadius = 1.35f;

    [Tooltip("Maximum angle either side of the camera's forward direction.")]
    [SerializeField, Range(10f, 90f)] private float bouncerArcHalfAngle = 55f;

    [Tooltip("The Bouncer can hit up to three separate enemies per swing.")]
    [SerializeField, Range(1, 3)] private int bouncerMaximumTargets = 3;

    [Header("Debug")]
    [SerializeField] private bool drawMeleeDebugRay;

    private PlayerCurrentGun _playerCurrentGun;
    private Points _playerPoints;
    private PlayerHP _playerHealth;
    private Transform _playerRoot;
    private Camera _playerCamera;
    private bool _hasHitThisSwing;
    private bool _warnedMissingPoints;
    private bool _warnedMissingPlayerHealth;

    private void Awake()
    {
        ResolvePlayerReferences();
    }

    // Find the camera, scoring and health components used by the swing and free spin requests.
    private void ResolvePlayerReferences()
    {
        if (_playerRoot == null)
            _playerRoot = transform.root;

        if (_playerCurrentGun == null)
        {
            _playerCurrentGun = GetComponentInParent<PlayerCurrentGun>();

            if (_playerCurrentGun == null && _playerRoot != null)
                _playerCurrentGun = _playerRoot.GetComponentInChildren<PlayerCurrentGun>(true);
        }

        if (_playerPoints == null && _playerCurrentGun != null)
            _playerPoints = _playerCurrentGun.GetComponent<Points>();

        if (_playerPoints == null && _playerCurrentGun != null)
            _playerPoints = _playerCurrentGun.GetComponentInParent<Points>();

        if (_playerPoints == null && _playerCurrentGun != null)
            _playerPoints = _playerCurrentGun.GetComponentInChildren<Points>(true);

        if (_playerPoints == null && _playerRoot != null)
            _playerPoints = _playerRoot.GetComponent<Points>();

        if (_playerPoints == null && _playerRoot != null)
            _playerPoints = _playerRoot.GetComponentInChildren<Points>(true);

        if (_playerHealth == null && _playerCurrentGun != null)
            _playerHealth = _playerCurrentGun.GetComponent<PlayerHP>();

        if (_playerHealth == null && _playerCurrentGun != null)
            _playerHealth = _playerCurrentGun.GetComponentInParent<PlayerHP>();

        if (_playerHealth == null && _playerCurrentGun != null)
            _playerHealth = _playerCurrentGun.GetComponentInChildren<PlayerHP>(true);

        if (_playerHealth == null && _playerRoot != null)
            _playerHealth = _playerRoot.GetComponent<PlayerHP>();

        if (_playerHealth == null && _playerRoot != null)
            _playerHealth = _playerRoot.GetComponentInChildren<PlayerHP>(true);

        if (_playerCamera == null && _playerCurrentGun != null)
            _playerCamera = _playerCurrentGun.GetComponentInChildren<Camera>(true);

        if (_playerCamera == null && _playerRoot != null)
            _playerCamera = _playerRoot.GetComponentInChildren<Camera>(true);

        if (_playerCamera == null)
            _playerCamera = Camera.main;
    }

    // SWING SETUP
    // Reset the hit guard once per swing so repeated animation events cannot deal damage twice.
    public void BeginSwing()
    {
        _hasHitThisSwing = false;
        ResolvePlayerReferences();
    }

    // Try the Bouncer arc first, then use the single target trace if the arc found nothing.
    public void TakeDamage()
    {
        if (_hasHitThisSwing)
            return;

        _hasHitThisSwing = true;
        ResolvePlayerReferences();

        if (_playerCamera == null)
        {
            Debug.LogError($"{name}: Knife melee cannot run because no player camera was found.", this);
            return;
        }

        PerkSystemManager perkManager = PerkSystemManager.Instance;
        int bouncerTier = perkManager != null
            ? perkManager.GetOwnedTier(PerkEffectType.TheBouncer)
            : 0;

        if (bouncerTier >= 1 && TryHitBouncerArc(perkManager))
            return;

        TryHitSingleTarget(perkManager);
    }

    // Check multiple targets inside the Bouncer swing.
    private bool TryHitBouncerArc(PerkSystemManager perkManager)
    {
        Vector3 origin = _playerCamera.transform.position;
        Vector3 forward = _playerCamera.transform.forward;
        Vector3 arcCentre = origin + forward * (meleeRange * 0.55f);

        Collider[] nearbyColliders = Physics.OverlapSphere(
            arcCentre,
            bouncerArcRadius,
            meleeHitLayers,
            QueryTriggerInteraction.Ignore);

        HashSet<EnemyHealth> uniqueEnemies = new HashSet<EnemyHealth>();
        List<EnemyHealth> candidates = new List<EnemyHealth>();

        for (int i = 0; i < nearbyColliders.Length; i++)
        {
            Collider candidateCollider = nearbyColliders[i];
            if (candidateCollider == null || IsPlayerCollider(candidateCollider))
                continue;

            EnemyHealth enemy = candidateCollider.GetComponentInParent<EnemyHealth>();
            if (enemy == null || enemy.Health <= 0f || uniqueEnemies.Contains(enemy))
                continue;

            Vector3 targetPoint = candidateCollider.bounds.center;
            Vector3 toTarget = targetPoint - origin;
            float distance = toTarget.magnitude;
            if (distance > meleeRange || distance <= 0.001f)
                continue;

            if (Vector3.Angle(forward, toTarget) > bouncerArcHalfAngle)
                continue;

            if (!HasLineOfSightToEnemy(origin, targetPoint, distance, enemy))
                continue;

            uniqueEnemies.Add(enemy);
            candidates.Add(enemy);
        }

        if (candidates.Count == 0)
            return false;

        candidates.Sort((a, b) =>
        {
            float aDistance = (a.transform.position - origin).sqrMagnitude;
            float bDistance = (b.transform.position - origin).sqrMagnitude;
            return aDistance.CompareTo(bDistance);
        });

        int targetsToHit = Mathf.Min(Mathf.Clamp(bouncerMaximumTargets, 1, 3), candidates.Count);
        for (int i = 0; i < targetsToHit; i++)
            DamageEnemy(candidates[i], perkManager);

        if (drawMeleeDebugRay)
            Debug.DrawRay(origin, forward * meleeRange, Color.cyan, 0.5f);

        return true;
    }

    // Reject enemies hidden behind an obstruction.
    private bool HasLineOfSightToEnemy(
        Vector3 origin,
        Vector3 targetPoint,
        float distance,
        EnemyHealth expectedEnemy)
    {
        Vector3 direction = (targetPoint - origin).normalized;
        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            direction,
            distance + 0.05f,
            meleeHitLayers,
            QueryTriggerInteraction.Ignore);

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i].collider;
            if (hitCollider == null || IsPlayerCollider(hitCollider))
                continue;

            EnemyHealth firstEnemy = hitCollider.GetComponentInParent<EnemyHealth>();
            return firstEnemy == expectedEnemy;
        }

        return false;
    }

    // Check the first valid object ahead for an enemy or a slot machine.
    private void TryHitSingleTarget(PerkSystemManager perkManager)
    {
        Ray ray = new Ray(_playerCamera.transform.position, _playerCamera.transform.forward);
        RaycastHit[] hits = meleeSphereRadius > 0f
            ? Physics.SphereCastAll(
                ray,
                meleeSphereRadius,
                meleeRange,
                meleeHitLayers,
                QueryTriggerInteraction.Ignore)
            : Physics.RaycastAll(
                ray,
                meleeRange,
                meleeHitLayers,
                QueryTriggerInteraction.Ignore);

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        if (drawMeleeDebugRay)
            Debug.DrawRay(ray.origin, ray.direction * meleeRange, Color.red, 0.5f);

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i].collider;
            if (hitCollider == null || IsPlayerCollider(hitCollider))
                continue;

            NewSlotMachine slotMachine = hitCollider.GetComponent<NewSlotMachine>();
            if (slotMachine == null)
                slotMachine = hitCollider.GetComponentInParent<NewSlotMachine>();

            if (slotMachine != null)
            {
                if (_playerPoints == null && !_warnedMissingPoints)
                {
                    _warnedMissingPoints = true;
                    Debug.LogError(
                        $"{name}: Melee hit a slot machine, but this player has no Points component available. " +
                        "Place Points on PlayerCurrentGun, its parent, or a child of the player.",
                        this);
                }

                if (_playerHealth == null && !_warnedMissingPlayerHealth)
                {
                    _warnedMissingPlayerHealth = true;
                    Debug.LogError(
                        $"{name}: Melee hit a slot machine, but this player has no PlayerHP component available. " +
                        "Place PlayerHP on the player root or one of its children.",
                        this);
                }

                slotMachine.TryStartMeleeFreeSpin(_playerPoints, _playerHealth);
                return;
            }

            EnemyTakeDamage hitbox = hitCollider.GetComponent<EnemyTakeDamage>();
            if (hitbox == null)
                hitbox = hitCollider.GetComponentInParent<EnemyTakeDamage>();

            EnemyHealth enemyHealth = (hitbox != null ? hitbox.EnemyHealth : null)
                ?? hitCollider.GetComponentInParent<EnemyHealth>();

            if (enemyHealth != null)
            {
                if (_playerPoints == null && !_warnedMissingPoints)
                {
                    _warnedMissingPoints = true;
                    Debug.LogError(
                        $"{name}: Knife hit an enemy, but could not find this player's Points component. " +
                        "Place Points on the PlayerCurrentGun object, its parent, or a child of the player. " +
                        "The enemy will still take damage, but cannot award score until this is fixed.",
                        this);
                }

                DamageEnemy(enemyHealth, perkManager);
                return;
            }

            return;
        }
    }

    // DAMAGE AND REWARDS
    // Apply perk bonuses and melee scoring, then check whether the kill triggers Bouncer.
    private void DamageEnemy(EnemyHealth enemyHealth, PerkSystemManager perkManager)
    {
        if (enemyHealth == null || enemyHealth.Health <= 0f)
            return;

        GameManager gameManager = GameManager.Instance;
        float damage = meleeDamage;

        if (gameManager != null && gameManager.Round <= 1)
            damage = Mathf.Max(damage, gameManager.GetZombieHealth(1));

        float damageMultiplier = perkManager != null
            ? perkManager.GetMeleeDamageMultiplier(enemyHealth, _playerHealth) *
              perkManager.GetTheMixerWeaponDamageMultiplier(enemyHealth)
            : 1f;

        int damageHitPoints = gameManager != null
            ? gameManager.GetDamageHitPoints()
            : 10;
        int meleeKillPoints = gameManager != null
            ? gameManager.GetMeleeKillPoints()
            : 130;

        float healthBeforeDamage = enemyHealth.Health;
        Vector3 enemyPosition = enemyHealth.transform.position;
        if (perkManager != null)
        {
            perkManager.NotifyTheMixerDifferentDamageSourceHit(
                enemyHealth, enemyPosition, _playerPoints);
        }

        enemyHealth.TakeDamageWithScoring(
            damage,
            damageMultiplier,
            _playerPoints,
            null,
            damageHitPoints,
            0,
            meleeKillPoints,
            true);

        if (healthBeforeDamage > 0f && enemyHealth.Health <= 0f && perkManager != null)
        {
            Vector3 playerPosition = _playerHealth != null
                ? _playerHealth.transform.position
                : transform.root.position;
            perkManager.NotifyBouncerMeleeKill(_playerHealth, playerPosition);
        }
    }

    private bool IsPlayerCollider(Collider collider)
    {
        return collider != null && _playerRoot != null &&
               (collider.transform == _playerRoot || collider.transform.IsChildOf(_playerRoot));
    }

    // Return control to the equipped weapon.
    public void ResetGun()
    {
        if (_playerCurrentGun != null)
            _playerCurrentGun.KnifeGunReset();

        _hasHitThisSwing = false;
    }
}