/// Fires hitscan shots and manages normal reloads, Blood Reload, aiming and ammo displays.
/// PlayerInputHandler distinguishes taps from holds. PlayerHP owns the charge and minimum health limit.

using System.Collections.Generic;
using Biostart.Impact;
using TMPro;
using UnityEngine;

public class RaycastGun : MonoBehaviour
{
    private enum BloodReloadWeaponProfile
    {
        Automatic,
        Pistol,
        Shotgun,
        LightMachineGun,
        HeavyWeapon
    }

    [Header("Gun Settings")]
    public GunSettings GunSettings;
    [SerializeField] private Vector3 _startingPos;
    [SerializeField] private Vector3 _aimingPos;
    [SerializeField] private float _timeToAim;
    public bool Aiming;
    public bool ReloadQueued;

    [Header("Graphics")]
    public GameObject _muzzleFlash;
    [SerializeField] private GameObject _metalSparks;
    [SerializeField] private GameObject _bulletHole;
    [SerializeField] private float _bulletHoleDelay;

    [Header("Debug")]
    [SerializeField] private bool _allowInvoke = true;
    [SerializeField] private bool _allowRaycastShown = true;
    public bool InputShooting;
    public bool CanAim;
    public int ReserveAmmo;
    [SerializeField] private int _bulletsLeft;
    [SerializeField] private bool _shooting, _readyToShoot, _reloading;

    [Header("Reload Animation Cancelling")]
    [Tooltip("Animator state to crossfade to when an action cancels the post-insert reload recovery. Use the exact state name from the weapon Animator's Base Layer.")]
    [SerializeField] private string reloadCancelStateName = "Idle";
    [SerializeField, Min(0f)] private float reloadCancelBlendTime = 0.05f;

    [Header("Blood Reload - Hold To Sacrifice")]
    [Tooltip("Seconds required to generate one magazine round at normal/high health. Lower values make the channel generate ammunition faster.")]
    [Min(0.01f)][SerializeField] private float bloodReloadSecondsPerRound = 0.10f;
    [Tooltip("At or above this health percentage, Blood Reload generates rounds at its normal rate.")]
    [Range(0.1f, 1f)][SerializeField] private float bloodReloadHighHealthThreshold = 0.75f;
    [Tooltip("At or below this health percentage, Blood Reload reaches its fastest round-generation rate.")]
    [Range(0.05f, 0.9f)][SerializeField] private float bloodReloadLowHealthThreshold = 0.50f;
    [Tooltip("Round-generation speed multiplier at or below the low-health threshold. 1.5 means 50% faster.")]
    [Range(1f, 3f)][SerializeField] private float bloodReloadLowHealthSpeedMultiplier = 1.5f;

    [Header("Blood Reload - Weapon Profile")]
    [Tooltip("Choose how much health this weapon spends to refill its magazine. Automatic is suitable for 30-60 round SMGs and assault rifles such as the Tommygun. Set LMG manually for large-capacity machine guns.")]
    [SerializeField] private BloodReloadWeaponProfile bloodReloadWeaponProfile = BloodReloadWeaponProfile.Automatic;

    [Header("Blood Reload - Health Cost Per Full Magazine")]
    [Tooltip("Pistol cost multiplier. 0.10 spends about 10% of the player's available health above the safety floor to fill a whole pistol magazine.")]
    [Min(0.01f)][SerializeField] private float bloodReloadPistolHealthCostMultiplier = 0.10f;
    [Tooltip("Shotgun cost multiplier. 0.60 spends about 60% of available health to fill a whole shotgun magazine.")]
    [Min(0.01f)][SerializeField] private float bloodReloadShotgunHealthCostMultiplier = 0.60f;
    [Tooltip("Automatic weapon cost multiplier. 1.0 means a 30-60 round SMG/AR can use the full available health pool to refill a whole magazine. Tommygun is classified here by default.")]
    [Min(0.01f)][SerializeField] private float bloodReloadAutomaticHealthCostMultiplier = 1.00f;
    [Tooltip("LMG cost multiplier. 1.5 makes a 100-round LMG magazine cost more health than the player can supply, so one use only partially refills it.")]
    [Min(0.01f)][SerializeField] private float bloodReloadLMGHealthCostMultiplier = 1.50f;
    [Tooltip("Cost multiplier for weapons that should not be treated as pistols, shotguns, automatic weapons or LMGs. Adjust per weapon with the profile dropdown above.")]
    [Min(0.01f)][SerializeField] private float bloodReloadHeavyWeaponHealthCostMultiplier = 1.50f;

    private bool _reloadAnimationTailActive;
    private bool _reloadAmmoApplied;
    private int _reloadAnimationStateHash;

    private bool _reloadButtonHeld;
    private bool _bloodReloading;
    private float _bloodReloadTimer;
    private float _bloodReloadHealthCostPerRound;
    private int _bloodReloadRoundsGenerated;
    private bool _bloodReloadPulseTriggered;
    private bool _bloodReloadCompleted;
    private PlayerHP _playerHP;

    public bool IsReloadCommitted => _reloading || _bloodReloading;
    public bool IsReloadAnimationTailActive => _reloadAnimationTailActive;
    public bool IsBloodReloading => _bloodReloading;
    public int BloodReloadedRoundsInMagazine => 0;

    private TextMeshProUGUI _gunName;
    private TextMeshProUGUI _gunAmmo;
    private Camera _mainCam;
    private Transform _weaponHolder;
    private float _aimTimer;
    private GunRecoil _gunRecoil;
    private PlayerMove _playerMove;
    private PlayerCurrentGun _playerCurrentGun;
    private Points _points;
    private ParticleSystem _bulletCasings;
    private Animator _gunAnimator;

    private struct EnemyHitMemory
    {
        public float lastHitTime;
        public float lastBonusTime;
        public int lastShotId;
    }

    private readonly Dictionary<EnemyHealth, EnemyHitMemory> _enemyHitMemory =
        new Dictionary<EnemyHealth, EnemyHitMemory>();

    private int _shotSequence;

    // Find the camera and the owning player's health, recoil and weapon components before firing.
    private void Awake()
    {
        _mainCam = Camera.main;

        Transform cameraHolder = transform.root.Find("CameraHolder");
        Transform cameraRecoil = cameraHolder != null ? cameraHolder.Find("CameraRecoil") : null;
        _gunRecoil = cameraRecoil != null ? cameraRecoil.GetComponent<GunRecoil>() : null;

        _playerMove = transform.root.GetComponent<PlayerMove>();
        _playerCurrentGun = GetComponentInParent<PlayerCurrentGun>();
        _playerHP = GetComponentInParent<PlayerHP>();
        _weaponHolder = transform.parent;

        GameObject hudObject = GameObject.Find("HUD");
        Transform hud = hudObject != null ? hudObject.transform : null;
        if (hud != null)
        {
            Transform gunStats = hud.Find("GunStats");
            if (gunStats != null)
            {
                Transform gunName = gunStats.Find("GunName");
                Transform gunAmmo = gunStats.Find("GunAmmo");
                if (gunName != null) _gunName = gunName.GetComponent<TextMeshProUGUI>();
                if (gunAmmo != null) _gunAmmo = gunAmmo.GetComponent<TextMeshProUGUI>();
            }
        }

        _points = GetComponentInParent<Points>();
        if (_points == null && _playerCurrentGun != null)
            _points = _playerCurrentGun.GetComponentInChildren<Points>(true);

        Transform weaponMesh = transform.Find("WeaponMesh");
        if (weaponMesh != null)
        {
            _gunAnimator = weaponMesh.GetComponent<Animator>();
            Transform casingSpawn = weaponMesh.Find("CasingSpawnPoint");
            Transform casings = casingSpawn != null ? casingSpawn.Find("BulletCasings") : null;
            if (casings != null) _bulletCasings = casings.GetComponent<ParticleSystem>();
        }
    }

    // End Blood Reload so disabling the gun cannot leave regeneration blocked.
    private void OnDisable()
    {
        if (_bloodReloading)
            StopBloodReload();
    }

    private void Start()
    {
        if (_weaponHolder != null)
            _weaponHolder.localPosition = _startingPos;

        _bulletsLeft = GunSettings.MagazineSize;
        _readyToShoot = true;
        CanAim = true;
        ReserveAmmo = GunSettings.ReserveAmmo;

        if (_gunRecoil != null)
            _gunRecoil.GunSettings = GunSettings;

        UpdateHUD();
    }

    // Advance an active reload and check when the weapon is ready for another action.
    private void Update()
    {
        PlayerInput();
        UpdateBloodReload();

        if (_reloading && _gunAnimator != null)
            _gunAnimator.speed = GetActiveReloadSpeedMultiplier();

        UpdateReloadAnimationTailState();
        GunDebug();
    }

    // FIRE AND RELOAD INPUT
    // Resolve firing and reload requests while respecting the magazine insertion point.
    private void PlayerInput()
    {
        _shooting = InputShooting;
        InputShooting = false;

        bool inAlternateAction = _playerCurrentGun != null &&
                                 (_playerCurrentGun.KnifeActive || _playerCurrentGun.GrenadeActive);

        if (ReloadQueued)
        {
            if (!inAlternateAction && _bulletsLeft < GunSettings.MagazineSize &&
                !_reloading && !_reloadAnimationTailActive && !_bloodReloading && ReserveAmmo > 0)
            {
                BeginReload();
            }

            ReloadQueued = false;
        }

        if (!inAlternateAction && !_reloadButtonHeld && !_reloading &&
            !_reloadAnimationTailActive && !_bloodReloading &&
            _bulletsLeft <= 0 && ReserveAmmo > 0)
        {
            BeginReload();
        }

        if (Aiming && !_reloading && _reloadAnimationTailActive && _playerCurrentGun != null)
            _playerCurrentGun.TryPrepareForPriorityAction();

        bool isSliding = _playerMove != null && _playerMove.IsSliding;
        CanAim = !isSliding && !_reloading && !_reloadAnimationTailActive && !_bloodReloading;

        if (CanAim && Aiming)
        {
            if (_playerCurrentGun == null || _playerCurrentGun.TryPrepareForPriorityAction())
            {
                _aimTimer += Time.deltaTime;
                if (_gunRecoil != null) _gunRecoil.IsAiming = true;
            }
            else
            {
                CanAim = false;
                _aimTimer = 0f;
                if (_gunRecoil != null) _gunRecoil.IsAiming = false;
            }
        }
        else
        {
            _aimTimer -= Time.deltaTime;
            if (_gunRecoil != null) _gunRecoil.IsAiming = false;
        }

        _aimTimer = Mathf.Clamp(_aimTimer, 0f, _timeToAim);
        UpdateAimPositionAndFOV();

        bool grenadeBlocksShooting = _playerCurrentGun != null &&
            _playerCurrentGun.GrenadeActive &&
            (PerkSystemManager.Instance == null ||
             !PerkSystemManager.Instance.CanShootDuringGrenade);

        if (_readyToShoot && _shooting && !_reloading && !_bloodReloading && _bulletsLeft > 0 &&
            _playerCurrentGun != null && _playerCurrentGun.CanShoot &&
            !_playerCurrentGun.KnifeActive && !grenadeBlocksShooting)
        {
            if (_playerCurrentGun.TryPrepareForPriorityAction())
                Shoot();
        }
    }

    // Release the button to stop spending health immediately.
    public void SetReloadButtonHeld(bool isHeld)
    {
        _reloadButtonHeld = isHeld;

        if (!isHeld && _bloodReloading)
            StopBloodReload();
    }

    // BLOOD RELOAD
    // Check the equipped gun, magazine space and health before committing the single stored charge.
    public bool TryStartBloodReload()
    {
        if (!_reloadButtonHeld || _bloodReloading || _reloading ||
            _reloadAnimationTailActive || GunSettings == null ||
            _bulletsLeft >= GunSettings.MagazineSize ||
            _playerHP == null || _playerHP.Health <= _playerHP.BloodReloadMinimumHealth ||
            (_playerCurrentGun != null &&
             (_playerCurrentGun.KnifeActive || _playerCurrentGun.GrenadeActive)) ||
            (_playerCurrentGun != null && _playerCurrentGun.CurrentGun != gameObject))
        {
            return false;
        }

        if (!_playerHP.CanUseBloodReload)
            return false;

        //  _playerHP=Base the cost on the health available when the reload starts.
        float availableHealth = _playerHP.BloodReloadAvailableHealth;
        float costMultiplier = GetBloodReloadHealthCostMultiplier();
        int magazineSize = Mathf.Max(1, GunSettings.MagazineSize);
        _bloodReloadHealthCostPerRound =
            (availableHealth * costMultiplier) / magazineSize;

        if (_bloodReloadHealthCostPerRound <= 0.0001f ||
            !_playerHP.TryActivateBloodReload())
        {
            _bloodReloadHealthCostPerRound = 0f;
            return false;
        }

        _bloodReloading = true;
        _bloodReloadTimer = 0f;
        _bloodReloadRoundsGenerated = 0;
        _bloodReloadPulseTriggered = false;
        _bloodReloadCompleted = false;
        CanAim = false;

        if (_gunAnimator != null)
        {
            _gunAnimator.speed = 1f;
            _gunAnimator.SetTrigger("Reloading");
        }

        if (PerkSystemManager.Instance != null)
        {
            PerkSystemManager.Instance.TryDetonateTequilaSunriseBurningEnemies(this, _points);
        }

        // Give the first round immediately so a quick release still earns ammo.
        TryGenerateBloodReloadRound();
        return true;
    }

    // Use the weapon profile to set the health cost per round.
    private float GetBloodReloadHealthCostMultiplier()
    {
        switch (bloodReloadWeaponProfile)
        {
            case BloodReloadWeaponProfile.Pistol:
                return Mathf.Max(0.01f, bloodReloadPistolHealthCostMultiplier);

            case BloodReloadWeaponProfile.Shotgun:
                return Mathf.Max(0.01f, bloodReloadShotgunHealthCostMultiplier);

            case BloodReloadWeaponProfile.LightMachineGun:
                return Mathf.Max(0.01f, bloodReloadLMGHealthCostMultiplier);

            case BloodReloadWeaponProfile.HeavyWeapon:
                return Mathf.Max(0.01f, bloodReloadHeavyWeaponHealthCostMultiplier);

            case BloodReloadWeaponProfile.Automatic:
            default:
                string weaponName = string.IsNullOrEmpty(GunSettings.GunName)
                    ? string.Empty
                    : GunSettings.GunName.ToUpperInvariant();

                if (weaponName.Contains("RPD") ||
                    weaponName.Contains("M60") ||
                    weaponName.Contains("HK21") ||
                    weaponName.Contains("BAR") ||
                    GunSettings.MagazineSize >= 75)
                {
                    return Mathf.Max(0.01f, bloodReloadLMGHealthCostMultiplier);
                }

                if (weaponName.Contains("REMINGTON 870") ||
                    weaponName.Contains("SPAS-12") ||
                    weaponName.Contains("ITHACA 37") ||
                    weaponName.Contains("SHOTGUN"))
                {
                    return Mathf.Max(0.01f, bloodReloadShotgunHealthCostMultiplier);
                }

                if (GunSettings.MagazineSize <= 12 ||
                    weaponName.Contains("PISTOL") ||
                    weaponName.Contains("M1911") ||
                    weaponName.Contains("MAGNUM"))
                {
                    return Mathf.Max(0.01f, bloodReloadPistolHealthCostMultiplier);
                }

                return Mathf.Max(0.01f, bloodReloadAutomaticHealthCostMultiplier);
        }
    }

    // Adjust the time between generated rounds as the player's health falls.
    private float GetBloodReloadRoundSpeedMultiplier()
    {
        if (_playerHP == null || _playerHP.MaxHealth <= 0f)
            return 1f;

        float healthFraction = Mathf.Clamp01(_playerHP.Health / _playerHP.MaxHealth);
        float lowThreshold = Mathf.Clamp01(bloodReloadLowHealthThreshold);
        float highThreshold = Mathf.Max(lowThreshold + 0.01f, bloodReloadHighHealthThreshold);
        float healthBand = Mathf.InverseLerp(lowThreshold, highThreshold, healthFraction);

        return Mathf.Lerp(
            Mathf.Max(1f, bloodReloadLowHealthSpeedMultiplier),
            1f,
            healthBand);
    }

    // Use elapsed time to decide when another round is due.
    private void UpdateBloodReload()
    {
        if (!_bloodReloading)
            return;

        // A magazine refund can finish a running reload between two health payments.
        if (GunSettings != null && _bulletsLeft >= GunSettings.MagazineSize && _bloodReloadRoundsGenerated > 0)
        {
            _bloodReloadCompleted = true;
            StopBloodReload();
            return;
        }

        if (!_reloadButtonHeld || _playerHP == null ||
            _playerHP.Health <= _playerHP.BloodReloadMinimumHealth ||
            GunSettings == null || _bulletsLeft >= GunSettings.MagazineSize ||
            !_playerHP.HasEnoughActiveEnemiesForBloodReload() ||
            (_playerCurrentGun != null &&
             (_playerCurrentGun.CurrentGun != gameObject ||
              _playerCurrentGun.KnifeActive || _playerCurrentGun.GrenadeActive)))
        {
            StopBloodReload();
            return;
        }

        _bloodReloadTimer += Time.deltaTime * GetBloodReloadRoundSpeedMultiplier();
        float interval = Mathf.Max(0.01f, bloodReloadSecondsPerRound);

        while (_bloodReloading && _bloodReloadTimer >= interval)
        {
            _bloodReloadTimer -= interval;
            if (!TryGenerateBloodReloadRound())
                break;
        }
    }

    // Trade health for one round without waiting for an animation event.
    private bool TryGenerateBloodReloadRound()
    {
        if (!_bloodReloading || !_reloadButtonHeld || _playerHP == null ||
            GunSettings == null || _bulletsLeft >= GunSettings.MagazineSize)
        {
            StopBloodReload();
            return false;
        }

        float healthSpent = _playerHP.SpendBloodReloadHealth(_bloodReloadHealthCostPerRound);
        if (healthSpent <= 0.0001f)
        {
            StopBloodReload();
            return false;
        }

        _bulletsLeft = Mathf.Min(GunSettings.MagazineSize, _bulletsLeft + 1);
        _bloodReloadRoundsGenerated++;
        UpdateHUD();

        bool finalPartialPayment = healthSpent + 0.0001f < _bloodReloadHealthCostPerRound;
        bool reachedHealthFloor = _playerHP.Health <= _playerHP.BloodReloadMinimumHealth + 0.0001f;
        bool magazineFull = _bulletsLeft >= GunSettings.MagazineSize;

        if (finalPartialPayment || reachedHealthFloor || magazineFull)
        {
            _bloodReloadCompleted = true;
            StopBloodReload();
        }

        return _bloodReloading;
    }

    // End the health cost and let the regeneration delay begin.
    public void StopBloodReload()
    {
        if (!_bloodReloading)
            return;

        _bloodReloading = false;
        _bloodReloadTimer = 0f;
        _bloodReloadHealthCostPerRound = 0f;

        if (_playerHP != null)
            _playerHP.EndBloodReload();

        if (_bloodReloadCompleted && !_bloodReloadPulseTriggered &&
            _bloodReloadRoundsGenerated > 0 && PerkSystemManager.Instance != null)
        {
            _bloodReloadPulseTriggered = true;
            // Parent objects can sit at the scene origin. Centre the pulse on the player who paid health.
            Vector3 centre = _playerHP != null ? _playerHP.transform.position : transform.root.position;
            PerkSystemManager.Instance.TryActivateBloodyMaryPulse(centre);
        }

        if (_gunAnimator != null)
        {
            _gunAnimator.speed = 1f;
            TryCrossFadeToReloadCancelState();
        }

        _bloodReloadCompleted = false;

        bool isSliding = _playerMove != null && _playerMove.IsSliding;
        bool inAlternateAction = _playerCurrentGun != null &&
                                 (_playerCurrentGun.KnifeActive || _playerCurrentGun.GrenadeActive);
        CanAim = !isSliding && !inAlternateAction &&
                 !_reloading && !_reloadAnimationTailActive;
        UpdateHUD();
    }

    // Keep both methods for older callers. Blood Reload rounds now stay in the magazine.
    public void RemoveTemporaryBloodReloadAmmo(string reason = "temporary blood ammo removed")
    {
    }

    // WaveManager still calls this hook. Generated rounds carry over like ordinary ammunition.
    public static void ResetAllBloodReloadedMagazinesAtWaveEnd()
    {
    }

    // STANDARD RELOAD
    // Start a reserve ammo reload only when no Blood Reload or standard reload is in progress.
    private void BeginReload()
    {
        if (_gunAnimator == null || _bloodReloading)
            return;

        BeginReloadAnimation();
    }

    // Set the animation speed for the current reload.
    private void BeginReloadAnimation()
    {
        _reloading = true;
        _reloadAnimationTailActive = true;
        _reloadAmmoApplied = false;
        _reloadAnimationStateHash = 0;
        CanAim = false;

        _gunAnimator.speed = GetActiveReloadSpeedMultiplier();
        _gunAnimator.SetTrigger("Reloading");
    }

    // Choose the speed for the current reload mode before updating the animator.
    private float GetActiveReloadSpeedMultiplier()
    {
        return GetReloadSpeedMultiplier();
    }

    private float GetReloadSpeedMultiplier()
    {
        return PerkSystemManager.Instance != null
            ? Mathf.Max(0.01f, PerkSystemManager.Instance.GetReloadSpeedMultiplier())
            : 1f;
    }

    // Handle the magazine insertion event.
    public void Reload()
    {
        if (!_reloading || _bloodReloading)
            return;

        int roundsAdded;

        if (PerkSystemManager.Instance != null)
        {
            PerkSystemManager.Instance.TryDetonateTequilaSunriseBurningEnemies(this, _points);
        }

        int bulletsNeeded = GunSettings.MagazineSize - _bulletsLeft;
        roundsAdded = Mathf.Min(bulletsNeeded, ReserveAmmo);
        _bulletsLeft += roundsAdded;
        ReserveAmmo -= roundsAdded;

        _reloading = false;
        _reloadAmmoApplied = true;
        _reloadAnimationTailActive = true;

        if (_gunAnimator != null)
            _reloadAnimationStateHash = _gunAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash;

        CanAim = false;
        UpdateHUD();
    }

    // Clear the recovery state when the animation reaches its final event.
    public void ReloadAnimationFinished()
    {
        if (_reloadAmmoApplied)
            FinishReloadAnimationTail();
    }

    // Allow another action to skip recovery once the magazine is inserted.
    public void CancelReloadAnimationTailForPriorityAction()
    {
        if (_reloading || !_reloadAnimationTailActive || !_reloadAmmoApplied)
            return;

        if (_gunAnimator != null)
        {
            bool transitioned = TryCrossFadeToReloadCancelState();
            if (!transitioned && _reloadAnimationStateHash != 0)
            {
                _gunAnimator.Play(_reloadAnimationStateHash, 0, 1f);
            }

            _gunAnimator.speed = 1f;
        }

        FinishReloadAnimationTail();
    }

    private bool TryCrossFadeToReloadCancelState()
    {
        if (_gunAnimator == null || string.IsNullOrWhiteSpace(reloadCancelStateName))
            return false;

        int simpleHash = Animator.StringToHash(reloadCancelStateName);
        if (_gunAnimator.HasState(0, simpleHash))
        {
            _gunAnimator.CrossFadeInFixedTime(simpleHash, reloadCancelBlendTime, 0);
            return true;
        }

        string fullPath = "Base Layer." + reloadCancelStateName;
        int fullPathHash = Animator.StringToHash(fullPath);
        if (_gunAnimator.HasState(0, fullPathHash))
        {
            _gunAnimator.CrossFadeInFixedTime(fullPathHash, reloadCancelBlendTime, 0);
            return true;
        }

        return false;
    }

    // Check when the remaining reload animation has finished.
    private void UpdateReloadAnimationTailState()
    {
        if (!_reloadAnimationTailActive || !_reloadAmmoApplied || _gunAnimator == null)
            return;

        AnimatorStateInfo current = _gunAnimator.GetCurrentAnimatorStateInfo(0);
        if (_reloadAnimationStateHash == 0)
            _reloadAnimationStateHash = current.fullPathHash;

        if (_gunAnimator.IsInTransition(0))
        {
            AnimatorStateInfo next = _gunAnimator.GetNextAnimatorStateInfo(0);
            if (current.fullPathHash != _reloadAnimationStateHash &&
                next.fullPathHash != _reloadAnimationStateHash)
            {
                FinishReloadAnimationTail();
            }
        }
        else if (current.fullPathHash != _reloadAnimationStateHash || current.normalizedTime >= 1f)
        {
            FinishReloadAnimationTail();
        }
    }

    private void FinishReloadAnimationTail()
    {
        _reloadAnimationTailActive = false;
        _reloadAmmoApplied = false;
        _reloadAnimationStateHash = 0;

        if (_gunAnimator != null)
            _gunAnimator.speed = 1f;

        CanAim = (_playerMove == null || !_playerMove.IsSliding) &&
                 (_playerCurrentGun == null ||
                  (!_playerCurrentGun.KnifeActive && !_playerCurrentGun.GrenadeActive));
    }

    // FIRING
    // Consume ammunition and issue the traces for this shot using the configured spread.
    private void Shoot()
    {
        PruneDestroyedEnemyHitMemory();
        _readyToShoot = false;
        _shotSequence++;

        for (int i = 0; i < GunSettings.BulletsPerTap; i++)
            FireRaycast(_shotSequence, false);

        if (_gunRecoil != null)
            _gunRecoil.RecoilFire();

        if (_bulletCasings != null)
            _bulletCasings.Emit(1);

        if (_muzzleFlash != null)
        {
            ParticleSystem muzzle = _muzzleFlash.GetComponent<ParticleSystem>();
            if (muzzle != null) muzzle.Play();
        }

        _bulletsLeft--;
        UpdateHUD();

        if (_allowInvoke)
        {
            float fireRateMultiplier = PerkSystemManager.Instance != null
                ? PerkSystemManager.Instance.GetFireRateMultiplier()
                : 1f;

            float effectiveInterval = GunSettings.TimeBetweenShooting /
                                      Mathf.Max(0.01f, fireRateMultiplier);

            Invoke(nameof(ResetShot), effectiveInterval);
            _allowInvoke = false;
        }
    }

    // Trace the shot and resolve the hit against the target's body part.
    private void FireRaycast(int shotId, bool wasBloodReloadAmmo)
    {
        if (_mainCam == null)
            return;

        float x = Random.Range(-GunSettings.Spread, GunSettings.Spread);
        float y = Random.Range(-GunSettings.Spread, GunSettings.Spread);

        Vector3 direction = _mainCam.transform.forward
            + _mainCam.transform.right * x
            + _mainCam.transform.up * y;
        direction.Normalize();

        RaycastHit[] hits = Physics.RaycastAll(
            _mainCam.transform.position,
            direction,
            GunSettings.GunRange,
            Physics.AllLayers,
            QueryTriggerInteraction.Ignore
        );

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (IsPlayerBlockWall(hit.collider) || hit.collider.name == "Barrier")
                continue;

            Vector3 hitPoint = hit.point;
            Vector3 hitNormal = hit.normal;

            if (hit.transform.gameObject.layer == 11)
            {
                ImpactEffect impact = hit.collider.GetComponent<ImpactEffect>();
                if (impact != null)
                    impact.SpawnBloodEffect(hitPoint, hitNormal);
            }
            else
            {
                if (_metalSparks != null)
                {
                    GameObject sparks = Instantiate(_metalSparks, hitPoint, Quaternion.identity);
                    sparks.transform.forward = hitNormal;
                }

                if (_bulletHole != null)
                {
                    GameObject bulletHole = Instantiate(_bulletHole, hitPoint, Quaternion.identity);
                    bulletHole.transform.rotation = Quaternion.LookRotation(-hitNormal)
                        * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                    Destroy(bulletHole, _bulletHoleDelay);
                }
            }

            EnemyTakeDamage enemyTakeDamage = hit.collider.GetComponent<EnemyTakeDamage>();
            if (enemyTakeDamage != null && enemyTakeDamage.EnemyHealth != null)
            {
                float bodyMultiplier = enemyTakeDamage.BulletBodyType switch
                {
                    EnemyTakeDamage.BodyType.Head => GunSettings.HeadDamageMultiplier,
                    EnemyTakeDamage.BodyType.Chest => GunSettings.ChestDamageMultiplier,
                    EnemyTakeDamage.BodyType.Abdomen => GunSettings.AbdomenDamageMultiplier,
                    _ => 1f
                };

                float hairOfTheDogMultiplier = GetHairOfTheDogRepeatHitMultiplier(
                    enemyTakeDamage.EnemyHealth,
                    shotId
                );

                GameManager gameManager = GameManager.Instance;
                int hitPoints = gameManager != null ? gameManager.GetBulletHitPoints() : 10;
                int killPoints = enemyTakeDamage.BulletBodyType == EnemyTakeDamage.BodyType.Head
                    ? (gameManager != null ? gameManager.GetHeadshotKillPoints() : 100)
                    : (gameManager != null ? gameManager.GetStandardKillPoints() : 60);

                PerkSystemManager perkManager = PerkSystemManager.Instance;
                EnemyHealth hitEnemy = enemyTakeDamage.EnemyHealth;
                float mixerMultiplier = perkManager != null
                    ? perkManager.GetTheMixerWeaponDamageMultiplier(hitEnemy)
                    : 1f;

                if (perkManager != null)
                {
                    perkManager.NotifyTheMixerDifferentDamageSourceHit(
                        hitEnemy,
                        hitEnemy.transform.position,
                        _points);
                }

                hitEnemy.TakeDamageWithScoring(
                    GunSettings.BulletDamage,
                    bodyMultiplier * hairOfTheDogMultiplier * mixerMultiplier,
                    _points,
                    GunSettings,
                    hitPoints,
                    GunSettings.MaximumBulletHitPointsPerEnemy,
                    killPoints,
                    true,
                    _playerHP,
                    wasBloodReloadAmmo
                );

                if (perkManager != null && hitEnemy.Health > 0f)
                {
                    perkManager.TryIgniteWithTequilaSunrise(
                        hitEnemy,
                        this,
                        _points);
                }
            }

            break;
        }
    }

    // Identify gateway walls that bullets can pass through.
    private static bool IsPlayerBlockWall(Collider collider)
    {
        if (collider == null)
            return false;

        int playerBlockWallLayer = LayerMask.NameToLayer("PlayerOnlyWall");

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

    // Count separate shots against the same enemy. Pellets sharing a shot ID cannot trigger the bonus
    // twice.
    private float GetHairOfTheDogRepeatHitMultiplier(
        EnemyHealth enemyHealth,
        int shotId)
    {
        if (enemyHealth == null || PerkSystemManager.Instance == null)
            return 1f;

        if (PerkSystemManager.Instance.GetOwnedTier(PerkEffectType.HairOfTheDog) < 3)
        {
            _enemyHitMemory.Clear();
            return 1f;
        }

        float bonusMultiplier =
            PerkSystemManager.Instance.GetHairOfTheDogRepeatHitMultiplier();

        if (!_enemyHitMemory.TryGetValue(enemyHealth, out EnemyHitMemory memory))
        {
            memory = new EnemyHitMemory
            {
                lastHitTime = Time.time,
                lastBonusTime = -999f,
                lastShotId = shotId
            };

            _enemyHitMemory.Add(enemyHealth, memory);
            return 1f;
        }

        if (memory.lastShotId == shotId)
            return 1f;

        bool hitWithinWindow =
            Time.time - memory.lastHitTime <=
            PerkSystemManager.Instance.HairOfTheDogRepeatHitWindow;

        bool bonusCooldownReady =
            Time.time - memory.lastBonusTime >=
            PerkSystemManager.Instance.HairOfTheDogPerEnemyCooldown;

        memory.lastHitTime = Time.time;
        memory.lastShotId = shotId;

        if (hitWithinWindow && bonusCooldownReady)
        {
            memory.lastBonusTime = Time.time;
            _enemyHitMemory[enemyHealth] = memory;

            PerkSystemManager.Instance.ShowPerkTriggerPopup(PerkEffectType.HairOfTheDog);
            return bonusMultiplier;
        }

        _enemyHitMemory[enemyHealth] = memory;
        return 1f;
    }

    public void ClearHairOfTheDogRepeatHitMemory()
    {
        _enemyHitMemory.Clear();
    }

    // Remove entries for enemies that no longer exist.
    private void PruneDestroyedEnemyHitMemory()
    {
        if (_enemyHitMemory.Count < 128)
            return;

        List<EnemyHealth> keysToRemove = new List<EnemyHealth>();
        foreach (KeyValuePair<EnemyHealth, EnemyHitMemory> pair in _enemyHitMemory)
        {
            if (pair.Key == null)
                keysToRemove.Add(pair.Key);
        }

        foreach (EnemyHealth key in keysToRemove)
            _enemyHitMemory.Remove(key);
    }

    // Limit bonus rounds to the remaining magazine space.
    public int TryAddMagazineRounds(int amount)
    {
        if (amount <= 0 || GunSettings == null)
        {
            return 0;
        }

        int previousAmmo = _bulletsLeft;
        _bulletsLeft = Mathf.Min(GunSettings.MagazineSize, _bulletsLeft + amount);
        int roundsAdded = _bulletsLeft - previousAmmo;

        if (roundsAdded > 0)
            UpdateHUD();

        return roundsAdded;
    }

    private void GunDebug()
    {
        if (_allowRaycastShown && _mainCam != null)
        {
            Debug.DrawRay(
                _mainCam.transform.position,
                _mainCam.transform.forward * GunSettings.GunRange,
                Color.blue
            );
        }
    }

    // Reopen the firing window after the weapon's shot delay.
    private void ResetShot()
    {
        _readyToShoot = true;
        _allowInvoke = true;
    }

    // AIMING AND HUD
    // Blend the weapon pose and camera zoom as the player enters or leaves aim.
    private void UpdateAimPositionAndFOV()
    {
        if (_weaponHolder == null)
            return;

        float time = _timeToAim > 0f ? _aimTimer / _timeToAim : 1f;
        _weaponHolder.localPosition = Vector3.Lerp(_startingPos, _aimingPos, time);
    }

    // Refresh the magazine and reserve counts shown for this gun.
    public void UpdateHUD()
    {
        if (_gunName != null)
            _gunName.text = GunSettings.GunName;

        if (_gunAmmo != null)
            _gunAmmo.text = _bulletsLeft + "/" + ReserveAmmo;
    }
}