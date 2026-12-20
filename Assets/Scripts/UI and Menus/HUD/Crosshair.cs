/// Adjusts the crosshair for movement, aiming and grenade use.
/// The equipped gun controls visibility. Grenade cook progress changes the size and pulse.

using UnityEngine;

public class Crosshair : MonoBehaviour
{
    [Header("Movement Spread")]
    [SerializeField] private float _reticalTime = 1f;
    [SerializeField] private float _moveSize = 90f;

    [Header("Grenade Cooking Feedback")]
    [SerializeField, Min(1f)] private float grenadeCookReticleSize = 150f;
    [SerializeField, Range(0f, 1f)] private float grenadePulseStart = 0.7f;
    [SerializeField, Min(0f)] private float grenadePulseSpeed = 10f;
    [SerializeField, Min(0f)] private float grenadePulseAmplitude = 12f;

    private RectTransform reticleLines;
    private float defaultSize;
    private float reticleTimer;
    private PlayerMove playerMove;
    private PlayerCurrentGun playerCurrentGun;
    private Grenade grenade;

    private void Awake()
    {
        Transform lines = transform.Find("ReticalLines");
        if (lines != null)
            reticleLines = lines.GetComponent<RectTransform>();

        GameObject playerObject = GameObject.Find("NewPlayer0");
        if (playerObject != null)
            playerMove = playerObject.GetComponent<PlayerMove>();

        if (playerMove == null)
            playerMove = FindFirstObjectByType<PlayerMove>();

        if (playerMove != null)
        {
            playerCurrentGun = playerMove.GetComponent<PlayerCurrentGun>();
            if (playerCurrentGun != null)
                grenade = playerCurrentGun.GrenadeScript;
        }
    }

    private void Start()
    {
        if (reticleLines == null)
        {
            Debug.LogError("Crosshair could not find its ReticalLines RectTransform.", this);
            enabled = false;
            return;
        }

        defaultSize = reticleLines.sizeDelta.x;
        reticleLines.sizeDelta = new Vector2(defaultSize, defaultSize);
    }

    // Keep the reticle visible while holding a grenade and hide it when aiming down sights.
    private void Update()
    {
        if (playerMove == null || playerCurrentGun == null || reticleLines == null)
            return;

        reticleTimer = Mathf.Clamp(reticleTimer, 0f, Mathf.Max(0.01f, _reticalTime));

        if (playerMove.State == PlayerMove.MovementState.walking ||
            playerMove.State == PlayerMove.MovementState.sprinting ||
            playerMove.State == PlayerMove.MovementState.outSliding)
        {
            reticleTimer += Time.deltaTime;
        }
        else
        {
            reticleTimer -= Time.deltaTime;
        }

        if (playerCurrentGun.GrenadeActive)
        {
            if (transform.childCount > 0)
                transform.GetChild(0).gameObject.SetActive(true);
        }
        else if (IsAiming())
        {
            if (transform.childCount > 0)
                transform.GetChild(0).gameObject.SetActive(false);
        }
        else if (transform.childCount > 0)
        {
            transform.GetChild(0).gameObject.SetActive(true);
        }

        UpdateReticle();
    }

    // Check whichever gun component the equipped weapon uses.
    private bool IsAiming()
    {
        if (playerCurrentGun.CurrentGun == null)
            return false;

        RaycastGun raycastGun = playerCurrentGun.CurrentGun.GetComponent<RaycastGun>();
        if (raycastGun != null)
            return raycastGun.Aiming;

        Gun projectileGun = playerCurrentGun.CurrentGun.GetComponent<Gun>();
        return projectileGun != null && projectileGun.Aiming;
    }

    // RETICLE SIZE
    // Start with movement spread, then blend towards the grenade size as the fuse burns down.
    private void UpdateReticle()
    {
        float movementT = Mathf.Clamp01(reticleTimer / Mathf.Max(0.01f, _reticalTime));
        float movementSize = Mathf.Lerp(defaultSize, _moveSize, movementT);
        float targetSize = movementSize;

        if (grenade == null && playerCurrentGun.GrenadeScript != null)
            grenade = playerCurrentGun.GrenadeScript;

        if (grenade != null && grenade.IsCooking)
        {
            float progress = grenade.CookProgress;
            targetSize = Mathf.Lerp(movementSize, grenadeCookReticleSize, progress);

            if (progress >= grenadePulseStart)
            {
                float pulse = Mathf.Sin(Time.unscaledTime * grenadePulseSpeed) * grenadePulseAmplitude;
                targetSize = Mathf.Max(1f, targetSize + pulse);
            }
        }

        reticleLines.sizeDelta = new Vector2(targetSize, targetSize);
    }
}