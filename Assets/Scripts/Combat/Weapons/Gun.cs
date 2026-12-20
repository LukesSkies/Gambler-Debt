/// Fires physical projectiles and manages the weapon's magazine, recoil and aim.
/// This weapon launches Bullet prefabs. RaycastGun handles weapons that trace shots instantly.

using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class Gun : MonoBehaviour
{
    [Header("Gun Settings")]
    [SerializeField] private GunSettings _gunSettings;
    [SerializeField] private Vector3 _startingPos;
    [SerializeField] private Vector3 _aimingPos;
    [SerializeField] private float _timeToAim;
    public bool Aiming;
    public bool UpdateHUD;
    public bool ReloadQueued;

    [Header("Graphics")]
    public GameObject _muzzleFlash;

    [Header("Debug")]
    [SerializeField] private bool _allowInvoke = true;

    private int _bulletsLeft, _bulletsShot, _reserveAmmo;
    private bool _shooting, _readyToShoot, _reloading, _canAim;

    [Header("Reload Animation Cancelling")]
    [Tooltip("Animator state to crossfade to when a priority action cancels the post-insert reload recovery. Use the exact state name from the weapon Animator's Base Layer.")]
    [SerializeField] private string _reloadCancelStateName = "Idle";
    [SerializeField, Min(0f)] private float _reloadCancelBlendTime = 0.05f;

    private bool _reloadAnimationTailActive;
    private bool _reloadAmmoApplied;
    private int _reloadAnimationStateHash;

    public bool IsReloadCommitted => _reloading;
    public bool IsReloadAnimationTailActive => _reloadAnimationTailActive;

    private TextMeshProUGUI _gunName;
    private TextMeshProUGUI _gunAmmo;

    private Camera _mainCam;
    private Camera _weaponCamera;
    private Transform _attackPoint;
    private Transform _weaponHolder;

    private float _defaultFOV;
    private float _defaultGunFOV;
    private float _aimingFOV;
    private float _aimingGunFOV;
    private float _aimTimer = 0f;

    private Collider _playerCollider;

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

    private void Awake()
    {
        _mainCam = Camera.main;
        _weaponCamera = _mainCam.transform.parent.transform.Find("GunCamera").GetComponent<Camera>();

        _attackPoint = transform.Find("WeaponMesh").transform.Find("AttackPoint");

        _playerCollider = transform.root.Find("PlayerMesh").GetComponent<Collider>();

        _gunRecoil = transform.root.Find("CameraHolder").transform.Find("CameraRecoil").GetComponent<GunRecoil>();
        _playerMove = transform.root.GetComponent<PlayerMove>();
        _playerCurrentGun = GetComponentInParent<PlayerCurrentGun>();

        _weaponHolder = transform.parent;

        _gunName = GameObject.Find("HUD").transform.Find("GunStats").transform.Find("GunName").GetComponent<TextMeshProUGUI>();
        _gunAmmo = GameObject.Find("HUD").transform.Find("GunStats").transform.Find("GunAmmo").GetComponent<TextMeshProUGUI>();

        _points = GetComponentInParent<Points>();
        if (_points == null && _playerCurrentGun != null)
            _points = _playerCurrentGun.GetComponentInChildren<Points>(true);

        _bulletCasings = transform.Find("WeaponMesh").transform.Find("CasingSpawnPoint").transform.Find("BulletCasings").GetComponent<ParticleSystem>();
        _gunAnimator = transform.Find("WeaponMesh").GetComponent<Animator>();
    }

    void Start()
    {
        _defaultFOV = Camera.main.fieldOfView;
        _defaultGunFOV = _weaponCamera.fieldOfView;

        _aimingFOV = _defaultFOV - 20f;
        _aimingGunFOV = _defaultGunFOV - 20f;

        _weaponHolder.localPosition = _startingPos;

        _bulletsLeft = _gunSettings.MagazineSize;
        _readyToShoot = true;
        _canAim = true;

        _reserveAmmo = _gunSettings.ReserveAmmo;

        _gunRecoil.GunSettings = _gunSettings;

        UpdateHUD = true;
    }

    void Update()
    {
        PlayerInput();
        HUD();

        if (_reloading && _gunAnimator != null)
            _gunAnimator.speed = GetReloadSpeedMultiplier();

        UpdateReloadAnimationTailState();
    }

    // AMMO DISPLAY
    // Show the current magazine and reserve counts for the equipped weapon.
    private void HUD()
    {
        if (UpdateHUD)
        {
            _gunName.text = _gunSettings.GunName;
            _gunAmmo.text = _bulletsLeft + "/" + _reserveAmmo;
        }
    }

    // FIRE AND RELOAD INPUT
    // Check fire timing, ammo and reload state before starting a shot.
    private void PlayerInput()
    {
        if (_gunSettings.AllowButtonHold)
        {
            _shooting = Input.GetMouseButton(0);
        }
        else
        {
            _shooting = Input.GetMouseButtonDown(0);
        }

        Aiming = Input.GetMouseButton(1);

        bool inAlternateAction = _playerCurrentGun != null &&
                                 (_playerCurrentGun.KnifeActive || _playerCurrentGun.GrenadeActive);

        if (ReloadQueued)
        {
            if (!inAlternateAction &&
                _bulletsLeft < _gunSettings.MagazineSize &&
                !_reloading && !_reloadAnimationTailActive && _reserveAmmo > 0)
            {
                BeginReload();
            }

            ReloadQueued = false;
        }

        if (!inAlternateAction && !_reloading && !_reloadAnimationTailActive &&
            _bulletsLeft <= 0 && _reserveAmmo > 0)
        {
            BeginReload();
        }

        if (Aiming && !_reloading && _reloadAnimationTailActive && _playerCurrentGun != null)
            _playerCurrentGun.TryPrepareForPriorityAction();

        if (_canAim && Aiming)
        {
            if (_playerCurrentGun == null || _playerCurrentGun.TryPrepareForPriorityAction())
            {
                _aimTimer += Time.deltaTime;
                _gunRecoil.IsAiming = true;
            }
            else
            {
                _canAim = false;
                _aimTimer = 0f;
                _gunRecoil.IsAiming = false;
            }
        }
        else
        {
            _aimTimer -= Time.deltaTime;
            _gunRecoil.IsAiming = false;
        }

        _aimTimer = Mathf.Clamp(_aimTimer, 0f, _timeToAim);

        UpdateAimPositionAndFOV();

        if (_playerMove.IsSliding)
        {
            _canAim = false;
        }
        else
        {
            _canAim = !_reloading && !_reloadAnimationTailActive;
        }

        bool grenadeBlocksShooting = _playerCurrentGun != null &&
            _playerCurrentGun.GrenadeActive &&
            (PerkSystemManager.Instance == null ||
             !PerkSystemManager.Instance.HasArmedAndDangerousTierOne());

        if (_readyToShoot && _shooting && !_reloading && _bulletsLeft > 0 &&
            _playerCurrentGun != null && _playerCurrentGun.CanShoot &&
            !_playerCurrentGun.KnifeActive && !grenadeBlocksShooting)
        {
            if (_playerCurrentGun.TryPrepareForPriorityAction())
            {
                _bulletsShot = 0;
                Shoot();
            }
        }
    }

    // Start the reload using the player's current speed bonus.
    private void BeginReload()
    {
        if (_gunAnimator == null || _reloading || _reloadAnimationTailActive)
            return;

        _reloading = true;
        _reloadAnimationTailActive = true;
        _reloadAmmoApplied = false;
        _reloadAnimationStateHash = 0;
        _canAim = false;

        _gunAnimator.speed = GetReloadSpeedMultiplier();
        _gunAnimator.SetTrigger("Reloading");
    }

    private float GetReloadSpeedMultiplier()
    {
        return PerkSystemManager.Instance != null
            ? Mathf.Max(0.01f, PerkSystemManager.Instance.GetReloadSpeedMultiplier())
            : 1f;
    }

    private float GetFireRateMultiplier()
    {
        return PerkSystemManager.Instance != null
            ? Mathf.Max(0.01f, PerkSystemManager.Instance.GetFireRateMultiplier())
            : 1f;
    }

    // PROJECTILE FIRE
    // Aim through the camera and launch the projectile from the weapon towards that target.
    private void Shoot()
    {
        PruneDestroyedEnemyHitMemory();
        _readyToShoot = false;
        _shotSequence++;

        Ray ray = _mainCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
        Vector3 targetPoint = GetAimTargetPointThroughPlayerBlockWall(ray);

        Vector3 directionWithoutSpread = targetPoint - _attackPoint.position;

        float x = Random.Range(-_gunSettings.Spread, _gunSettings.Spread);
        float y = Random.Range(-_gunSettings.Spread, _gunSettings.Spread);

        targetPoint += _mainCam.transform.right * x;
        targetPoint += _mainCam.transform.up * y;

        Vector3 directionWithSpread = (targetPoint - _attackPoint.position).normalized;

        GameObject currentBullet = Instantiate(_gunSettings.Bullet, _attackPoint.position, Quaternion.identity);

        currentBullet.transform.forward = directionWithSpread.normalized;

        currentBullet.GetComponent<Rigidbody>().AddForce(directionWithSpread.normalized * _gunSettings.ShootForce, ForceMode.Impulse);
        currentBullet.GetComponent<Rigidbody>().AddForce(_mainCam.transform.up * _gunSettings.UpwardForce, ForceMode.Impulse);

        Bullet bullet = currentBullet.GetComponent<Bullet>();
        if (bullet != null)
        {
            bullet.PointsScript = _points;
            bullet.ConfigureScoring(_points, _gunSettings);
            bullet.BulletDamage = _gunSettings.BulletDamage;
            bullet.HeadDamageMultiplier = _gunSettings.HeadDamageMultiplier;
            bullet.ChestDamageMultiplier = _gunSettings.ChestDamageMultiplier;
            bullet.AbdomenDamageMultiplier = _gunSettings.AbdomenDamageMultiplier;
            bullet.ConfigureHairOfTheDog(this, _shotSequence);
        }
        Physics.IgnoreCollision(_playerCollider, currentBullet.GetComponent<Collider>());

        _gunRecoil.RecoilFire();

        _bulletCasings.Emit(1);

        if (_muzzleFlash != null)
        {
            _muzzleFlash.GetComponent<ParticleSystem>().Play();
        }

        _bulletsLeft--;
        _bulletsShot++;

        float fireRateMultiplier = GetFireRateMultiplier();

        if (_allowInvoke)
        {
            float effectiveInterval = _gunSettings.TimeBetweenShooting / fireRateMultiplier;
            Invoke(nameof(ResetShot), effectiveInterval);
            _allowInvoke = false;
        }

        if (_bulletsShot < _gunSettings.BulletsPerTap && _bulletsLeft > 0)
        {
            float effectiveShotInterval = _gunSettings.TimeBetweenShots / fireRateMultiplier;
            Invoke(nameof(ResetShot), effectiveShotInterval);
        }
    }

    // Look past player barriers when finding the point to aim at.
    private Vector3 GetAimTargetPointThroughPlayerBlockWall(Ray ray)
    {
        RaycastHit[] hits = Physics.RaycastAll(
            ray,
            Mathf.Infinity,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.UseGlobal);

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        int playerBlockWallLayer = LayerMask.NameToLayer("PlayerOnlyWall");

        for (int i = 0; i < hits.Length; i++)
        {
            if (IsPlayerBlockWall(hits[i].collider, playerBlockWallLayer))
                continue;

            return hits[i].point;
        }

        return ray.GetPoint(75f);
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

    // Allow the next shot once the weapon's firing delay has elapsed.
    private void ResetShot()
    {
        _readyToShoot = true;
        _allowInvoke = true;
    }

    // MAGAZINE AND RELOAD ANIMATION
    // Transfer only enough reserve ammo to fill the magazine when the animation reaches insertion.
    public void Reload()
    {
        if (!_reloading)
            return;

        if (PerkSystemManager.Instance != null)
            PerkSystemManager.Instance.TryDetonateTequilaSunriseBurningEnemies(this, _points);

        int bulletsNeeded = _gunSettings.MagazineSize - _bulletsLeft;
        int bulletsToReload = Mathf.Min(bulletsNeeded, _reserveAmmo);
        _bulletsLeft += bulletsToReload;
        _reserveAmmo -= bulletsToReload;

        _reloading = false;
        _reloadAmmoApplied = true;
        _reloadAnimationTailActive = true;

        if (_gunAnimator != null)
            _reloadAnimationStateHash = _gunAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash;

        _canAim = false;
        UpdateHUD = true;
    }

    // Release the weapon from reload recovery when the clip finishes.
    public void ReloadAnimationFinished()
    {
        if (_reloadAmmoApplied)
            FinishReloadAnimationTail();
    }

    // Allow another action to skip the remaining animation after the magazine is in.
    public void CancelReloadAnimationTailForPriorityAction()
    {
        if (_reloading || !_reloadAnimationTailActive || !_reloadAmmoApplied)
            return;

        if (_gunAnimator != null)
        {
            bool transitioned = TryCrossFadeToReloadCancelState();
            if (!transitioned && _reloadAnimationStateHash != 0)
                _gunAnimator.Play(_reloadAnimationStateHash, 0, 1f);

            _gunAnimator.speed = 1f;
        }

        FinishReloadAnimationTail();
    }

    // Look for a usable animation state before interrupting reload recovery.
    private bool TryCrossFadeToReloadCancelState()
    {
        if (_gunAnimator == null || string.IsNullOrWhiteSpace(_reloadCancelStateName))
            return false;

        int simpleHash = Animator.StringToHash(_reloadCancelStateName);
        if (_gunAnimator.HasState(0, simpleHash))
        {
            _gunAnimator.CrossFadeInFixedTime(simpleHash, _reloadCancelBlendTime, 0);
            return true;
        }

        int fullPathHash = Animator.StringToHash("Base Layer." + _reloadCancelStateName);
        if (_gunAnimator.HasState(0, fullPathHash))
        {
            _gunAnimator.CrossFadeInFixedTime(fullPathHash, _reloadCancelBlendTime, 0);
            return true;
        }

        return false;
    }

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
        _canAim = _playerMove == null || !_playerMove.IsSliding;

        if (_gunAnimator != null)
            _gunAnimator.speed = 1f;
    }

    // Limit extra rounds to the space left in the magazine.
    public int TryAddMagazineRounds(int amount)
    {
        if (amount <= 0 || _gunSettings == null)
            return 0;

        int previousAmmo = _bulletsLeft;
        _bulletsLeft = Mathf.Min(_gunSettings.MagazineSize, _bulletsLeft + amount);
        int roundsAdded = _bulletsLeft - previousAmmo;

        if (roundsAdded > 0 && _gunAmmo != null)
            _gunAmmo.text = _bulletsLeft + "/" + _reserveAmmo;

        return roundsAdded;
    }

    // Track consecutive hits by enemy so different body parts share the same bonus.
    public float GetHairOfTheDogRepeatHitMultiplier(EnemyHealth enemyHealth, int shotId)
    {
        if (enemyHealth == null || PerkSystemManager.Instance == null)
            return 1f;

        if (PerkSystemManager.Instance.GetOwnedTier(PerkEffectType.HairOfTheDog) < 3)
        {
            _enemyHitMemory.Clear();
            return 1f;
        }

        float bonusMultiplier = PerkSystemManager.Instance.GetHairOfTheDogRepeatHitMultiplier();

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

        bool hitWithinWindow = Time.time - memory.lastHitTime <=
            PerkSystemManager.Instance.HairOfTheDogRepeatHitWindow;
        bool bonusCooldownReady = Time.time - memory.lastBonusTime >=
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

    // AIMING
    // Blend the weapon pose and camera zoom together as the player aims.
    private void UpdateAimPositionAndFOV()
    {
        float time = _aimTimer / _timeToAim;
        _weaponHolder.localPosition = Vector3.Lerp(_startingPos, _aimingPos, time);
        _mainCam.fieldOfView = Mathf.Lerp(_defaultFOV, _aimingFOV, time);
        _weaponCamera.fieldOfView = Mathf.Lerp(_defaultGunFOV, _aimingGunFOV, time);
    }

    private void OnDisable()
    {
        UpdateHUD = false;
    }

    private void OnEnable()
    {
        UpdateHUD = true;
    }
}