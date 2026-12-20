/// Handles grenade bounces, fuse timing, blast damage and cleanup.
/// Grenade passes in the remaining fuse. The solid collider handles bounces and the trigger detects blast
/// victims.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(Rigidbody))]
public sealed class GrenadeExplode : MonoBehaviour
{
    [Header("Fuse & Explosion")]
    [FormerlySerializedAs("_timeUntilExplode")]
    [SerializeField, Min(0.05f)] private float fuseDuration = 3f;
    [FormerlySerializedAs("_particles")]
    [SerializeField] private GameObject explosionParticles;
    [SerializeField, Min(0.1f)] private float explosionRadius = 4.5f;

    [Header("Enemy Damage")]
    [Tooltip("Base enemy blast damage. The final damage is base + current round + a random bonus from 100 to 199.")]
    [SerializeField, Min(0f)] private float baseEnemyDamage = 300f;
    [SerializeField, Min(100)] private int randomEnemyDamageBonusMinimum = 100;
    [SerializeField, Min(100)] private int randomEnemyDamageBonusMaximum = 199;
    [SerializeField, Min(0)] private int grenadeHitPoints = 10;
    [SerializeField, Min(0)] private int grenadeKillPoints = 100;
    [FormerlySerializedAs("damageLayers")]
    [SerializeField] private LayerMask enemyDamageLayers = ~0;

    [Header("Player Self Damage")]
    [Tooltip("Damage dealt to any player at the centre of the blast.")]
    [SerializeField, Min(0f)] private float playerDamageAtBlastCenter = 200f;
    [Tooltip("Damage dealt to any player at the outer edge of the blast radius.")]
    [SerializeField, Min(0f)] private float playerDamageAtBlastEdge = 75f;
    [SerializeField] private LayerMask playerDamageLayers = ~0;

    [Header("Explosion Lifetime")]
    [SerializeField, Min(0.01f)] private float explosionTriggerLifetime = 0.2f;

    [Header("Ricochet")]
    [SerializeField, Min(0)] private int maximumRicochets = 4;
    [SerializeField, Range(0.05f, 1f)] private float bounceVelocityRetention = 0.82f;
    [SerializeField, Min(0f)] private float minimumBounceSpeed = 0.5f;
    [Tooltip("Tangential velocity retained after the ricochet allowance has been used.")]
    [SerializeField, Range(0f, 1f)] private float postLimitSlideRetention = 0.55f;
    [SerializeField, Range(0f, 1f)] private float spinRetention = 0.8f;
    [SerializeField, Min(0f)] private float contactSeparationPadding = 0.015f;
    [SerializeField] private bool logRicochetDebug;

    [Header("Physics References")]
    [Tooltip("Assign the grenade's non-trigger collider here. It may be on a child object under the Rigidbody root.")]
    [SerializeField] private Collider physicalCollider;
    [Tooltip("Assign the child SphereCollider used for explosion damage. It is enabled only when the grenade detonates.")]
    [SerializeField] private SphereCollider explosionTrigger;

    private Rigidbody body;
    private Points scoringPlayer;
    private GrenadeInventory grenadeInventory;
    private int armedAndDangerousTier;
    private bool armedAndDangerousRefundAttempted;
    private Transform ownerRoot;
    private float fuseEndTime;
    private float rolledEnemyDamage;
    private int ricochetCount;
    private bool initialised;
    private bool detonated;
    private bool hasPrePhysicsVelocity;
    private Vector3 prePhysicsVelocity;
    private GrenadeExplosionTrigger triggerForwarder;
    private float lastCollisionHandledFixedTime = -1f;

    private readonly HashSet<EnemyHealth> damagedEnemies = new HashSet<EnemyHealth>();
    private readonly HashSet<PlayerHP> damagedPlayers = new HashSet<PlayerHP>();
    private readonly Collider[] overlapBuffer = new Collider[256];

    public int RicochetCount => ricochetCount;
    public int MaximumRicochets => maximumRicochets;
    public float BounceVelocityRetention => bounceVelocityRetention;
    public bool HasDetonated => detonated;
    public float RolledEnemyDamage => rolledEnemyDamage;
    public Rigidbody ProjectileBody => body;

    private void Awake()
    {
        ResolvePhysicsComponents();
        EnsureExplosionTrigger();
        EnsureCollisionRelays();
    }

    private void Start()
    {
        if (!initialised)
        {
            fuseEndTime = Time.time + Mathf.Max(0.05f, fuseDuration);
            initialised = true;
        }
    }

    private void OnValidate()
    {
        fuseDuration = Mathf.Max(0.05f, fuseDuration);
        explosionRadius = Mathf.Max(0.1f, explosionRadius);
        baseEnemyDamage = Mathf.Max(0f, baseEnemyDamage);
        randomEnemyDamageBonusMinimum = Mathf.Max(0, randomEnemyDamageBonusMinimum);
        randomEnemyDamageBonusMaximum = Mathf.Max(randomEnemyDamageBonusMinimum, randomEnemyDamageBonusMaximum);
        grenadeHitPoints = Mathf.Max(0, grenadeHitPoints);
        grenadeKillPoints = Mathf.Max(0, grenadeKillPoints);
        playerDamageAtBlastCenter = Mathf.Max(0f, playerDamageAtBlastCenter);
        playerDamageAtBlastEdge = Mathf.Max(0f, playerDamageAtBlastEdge);
        explosionTriggerLifetime = Mathf.Max(0.01f, explosionTriggerLifetime);
        maximumRicochets = Mathf.Max(0, maximumRicochets);
        bounceVelocityRetention = Mathf.Clamp(bounceVelocityRetention, 0.05f, 1f);
        minimumBounceSpeed = Mathf.Max(0f, minimumBounceSpeed);
        postLimitSlideRetention = Mathf.Clamp01(postLimitSlideRetention);
        spinRetention = Mathf.Clamp01(spinRetention);
        contactSeparationPadding = Mathf.Max(0f, contactSeparationPadding);
    }

    // THROW SETUP
    // Store the thrower's details and set the detonation time from the remaining fuse.
    public void Initialise(
        Points sourcePlayer,
        Transform sourceOwnerRoot,
        float remainingFuse,
        GrenadeInventory sourceGrenadeInventory = null,
        int sourceArmedAndDangerousTier = 0)
    {
        ResolvePhysicsComponents();
        EnsureExplosionTrigger();
        EnsureCollisionRelays();

        scoringPlayer = sourcePlayer;
        ownerRoot = sourceOwnerRoot;
        grenadeInventory = sourceGrenadeInventory;
        armedAndDangerousTier = Mathf.Clamp(sourceArmedAndDangerousTier, 0, 3);
        armedAndDangerousRefundAttempted = false;
        fuseEndTime = Time.time + Mathf.Max(0f, remainingFuse);
        initialised = true;
        detonated = false;
        ricochetCount = 0;
        rolledEnemyDamage = 0f;
        hasPrePhysicsVelocity = false;
        damagedEnemies.Clear();
        damagedPlayers.Clear();

        body.isKinematic = false;
        body.detectCollisions = true;
        body.useGravity = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.WakeUp();

        IgnoreOwnerPhysicalCollisions();
    }

    // PROJECTILE MOTION
    // Capture the projectile's motion before the physics engine resolves a collision.
    private void FixedUpdate()
    {
        if (body == null || body.isKinematic || !body.detectCollisions)
            return;

        prePhysicsVelocity = body.linearVelocity;
        hasPrePhysicsVelocity = prePhysicsVelocity.sqrMagnitude > 0.0001f;
    }

    // Detonate when the fuse expires even if the grenade has come to rest.
    private void Update()
    {
        if (!initialised || detonated)
            return;

        if (Time.time >= fuseEndTime)
            DetonateImmediately();
    }

    // Find the Rigidbody and solid collider that should receive movement and collision callbacks.
    private void ResolvePhysicsComponents()
    {
        if (body == null)
            body = GetComponent<Rigidbody>();
        if (body == null)
            body = gameObject.AddComponent<Rigidbody>();

        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.useGravity = true;
        body.detectCollisions = true;

        if (physicalCollider == null)
        {
            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider candidate = colliders[i];
                if (candidate != null && !candidate.isTrigger)
                {
                    physicalCollider = candidate;
                    break;
                }
            }
        }

        if (physicalCollider == null)
        {
            SphereCollider fallback = gameObject.AddComponent<SphereCollider>();
            fallback.radius = 0.12f;
            physicalCollider = fallback;
            Debug.LogWarning($"{name}: No physical grenade collider was assigned. A fallback sphere collider was created.", this);
        }

        physicalCollider.isTrigger = false;

        if (physicalCollider.attachedRigidbody != body)
        {
            Debug.LogError(
                $"{name}: Physical Collider '{physicalCollider.name}' is not attached to the grenade root Rigidbody. " +
                "Remove any nested Rigidbody from the collider hierarchy and use the root Rigidbody.", this);
        }

        if ((body.constraints & RigidbodyConstraints.FreezePosition) != 0)
        {
            Debug.LogWarning($"{name}: Rigidbody has position constraints enabled. This can prevent grenade ricochets.", this);
        }
    }

    // Keep the blast area separate from the collider used for bouncing.
    private void EnsureExplosionTrigger()
    {
        if (explosionTrigger == null)
        {
            SphereCollider[] spheres = GetComponentsInChildren<SphereCollider>(true);
            for (int i = 0; i < spheres.Length; i++)
            {
                if (spheres[i] != null && spheres[i] != physicalCollider && spheres[i].isTrigger)
                {
                    explosionTrigger = spheres[i];
                    break;
                }
            }
        }

        if (explosionTrigger == null)
        {
            Transform existing = transform.Find("ExplosionTrigger");
            GameObject triggerObject;
            if (existing != null)
                triggerObject = existing.gameObject;
            else
            {
                triggerObject = new GameObject("ExplosionTrigger");
                triggerObject.transform.SetParent(transform, false);
            }

            explosionTrigger = triggerObject.GetComponent<SphereCollider>();
            if (explosionTrigger == null)
                explosionTrigger = triggerObject.AddComponent<SphereCollider>();
        }

        explosionTrigger.isTrigger = true;
        explosionTrigger.radius = explosionRadius;
        explosionTrigger.enabled = false;

        triggerForwarder = explosionTrigger.GetComponent<GrenadeExplosionTrigger>();
        if (triggerForwarder == null)
            triggerForwarder = explosionTrigger.gameObject.AddComponent<GrenadeExplosionTrigger>();
        triggerForwarder.Initialise(this);
    }

    // Forward impacts from the colliders that actually touch the environment.
    private void EnsureCollisionRelays()
    {
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        bool foundPhysicalCollider = false;

        for (int i = 0; i < colliders.Length; i++)
        {
            Collider candidate = colliders[i];
            if (candidate == null || candidate.isTrigger)
                continue;

            foundPhysicalCollider = true;
            GrenadeCollisionRelay relay = candidate.GetComponent<GrenadeCollisionRelay>();
            if (relay == null)
                relay = candidate.gameObject.AddComponent<GrenadeCollisionRelay>();

            relay.Initialise(this);
        }

        if (!foundPhysicalCollider)
            Debug.LogError($"{name}: No non-trigger physical collider exists. The grenade cannot collide or ricochet.", this);
    }

    // Prevent the projectile from bouncing off the thrower.
    private void IgnoreOwnerPhysicalCollisions()
    {
        if (ownerRoot == null)
            return;

        Collider[] ownerColliders = ownerRoot.GetComponentsInChildren<Collider>(true);
        Collider[] grenadeColliders = GetComponentsInChildren<Collider>(true);

        for (int i = 0; i < grenadeColliders.Length; i++)
        {
            Collider grenadeCollider = grenadeColliders[i];
            if (grenadeCollider == null || grenadeCollider.isTrigger)
                continue;

            for (int j = 0; j < ownerColliders.Length; j++)
            {
                if (ownerColliders[j] != null && ownerColliders[j] != grenadeCollider)
                    Physics.IgnoreCollision(grenadeCollider, ownerColliders[j], true);
            }
        }
    }

    // IMPACTS
    // Handle one impact per physics step and use the strongest contact to calculate the bounce.
    public void HandlePhysicalCollision(Collision collision)
    {
        if (detonated || body == null || body.isKinematic || collision == null || collision.contactCount == 0)
            return;

        if (Mathf.Abs(Time.fixedTime - lastCollisionHandledFixedTime) < 0.00001f)
            return;
        lastCollisionHandledFixedTime = Time.fixedTime;

        Vector3 incomingVelocity = hasPrePhysicsVelocity ? prePhysicsVelocity : body.linearVelocity;
        if (incomingVelocity.sqrMagnitude < 0.0001f)
            incomingVelocity = collision.relativeVelocity;

        if (incomingVelocity.sqrMagnitude < 0.0001f)
        {
            if (logRicochetDebug)
                Debug.Log($"{name}: Collision received but incoming velocity was too small to ricochet.", this);
            return;
        }

        Vector3 selectedNormal = collision.GetContact(0).normal.normalized;
        float impactSpeed = -1f;
        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector3 candidateNormal = collision.GetContact(i).normal.normalized;
            if (Vector3.Dot(incomingVelocity, candidateNormal) > 0f)
                candidateNormal = -candidateNormal;

            float candidateImpactSpeed = -Vector3.Dot(incomingVelocity, candidateNormal);
            if (candidateImpactSpeed > impactSpeed)
            {
                impactSpeed = candidateImpactSpeed;
                selectedNormal = candidateNormal;
            }
        }

        if (impactSpeed <= 0f)
            return;

        Vector3 outgoingVelocity;
        bool canRicochet = ricochetCount < maximumRicochets && impactSpeed >= minimumBounceSpeed;

        if (canRicochet)
        {
            ricochetCount++;
            outgoingVelocity = Vector3.Reflect(incomingVelocity, selectedNormal) * bounceVelocityRetention;
            body.angularVelocity *= spinRetention;
        }
        else
        {
            outgoingVelocity = Vector3.ProjectOnPlane(incomingVelocity, selectedNormal) * postLimitSlideRetention;
            body.angularVelocity *= 0.35f;
        }

        body.position += selectedNormal * contactSeparationPadding;
        body.linearVelocity = outgoingVelocity;
        body.WakeUp();
        hasPrePhysicsVelocity = false;

        if (logRicochetDebug)
        {
            Debug.Log(
                $"{name}: Hit '{collision.collider.name}'. Ricochet {ricochetCount}/{maximumRicochets}. " +
                $"Impact {impactSpeed:F2}, incoming {incomingVelocity}, outgoing {outgoingVelocity}.", this);
        }
    }

    // DETONATION
    // Bypass the remaining fuse when the grenade has already expired in the player's hand.
    public void DetonateImmediately()
    {
        if (detonated)
            return;

        Detonate();
    }

    // Roll enemy damage once and open the blast trigger for nearby targets.
    private void Detonate()
    {
        if (detonated)
            return;

        detonated = true;
        rolledEnemyDamage = CalculateEnemyExplosionDamage();

        if (explosionParticles != null)
            Instantiate(explosionParticles, transform.position, explosionParticles.transform.rotation);

        ResolvePhysicsComponents();
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }

        Collider[] projectileColliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < projectileColliders.Length; i++)
        {
            if (projectileColliders[i] != null && !projectileColliders[i].isTrigger)
                projectileColliders[i].enabled = false;
        }

        EnsureExplosionTrigger();
        explosionTrigger.radius = explosionRadius;
        explosionTrigger.enabled = true;
        Physics.SyncTransforms();

        ApplyExistingOverlaps();
        StartCoroutine(CleanupAfterBlast());
    }

    // Add the round number and a random bonus to the base enemy damage.
    private float CalculateEnemyExplosionDamage()
    {
        int currentRound = GameManager.Instance != null ? Mathf.Max(1, GameManager.Instance.Round) : 1;
        int randomBonus = Random.Range(randomEnemyDamageBonusMinimum, randomEnemyDamageBonusMaximum + 1);
        return baseEnemyDamage + currentRound + randomBonus;
    }

    // Include targets already inside the sphere when the blast begins.
    private void ApplyExistingOverlaps()
    {
        if (explosionTrigger == null)
            return;

        Vector3 center = explosionTrigger.bounds.center;
        float radius = GetExplosionWorldRadius();
        int combinedMask = enemyDamageLayers.value | playerDamageLayers.value;

        int count = Physics.OverlapSphereNonAlloc(
            center,
            radius,
            overlapBuffer,
            combinedMask,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < count; i++)
            HandleExplosionTrigger(overlapBuffer[i]);
    }

    private float GetExplosionWorldRadius()
    {
        if (explosionTrigger == null)
            return explosionRadius;

        Vector3 scale = explosionTrigger.transform.lossyScale;
        float maximumScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        return explosionTrigger.radius * maximumScale;
    }

    // Process contacts during the short time the blast remains active.
    public void HandleExplosionTrigger(Collider other)
    {
        if (!detonated || other == null)
            return;

        int layerBit = 1 << other.gameObject.layer;
        Vector3 blastCenter = explosionTrigger != null ? explosionTrigger.bounds.center : transform.position;

        if ((enemyDamageLayers.value & layerBit) != 0)
        {
            EnemyHealth enemy = other.GetComponentInParent<EnemyHealth>();
            //  null && damagedEnemies.Add=Use the shared health component to count each enemy once.
            if (enemy != null && damagedEnemies.Add(enemy))
            {
                int hitPoints = GameManager.Instance != null
                    ? GameManager.Instance.GetDamageHitPoints()
                    : grenadeHitPoints;

                float healthBeforeDamage = enemy.Health;
                enemy.TakeDamageWithScoring(
                    rolledEnemyDamage,
                    1f,
                    scoringPlayer,
                    null,
                    hitPoints,
                    0,
                    grenadeKillPoints,
                    true);

                if (enemy.Health > 0f && PerkSystemManager.Instance != null)
                    PerkSystemManager.Instance.NotifyTheMixerEquipmentDamage(enemy);

                if (!armedAndDangerousRefundAttempted && healthBeforeDamage > 0f && enemy.Health <= 0f)
                {
                    armedAndDangerousRefundAttempted = true;
                    if (PerkSystemManager.Instance != null)
                    {
                        PerkSystemManager.Instance.ProcessArmedAndDangerousGrenadeKill(
                            grenadeInventory,
                            armedAndDangerousTier);
                    }
                }
                return;
            }
        }

        if ((playerDamageLayers.value & layerBit) == 0)
            return;

        PlayerHP player = other.GetComponentInParent<PlayerHP>();
        if (player == null || !damagedPlayers.Add(player))
            return;

        Vector3 closestPoint = other.ClosestPoint(blastCenter);
        float distance = Vector3.Distance(blastCenter, closestPoint);
        float radius = GetExplosionWorldRadius();
        if (distance > radius)
            return;

        float normalizedDistance = radius > 0.0001f ? Mathf.Clamp01(distance / radius) : 0f;
        // Scale player damage by distance from the centre of the blast.
        float playerDamage = Mathf.Lerp(
            playerDamageAtBlastCenter,
            playerDamageAtBlastEdge,
            normalizedDistance);

        player.TakeDamage(playerDamage);
    }

    // CLEANUP
    // Keep the blast active briefly so trigger contacts can finish before cleanup.
    private IEnumerator CleanupAfterBlast()
    {
        yield return new WaitForSeconds(explosionTriggerLifetime);
        if (explosionTrigger != null)
            explosionTrigger.enabled = false;
        Destroy(gameObject);
    }
}