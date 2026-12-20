/// Handles projectile impacts, blast damage and points for the shooter.
/// Gun supplies the shooter's details at launch. EnemyHealth receives one damage event per target.

using System.Collections.Generic;
using UnityEngine;
using Biostart.Impact;

public class Bullet : MonoBehaviour
{
    private Rigidbody _rb;

    [SerializeField] private GameObject _metalSparks;
    [SerializeField] private GameObject _bulletHole;
    [SerializeField] private LayerMask _enemyLayer;

    [SerializeField, Range(0f, 1f)] private float _bounciness;
    [SerializeField] private bool _useGravity;

    public float BulletDamage;
    public float HeadDamageMultiplier;
    public float ChestDamageMultiplier;
    public float AbdomenDamageMultiplier;
    [SerializeField] private float _explosionRange;

    [SerializeField] private int _maxCollisions;
    [SerializeField] private float _maxLifetime;
    [SerializeField] private bool _explodeOnTouch = true;
    [SerializeField] private float _bulletHoleDelay;

    private int _collisions;
    private PhysicsMaterial _physicsMaterial;
    public Vector3 ExplosionNormal;

    [HideInInspector] public Points PointsScript;

    private Gun _hairOfTheDogOwner;
    private int _hairOfTheDogShotId;
    private GunSettings _scoringWeaponSettings;
    private bool _hasExploded;

    // Carry the repeat hit settings from the weapon into the projectile.
    public void ConfigureHairOfTheDog(Gun owner, int shotId)
    {
        _hairOfTheDogOwner = owner;
        _hairOfTheDogShotId = shotId;
    }

    // Keep the shooter's scoring details with the projectile.
    public void ConfigureScoring(Points scoringPlayer, GunSettings weaponSettings)
    {
        PointsScript = scoringPlayer;
        _scoringWeaponSettings = weaponSettings;
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        IgnorePlayerBlockWallCollisions();
    }

    // Set the bounce material and collision exceptions before the first impact.
    private void Start()
    {
        _physicsMaterial = new PhysicsMaterial
        {
            bounciness = _bounciness,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Maximum
        };

        if (GameManager.Instance != null && GameManager.Instance.ZombieSpawnBarriers != null)
        {
            Collider bulletCollider = GetComponent<Collider>();
            foreach (GameObject zombieBarrier in GameManager.Instance.ZombieSpawnBarriers)
            {
                if (zombieBarrier == null || bulletCollider == null)
                    continue;

                Collider barrierCollider = zombieBarrier.GetComponent<Collider>();
                if (barrierCollider != null)
                    Physics.IgnoreCollision(barrierCollider, bulletCollider, true);
            }
        }

        SphereCollider sphereCollider = GetComponent<SphereCollider>();
        if (sphereCollider != null)
            sphereCollider.material = _physicsMaterial;

        if (_rb != null)
            _rb.useGravity = _useGravity;
    }

    // Let shots pass through walls that keep players out of spawn areas.
    private void IgnorePlayerBlockWallCollisions()
    {
        Collider bulletCollider = GetComponent<Collider>();
        if (bulletCollider == null)
            return;

        int playerBlockWallLayer = LayerMask.NameToLayer("PlayerOnlyWall");
        Collider[] sceneColliders = FindObjectsByType<Collider>(FindObjectsSortMode.None);

        for (int i = 0; i < sceneColliders.Length; i++)
        {
            Collider wallCollider = sceneColliders[i];
            if (wallCollider == null || wallCollider == bulletCollider)
                continue;

            if (IsPlayerBlockWall(wallCollider, playerBlockWallLayer))
                Physics.IgnoreCollision(bulletCollider, wallCollider, true);
        }
    }

    private static bool IsPlayerBlockWall(Collider collider, int playerBlockWallLayer)
    {
        if (collider == null)
            return false;

        Transform current = collider.transform;
        while (current != null)
        {
            if (current.name == "PlayerBlockWall")
                return true;

            if (playerBlockWallLayer >= 0 && current.gameObject.layer == playerBlockWallLayer)
                return true;

            current = current.parent;
        }

        return false;
    }

    // Detonate when the projectile runs out of flight time.
    private void Update()
    {
        if (_hasExploded)
            return;

        _maxLifetime -= Time.deltaTime;
        if (_maxLifetime <= 0f)
            Explode(0);
    }

    // IMPACT AND DAMAGE
    // Guard against a collision and the lifetime timer both resolving the same projectile.
    private void Explode(int layer, Vector3? explosionPosition = null)
    {
        if (_hasExploded)
            return;

        _hasExploded = true;
        Vector3 spawnPosition = explosionPosition ?? transform.position;

        if (_metalSparks != null && layer != 11)
        {
            GameObject explosion = Instantiate(_metalSparks, spawnPosition, Quaternion.identity);
            explosion.transform.forward = ExplosionNormal;
        }

        if (_bulletHole != null && layer != 11)
        {
            GameObject bulletHole = Instantiate(_bulletHole, spawnPosition, Quaternion.identity);
            bulletHole.transform.rotation = Quaternion.LookRotation(-ExplosionNormal)
                * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            Destroy(bulletHole, _bulletHoleDelay);
        }

        ApplyDamageToUniqueEnemies(spawnPosition);
        Destroy(gameObject);
    }

    // Count each enemy once even when the blast touches several body parts.
    private void ApplyDamageToUniqueEnemies(Vector3 explosionPosition)
    {
        Collider[] enemies = Physics.OverlapSphere(
            explosionPosition,
            _explosionRange,
            _enemyLayer,
            QueryTriggerInteraction.Ignore);

        Dictionary<EnemyHealth, EnemyTakeDamage> targets =
            new Dictionary<EnemyHealth, EnemyTakeDamage>();

        for (int i = 0; i < enemies.Length; i++)
        {
            Collider enemyCollider = enemies[i];
            if (enemyCollider == null)
                continue;

            EnemyTakeDamage hitbox = enemyCollider.GetComponent<EnemyTakeDamage>();
            if (hitbox == null)
                hitbox = enemyCollider.GetComponentInParent<EnemyTakeDamage>();

            EnemyHealth enemyHealth = (hitbox != null ? hitbox.EnemyHealth : null)
                ?? enemyCollider.GetComponentInParent<EnemyHealth>();

            if (enemyHealth == null)
                continue;

            if (!targets.TryGetValue(enemyHealth, out EnemyTakeDamage existingHitbox))
            {
                targets.Add(enemyHealth, hitbox);
            }
            else if (hitbox != null &&
                     hitbox.BulletBodyType == EnemyTakeDamage.BodyType.Head &&
                     (existingHitbox == null || existingHitbox.BulletBodyType != EnemyTakeDamage.BodyType.Head))
            {
                targets[enemyHealth] = hitbox;
            }
        }

        GameManager gameManager = GameManager.Instance;
        int hitPoints = gameManager != null ? gameManager.GetBulletHitPoints() : 10;

        foreach (KeyValuePair<EnemyHealth, EnemyTakeDamage> target in targets)
        {
            EnemyHealth enemyHealth = target.Key;
            EnemyTakeDamage hitbox = target.Value;
            if (enemyHealth == null)
                continue;

            float bodyMultiplier = ChestDamageMultiplier;
            bool headshot = false;

            if (hitbox != null)
            {
                switch (hitbox.BulletBodyType)
                {
                    case EnemyTakeDamage.BodyType.Head:
                        bodyMultiplier = HeadDamageMultiplier;
                        headshot = true;
                        break;
                    case EnemyTakeDamage.BodyType.Abdomen:
                        bodyMultiplier = AbdomenDamageMultiplier;
                        break;
                    default:
                        bodyMultiplier = ChestDamageMultiplier;
                        break;
                }
            }

            float repeatHitMultiplier = _hairOfTheDogOwner != null
                ? _hairOfTheDogOwner.GetHairOfTheDogRepeatHitMultiplier(
                    enemyHealth,
                    _hairOfTheDogShotId)
                : 1f;

            int killPoints = headshot
                ? (gameManager != null ? gameManager.GetHeadshotKillPoints() : 100)
                : (gameManager != null ? gameManager.GetStandardKillPoints() : 60);

            PerkSystemManager perkManager = PerkSystemManager.Instance;
            Vector3 enemyPosition = enemyHealth.transform.position;
            float mixerMultiplier = perkManager != null
                ? perkManager.GetTheMixerWeaponDamageMultiplier(enemyHealth)
                : 1f;

            if (perkManager != null)
            {
                perkManager.NotifyTheMixerDifferentDamageSourceHit(
                    enemyHealth, enemyPosition, PointsScript);
            }

            enemyHealth.TakeDamageWithScoring(
                BulletDamage,
                bodyMultiplier * repeatHitMultiplier * mixerMultiplier,
                PointsScript,
                _scoringWeaponSettings,
                hitPoints,
                _scoringWeaponSettings != null
                    ? _scoringWeaponSettings.MaximumBulletHitPointsPerEnemy
                    : 100,
                killPoints,
                true);

            if (perkManager != null && enemyHealth.Health > 0f)
            {
                perkManager.TryIgniteWithTequilaSunrise(
                    enemyHealth,
                    _hairOfTheDogOwner,
                    PointsScript);
            }
        }
    }

    // Use the impact settings to decide whether to explode now or allow another bounce.
    private void OnCollisionEnter(Collision collision)
    {
        if (_hasExploded || collision == null || collision.contactCount == 0)
            return;

        _collisions++;
        ContactPoint contact = collision.contacts[0];
        ExplosionNormal = contact.normal;

        Transform hitTransform = collision.transform;
        bool hitEnemy = false;
        while (hitTransform != null)
        {
            if (hitTransform.gameObject.layer == 11)
            {
                hitEnemy = true;
                ImpactEffect impact = hitTransform.GetComponent<ImpactEffect>();
                if (impact != null)
                    impact.SpawnBloodEffect(transform.position, contact.normal);
                break;
            }

            hitTransform = hitTransform.parent;
        }

        if (_explodeOnTouch)
            Explode(hitEnemy ? 11 : collision.gameObject.layer, contact.point);
        else if (_collisions >= _maxCollisions)
            Explode(hitEnemy ? 11 : collision.gameObject.layer, contact.point);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, _explosionRange);
    }
}