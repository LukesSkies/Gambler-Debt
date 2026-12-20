/// Starts the grenade fuse in the player's hand and carries the remaining time into the throw.
/// GrenadeInventory supplies the charge. GrenadeExplode takes over once the projectile appears.

using System.Collections;
using UnityEngine;

public class Grenade : MonoBehaviour
{
    private PlayerCurrentGun playerCurrentGun;
    private GrenadeInventory inventory;
    private Points ownerPoints;
    private PlayerHP ownerHealth;

    [Header("Projectile")]
    [SerializeField] private GameObject _grenadePrefab;
    [SerializeField, Min(0f)] private float _timeUntilGunReset = 0.55f;
    [SerializeField, Min(0f)] private float _throwForce = 12f;
    [SerializeField, Min(0f)] private float _throwUpForce = 2f;

    [Header("Cooking")]
    [Tooltip("Fuse duration starts when the grenade is pulled, not when it leaves the hand.")]
    [SerializeField, Min(0.25f)] private float fuseDuration = 3f;
    [Tooltip("Self-damage on a cooked grenade. Set above the player's maximum health to guarantee a down/death.")]
    [SerializeField, Min(1f)] private float selfCookDamage = 9999f;
    [SerializeField, Min(0f)] private float inHandResetDelay = 0.25f;

    [Header("Grenade Line Renderer")]
    [SerializeField, Range(10, 100)] private int _linePoints = 45;
    [SerializeField, Range(0.01f, 0.25f)] private float _timeBetweenPoints = 0.08f;
    public bool DebugLine;

    [HideInInspector] public bool ThrowGrenade;
    [HideInInspector] public bool ThrowGrenadeAnimator;
    [HideInInspector] public bool DebugLineToggle;

    private Transform grenadePoint;
    private LineRenderer lineRenderer;
    private bool isCooking;
    private bool throwRequested;
    private bool throwRoutineStarted;
    private float cookStartedAt;
    private Camera mainCamera;

    public bool IsCooking => isCooking;
    public float FuseDuration => fuseDuration;
    public float CookElapsed => isCooking ? Mathf.Max(0f, Time.time - cookStartedAt) : 0f;
    public float CookProgress => isCooking ? Mathf.Clamp01(CookElapsed / Mathf.Max(0.01f, fuseDuration)) : 0f;
    public float CookTimeRemaining => isCooking ? Mathf.Max(0f, fuseDuration - CookElapsed) : fuseDuration;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
    }

    private void OnValidate()
    {
        fuseDuration = Mathf.Max(0.25f, fuseDuration);
        selfCookDamage = Mathf.Max(1f, selfCookDamage);
        _timeUntilGunReset = Mathf.Max(0f, _timeUntilGunReset);
        inHandResetDelay = Mathf.Max(0f, inHandResetDelay);
        _linePoints = Mathf.Clamp(_linePoints, 10, 100);
        _timeBetweenPoints = Mathf.Clamp(_timeBetweenPoints, 0.01f, 0.25f);
    }

    // Keep the thrower's references for inventory, scoring and damage.
    public void ConfigureOwner(PlayerCurrentGun owner, GrenadeInventory grenadeInventory)
    {
        playerCurrentGun = owner;
        inventory = grenadeInventory;
        ownerPoints = ResolvePlayerComponent<Points>(owner);
        ownerHealth = ResolvePlayerComponent<PlayerHP>(owner);
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (playerCurrentGun == null)
            playerCurrentGun = transform.root.GetComponent<PlayerCurrentGun>();

        if (playerCurrentGun != null)
        {
            if (inventory == null)
                inventory = playerCurrentGun.GetComponent<GrenadeInventory>();
            if (ownerPoints == null)
                ownerPoints = ResolvePlayerComponent<Points>(playerCurrentGun);
            if (ownerHealth == null)
                ownerHealth = ResolvePlayerComponent<PlayerHP>(playerCurrentGun);
        }

        if (grenadePoint == null)
            grenadePoint = transform.Find("GrenadePoint");

        if (lineRenderer == null && grenadePoint != null)
            lineRenderer = grenadePoint.GetComponent<LineRenderer>();

        if (mainCamera == null)
            mainCamera = Camera.main;
    }

    // GRENADE COOKING
    // Spend one charge before starting the fuse. An empty inventory prevents the throw.
    public bool BeginCook()
    {
        ResolveReferences();

        if (isCooking || throwRoutineStarted)
            return false;

        if (_grenadePrefab == null)
        {
            Debug.LogError("Grenade cannot be pulled because its projectile prefab is not assigned.", this);
            return false;
        }

        if (inventory == null)
        {
            Debug.LogError("Grenade cannot be pulled because this player has no GrenadeInventory.", this);
            return false;
        }

        if (!inventory.TryConsumeCharge())
            return false;

        isCooking = true;
        throwRequested = false;
        throwRoutineStarted = false;
        ThrowGrenade = false;
        ThrowGrenadeAnimator = false;
        DebugLineToggle = false;
        cookStartedAt = Time.time;
        return true;
    }

    // Remember the release even if the hand animation is still playing.
    public void RequestThrow()
    {
        if (!isCooking)
            return;

        throwRequested = true;
        ThrowGrenade = true;
        TryStartThrow();
    }

    // Retry the throw if the player released the button before the animation was ready.
    public void NotifyThrowAnimationReady()
    {
        if (!isCooking)
            return;

        ThrowGrenadeAnimator = true;
        DebugLineToggle = true;
        TryStartThrow();
    }

    // Check for an in-hand explosion before updating the trajectory preview.
    private void Update()
    {
        if (!isCooking)
        {
            if (lineRenderer != null)
                lineRenderer.enabled = false;
            return;
        }

        if (CookElapsed >= fuseDuration)
        {
            ExplodeInHand();
            return;
        }

        if (DebugLine && DebugLineToggle)
            DrawProjection();
        else if (lineRenderer != null)
            lineRenderer.enabled = false;

        TryStartThrow();
    }

    // Wait for both the release request and the animation cue.
    private void TryStartThrow()
    {
        if (!isCooking || !throwRequested || !ThrowGrenadeAnimator || throwRoutineStarted)
            return;

        if (CookTimeRemaining <= 0.02f)
        {
            ExplodeInHand();
            return;
        }

        throwRoutineStarted = true;
        StartCoroutine(ThrowGrenadeRoutine());
    }

    // Launch with the remaining fuse time and wait before bringing the gun back.
    private IEnumerator ThrowGrenadeRoutine()
    {
        isCooking = false;
        ThrowGrenade = false;
        ThrowGrenadeAnimator = false;
        DebugLineToggle = false;
        if (lineRenderer != null)
            lineRenderer.enabled = false;

        float remainingFuse = Mathf.Max(0.01f, fuseDuration - (Time.time - cookStartedAt));
        SpawnProjectile(remainingFuse, false);

        yield return new WaitForSeconds(_timeUntilGunReset);
        ResetHeldGrenade();
    }

    // Handle the fuse running out before the grenade leaves the hand.
    private void ExplodeInHand()
    {
        if (!isCooking)
            return;

        isCooking = false;
        throwRequested = false;
        ThrowGrenade = false;
        ThrowGrenadeAnimator = false;
        DebugLineToggle = false;
        if (lineRenderer != null)
            lineRenderer.enabled = false;

        ResolveReferences();
        if (ownerHealth != null && ownerHealth.Health > 0f)
        {
            float lethalAmount = Mathf.Max(selfCookDamage, ownerHealth.Health + 1f);
            ownerHealth.TakeDamage(lethalAmount);
        }
        else
        {
            Debug.LogError("Grenade cooked off in hand, but no PlayerHP was found on the owning player.", this);
        }

        SpawnProjectile(0f, true);
        StartCoroutine(ResetAfterHandExplosion());
    }

    private IEnumerator ResetAfterHandExplosion()
    {
        yield return new WaitForSeconds(inHandResetDelay);
        ResetHeldGrenade();
    }

    private static T ResolvePlayerComponent<T>(PlayerCurrentGun owner) where T : Component
    {
        if (owner == null)
            return null;

        T component = owner.GetComponent<T>();
        if (component == null)
            component = owner.GetComponentInParent<T>();
        if (component == null)
            component = owner.GetComponentInChildren<T>(true);
        return component;
    }

    // THROW
    // Give the new projectile its owner and fuse, then launch it or detonate immediately.
    private void SpawnProjectile(float remainingFuse, bool detonateImmediately)
    {
        ResolveReferences();

        if (_grenadePrefab == null)
        {
            Debug.LogError("Grenade has no projectile prefab assigned.", this);
            return;
        }

        Vector3 spawnPosition = grenadePoint != null ? grenadePoint.position : transform.position;
        Quaternion spawnRotation = mainCamera != null ? mainCamera.transform.rotation : transform.rotation;
        GameObject projectile = Instantiate(_grenadePrefab, spawnPosition, spawnRotation);

        GrenadeExplode projectileLogic = projectile.GetComponent<GrenadeExplode>();
        if (projectileLogic == null)
            projectileLogic = projectile.AddComponent<GrenadeExplode>();

        Transform ownerRoot = playerCurrentGun != null
            ? playerCurrentGun.transform
            : transform.root;
        int armedAndDangerousTier = PerkSystemManager.Instance != null
            ? PerkSystemManager.Instance.GetOwnedTier(PerkEffectType.ArmedAndDangerous)
            : 0;
        projectileLogic.Initialise(ownerPoints, ownerRoot, remainingFuse, inventory, armedAndDangerousTier);

        if (detonateImmediately)
        {
            projectileLogic.DetonateImmediately();
            return;
        }

        Rigidbody body = projectile.GetComponent<Rigidbody>();
        if (body == null)
            body = projectile.AddComponent<Rigidbody>();

        body.AddForce(CalculateThrowForce(), ForceMode.Impulse);
    }

    private void ResetHeldGrenade()
    {
        throwRoutineStarted = false;
        throwRequested = false;
        ThrowGrenade = false;
        ThrowGrenadeAnimator = false;
        if (playerCurrentGun != null)
            playerCurrentGun.GrenadeGunReset();
    }

    // Combine the aim direction and upward boost for both the throw and its preview.
    private Vector3 CalculateThrowForce()
    {
        ResolveReferences();
        Vector3 cameraForward = mainCamera != null ? mainCamera.transform.forward : transform.forward;
        Vector3 forceDirection = cameraForward;

        if (mainCamera != null && grenadePoint != null &&
            Physics.Raycast(mainCamera.transform.position, cameraForward, out RaycastHit hit, 500f))
        {
            forceDirection = (hit.point - grenadePoint.position).normalized;
        }

        Vector3 up = playerCurrentGun != null ? playerCurrentGun.transform.up : transform.up;
        return forceDirection * _throwForce + up * _throwUpForce;
    }

    // Preview the grenade's flight path.
    private void DrawProjection()
    {
        if (lineRenderer == null || grenadePoint == null)
            return;

        lineRenderer.enabled = true;
        lineRenderer.positionCount = Mathf.CeilToInt(_linePoints / _timeBetweenPoints) + 1;

        Vector3 start = grenadePoint.position;
        Vector3 velocity = CalculateThrowForce();
        Vector3 position = start;
        int pointIndex = 0;
        lineRenderer.SetPosition(pointIndex++, position);

        float elapsed = 0f;
        int predictedBounces = 0;
        GrenadeExplode projectileSettings = _grenadePrefab != null
            ? _grenadePrefab.GetComponent<GrenadeExplode>()
            : null;
        int maxPredictedBounces = projectileSettings != null ? projectileSettings.MaximumRicochets : 4;
        float previewBounceRetention = projectileSettings != null
            ? projectileSettings.BounceVelocityRetention
            : 0.72f;
        while (elapsed < _linePoints && pointIndex < lineRenderer.positionCount)
        {
            float step = _timeBetweenPoints;
            Vector3 nextVelocity = velocity + Physics.gravity * step;
            Vector3 nextPosition = position + nextVelocity * step;
            Vector3 segment = nextPosition - position;

            if (segment.sqrMagnitude > 0.0001f &&
                Physics.SphereCast(position, 0.08f, segment.normalized, out RaycastHit hit,
                    segment.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                lineRenderer.SetPosition(pointIndex++, hit.point);
                position = hit.point + hit.normal * 0.015f;
                velocity = Vector3.Reflect(nextVelocity, hit.normal) * previewBounceRetention;
                predictedBounces++;
                if (predictedBounces >= maxPredictedBounces)
                    break;
            }
            else
            {
                position = nextPosition;
                velocity = nextVelocity;
                lineRenderer.SetPosition(pointIndex++, position);
            }

            elapsed += step;
        }

        lineRenderer.positionCount = Mathf.Max(1, pointIndex);
    }
}