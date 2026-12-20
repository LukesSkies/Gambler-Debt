/// Manages player health, damage feedback, regeneration, Blood Reload and death.
/// EnemyHealth supplies charge progress. RaycastGun spends health per round and Death handles the revive
/// path.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.Serialization;

public class PlayerHP : MonoBehaviour, IDamageable
{
    private GameplayMenus _gameplayMenus;

    public float Health { get; set; }
    [SerializeField] private float _debugCurrentHealth;
    public float MaxHealth;

    [Header("Critical Health")]
    [SerializeField, Range(0f, 100f)] private float criticalHealthPercent = 25f;
    [SerializeField] private UnityEvent<bool> onCriticalHealthChanged = new UnityEvent<bool>();
    private bool _lastCriticalState;

    public bool IsCriticalHealth =>
        !DeathToggle && Health > 0f && MaxHealth > 0f &&
        Health <= MaxHealth * Mathf.Clamp(criticalHealthPercent, 0f, 100f) / 100f;

    [Header("No Damage Kill Streak")]
    [SerializeField, Min(1)] private int killsRequiredForStreak = 5;
    [SerializeField] private bool bloodReloadBreaksStreak;

    public int KillsWithoutDamage { get; private set; }
    public bool IsOnKillStreak => !DeathToggle && Health > 0f &&
        KillsWithoutDamage >= Mathf.Max(1, killsRequiredForStreak);

    public void RegisterConfirmedKill()
    {
        if (Health > 0f && !DeathToggle && isActiveAndEnabled)
            KillsWithoutDamage++;
    }

    public void ResetKillStreak()
    {
        KillsWithoutDamage = 0;
    }

    // Sample once after gameplay updates, including regeneration and perk changes.
    private void LateUpdate()
    {
        bool critical = IsCriticalHealth;
        if (critical == _lastCriticalState)
            return;

        _lastCriticalState = critical;
        onCriticalHealthChanged.Invoke(critical);
    }

    [Header("Health Regeneration")]
    [Min(0f)] public float WaitUntilRegen = 5f;
    [Min(0f)][SerializeField] private float baseHealthRegenPerSecond = 10f;

    [SerializeField, Min(1f)] private float _healthRegenMultiplier = 1f;
    private Coroutine _regenHealth;
    private Coroutine _temporaryPerkRegenRoutine;
    private bool _healthInitialized;
    private float _healthRegenBlockedUntil;

    [Header("Blood Reload Charge")]
    [Tooltip("Actual damage dealt to enemies required to fill one Blood Reload charge. Damage from weapons, melee and equipment counts.")]
    [Min(1f)][SerializeField] private float bloodReloadDamageRequired = 600f;

    [Header("Blood Reload Wave Lockout")]
    [Tooltip("Blood Reload is locked once this percentage or less of the wave's total enemy count remains unspawned. The check uses WaveSpawner.RemainingToSpawn, not living enemies. 20 means 20%.")]
    [FormerlySerializedAs("bloodReloadRemainingSpawnFractionRequired")]
    [Range(0f, 100f)][SerializeField] private float bloodReloadRemainingSpawnPercentRequired = 20f;
    [SerializeField] private WaveSpawner bloodReloadWaveSpawner;

    [Header("Blood Reload Health Cost")]
    [Tooltip("Lowest health Blood Reload is allowed to leave the player on. Set to 10 for the intended risk/reward floor.")]
    [Min(1f)][SerializeField] private float bloodReloadMinimumHealth = 10f;
    [Tooltip("How many seconds after the player releases or completes Blood Reload before normal health regeneration may resume. This delay is measured from the end of Blood Reload.")]
    [Min(0f)][SerializeField] private float bloodReloadRegenDelayAfterUseSeconds = 10f;

    private bool _bloodReloadActive;

    [Header("Blood Reload HUD")]
    [Tooltip("The main Blood Reload icon. It is only greyed out when the wave-spawn lockout is active.")]
    [SerializeField] private Image bloodReloadIconImage;
    [Tooltip("Overlay image showing charge progress. Set to a Radial 360 fill; this script also configures it at runtime.")]
    [SerializeField] private Image bloodReloadRadialFillImage;
    [Tooltip("Tint used for the icon and radial fill while Blood Reload is locked by the wave-spawn threshold.")]
    [SerializeField] private Color bloodReloadLockedColor = new Color(0.35f, 0.35f, 0.35f, 0.8f);

    private float _bloodReloadDamage;
    private Color _bloodReloadIconOriginalColor = Color.white;
    private Color _bloodReloadRadialOriginalColor = Color.white;
    private bool _bloodReloadHudColorsCached;

    [Header("Six Pack Settings")]
    [Tooltip("Damage from one standard enemy hit. Set this to the normal enemy attack damage, not a special attack.")]
    [Min(0.01f)][SerializeField] private float standardEnemyHitDamage = 20f;
    [Min(0.001f)][SerializeField] private float healthThresholdEpsilon = 0.01f;

    private float _baseMaxHealth;
    [SerializeField, Range(0, 3)] private int _sixPackTier;
    private float _configuredTierThreeRegenMultiplier = 1.25f;

    [Header("Bottom Shelf Tier 3")]
    [Tooltip("Connect this event to the game's EXISTING normal respawn method. It is invoked instead of opening the death mini-game when Bottom Shelf Tier 3 saves the player.")]
    [SerializeField] private UnityEvent onBottomShelfAutomaticRespawn = new UnityEvent();

    [Header("Debug")]
    [SerializeField] private bool WaitForHealthRegen;
    public bool DeathToggle;

    public int AmountOfDowns;

    [SerializeField] private Animation _redFlash;

    [Header("Damage Flash Safety")]
    [Tooltip("Clear the damage flash immediately when the game is paused, a menu is opened, or the player enters the downed/dead state.")]
    [SerializeField] private bool clearDamageFlashOnPauseOrDeath = true;

    private AnimationState _redFlashState;
    private bool _redFlashPlaying;
    private float _redFlashElapsed;
    private float _redFlashDuration;
    private bool _redFlashWarningShown;

    private CanvasGroup[] _redFlashCanvasGroups = new CanvasGroup[0];
    private float[] _redFlashCanvasGroupOriginalAlphas = new float[0];
    private Graphic[] _redFlashGraphics = new Graphic[0];
    private Color[] _redFlashGraphicOriginalColors = new Color[0];
    private SpriteRenderer[] _redFlashSpriteRenderers = new SpriteRenderer[0];
    private Color[] _redFlashSpriteOriginalColors = new Color[0];

    public int SixPackTier => _sixPackTier;
    public float HealthRegenMultiplier => _healthRegenMultiplier;
    public float BaseHealthRegenPerSecond => baseHealthRegenPerSecond;

    public float BloodReloadCharge =>
        Mathf.Clamp01(_bloodReloadDamage / Mathf.Max(1f, bloodReloadDamageRequired));

    public float BloodReloadDamageProgress => _bloodReloadDamage;
    public float BloodReloadDamageRequired => Mathf.Max(1f, bloodReloadDamageRequired);
    public bool IsBloodReloadCharged => _bloodReloadDamage >= BloodReloadDamageRequired;
    public float BloodReloadMinimumHealth => Mathf.Max(1f, bloodReloadMinimumHealth);
    public float BloodReloadAvailableHealth => Mathf.Max(0f, Health - BloodReloadMinimumHealth);
    public bool IsBloodReloadActive => _bloodReloadActive;

    // The cutoff counts only enemies still waiting to spawn.
    public bool HasEnoughActiveEnemiesForBloodReload()
    {
        if (bloodReloadWaveSpawner == null)
            bloodReloadWaveSpawner = FindFirstObjectByType<WaveSpawner>();

        if (bloodReloadWaveSpawner == null || !bloodReloadWaveSpawner.IsWaveActive)
            return false;

        int totalWaveEnemies = bloodReloadWaveSpawner.TotalWaveEnemyCount;
        if (totalWaveEnemies <= 0)
            return false;

        int remainingToSpawn = bloodReloadWaveSpawner.RemainingToSpawn;
        float requiredRemainingToSpawn =
            totalWaveEnemies * (Mathf.Clamp(bloodReloadRemainingSpawnPercentRequired, 0f, 100f) / 100f);

        // Reaching the exact cutoff already locks Blood Reload.
        return remainingToSpawn > requiredRemainingToSpawn;
    }

    public bool CanUseBloodReload =>
        isActiveAndEnabled &&
        !DeathToggle &&
        Health > BloodReloadMinimumHealth &&
        Time.timeScale > 0f &&
        IsBloodReloadCharged &&
        HasEnoughActiveEnemiesForBloodReload();

    // Build one charge from actual enemy health lost. Extra damage cannot bank another charge.
    public void RegisterBloodReloadDamage(float actualDamage)
    {
        if (!isActiveAndEnabled || DeathToggle || Health <= 0f ||
            actualDamage <= 0f || IsBloodReloadCharged)
        {
            return;
        }

        _bloodReloadDamage = Mathf.Min(
            BloodReloadDamageRequired,
            _bloodReloadDamage + actualDamage);
    }

    // Spend the charge once. The gun pays health separately for each round.
    public bool TryActivateBloodReload()
    {
        if (_bloodReloadActive || !CanUseBloodReload)
            return false;

        _bloodReloadDamage = 0f;
        _bloodReloadActive = true;

        StopHealthRegeneration();
        WaitForHealthRegen = Health > 0f && Health < MaxHealth;
        return true;
    }

    // Reduce the last payment if the full cost would drop health below the minimum.
    public float SpendBloodReloadHealth(float requestedAmount)
    {
        if (!_bloodReloadActive || !isActiveAndEnabled || DeathToggle ||
            Health <= 0f || requestedAmount <= 0f)
        {
            return 0f;
        }

        float availableHealth = BloodReloadAvailableHealth;
        if (availableHealth <= 0.0001f)
            return 0f;

        float amountSpent = Mathf.Min(requestedAmount, availableHealth);
        Health = Mathf.Max(BloodReloadMinimumHealth, Health - amountSpent);
        if (bloodReloadBreaksStreak && amountSpent > 0f)
            ResetKillStreak();
        WaitForHealthRegen = Health > 0f && Health < MaxHealth;
        return amountSpent;
    }

    // Delay regeneration after the player stops trading health for ammo.
    public void EndBloodReload()
    {
        if (!_bloodReloadActive)
            return;

        _bloodReloadActive = false;
        float regenDeadline = Time.time + Mathf.Max(0f, bloodReloadRegenDelayAfterUseSeconds);
        _healthRegenBlockedUntil = Mathf.Max(_healthRegenBlockedUntil, regenDeadline);
        WaitForHealthRegen = Health > 0f && Health < MaxHealth;
    }

    // Keep the charge check available to callers using the earlier Blood Reload interface.
    public bool TryConsumeBloodReloadCharge()
    {
        return TryActivateBloodReload();
    }

    public void ResetBloodReloadCharge()
    {
        _bloodReloadDamage = 0f;
    }

    // BLOOD RELOAD DISPLAY
    // Save the original HUD colours so the charge display can return to its normal state.
    private void CacheBloodReloadHudColors()
    {
        if (_bloodReloadHudColorsCached)
            return;

        if (bloodReloadIconImage != null)
            _bloodReloadIconOriginalColor = bloodReloadIconImage.color;
        if (bloodReloadRadialFillImage != null)
            _bloodReloadRadialOriginalColor = bloodReloadRadialFillImage.color;

        _bloodReloadHudColorsCached = true;
    }

    // Show charge progress and whether the wave still allows activation.
    private void UpdateBloodReloadHUD()
    {
        CacheBloodReloadHudColors();

        bool waveLocked = !HasEnoughActiveEnemiesForBloodReload();
        float fill = BloodReloadCharge;

        if (bloodReloadRadialFillImage != null)
        {
            bloodReloadRadialFillImage.type = Image.Type.Filled;
            bloodReloadRadialFillImage.fillMethod = Image.FillMethod.Radial360;
            bloodReloadRadialFillImage.fillOrigin = (int)Image.Origin360.Top;
            bloodReloadRadialFillImage.fillClockwise = true;
            bloodReloadRadialFillImage.fillAmount = fill;
            bloodReloadRadialFillImage.raycastTarget = false;
            bloodReloadRadialFillImage.color = waveLocked
                ? bloodReloadLockedColor
                : _bloodReloadRadialOriginalColor;
        }

        if (bloodReloadIconImage != null)
        {
            bloodReloadIconImage.color = waveLocked
                ? bloodReloadLockedColor
                : _bloodReloadIconOriginalColor;
        }
    }

    // Restore the player's health after a successful revive.
    public void RestoreHealthAfterRevive()
    {
        ResetKillStreak();
        _bloodReloadActive = false;
        _healthRegenBlockedUntil = Time.time;
        Health = MaxHealth;
        DeathToggle = false;
    }

    public float LastStandDurationMultiplier => 1f;

    public bool IsFallDamageImmune =>
        PerkSystemManager.Instance != null &&
        PerkSystemManager.Instance.IsFallDamageImmune();

    public bool HasBottomShelfAutomaticRespawnCallback =>
        onBottomShelfAutomaticRespawn != null &&
        onBottomShelfAutomaticRespawn.GetPersistentEventCount() > 0;

    private void Awake()
    {
        if (bloodReloadRemainingSpawnPercentRequired > 0f &&
            bloodReloadRemainingSpawnPercentRequired <= 1f)
        {
            bloodReloadRemainingSpawnPercentRequired *= 100f;
        }

        CacheRedFlashVisuals();
        ClearRedFlashImmediately();
        if (bloodReloadWaveSpawner == null)
            bloodReloadWaveSpawner = FindFirstObjectByType<WaveSpawner>();
        CacheBloodReloadHudColors();
    }

    private void Start()
    {
        InitializeHealthValues();

        GameObject menusObject = GameObject.Find("Menus&QTE");
        if (menusObject != null)
            _gameplayMenus = menusObject.GetComponent<GameplayMenus>();
        else
            Debug.LogWarning("PlayerHP could not find Menus&QTE.", this);
    }

    // STARTING HEALTH
    // Set starting health before applying any changes to the player's maximum.
    private void InitializeHealthValues()
    {
        if (_healthInitialized || GameManager.Instance == null)
            return;

        _baseMaxHealth = Mathf.Max(1f, GameManager.Instance.PlayerHealth);
        MaxHealth = _baseMaxHealth;
        Health = _baseMaxHealth;
        _healthInitialized = true;
    }

    // Refresh both HUD effects and start regeneration only when another healing routine is not running.
    private void Update()
    {
        UpdateDamageFlash();
        UpdateBloodReloadHUD();

        if (_debugCurrentHealth != Health)
            _debugCurrentHealth = Health;

        if (WaitForHealthRegen &&
            _regenHealth == null &&
            Health > 0f &&
            Health < MaxHealth)
        {
            _regenHealth = StartCoroutine(RegenHealth());
        }

        if (Input.GetKeyDown(KeyCode.H))
            Health = 0f;

        if (Health <= 0f && !DeathToggle)
        {
            DeathToggle = true;
            Health = 0f;

            ClearRedFlashImmediately();

            Death();
        }
    }

    // DAMAGE FLASH
    // Remember the overlay settings that must be restored when the hit flash ends.
    private void CacheRedFlashVisuals()
    {
        if (_redFlash == null)
            return;

        _redFlashCanvasGroups = _redFlash.GetComponentsInChildren<CanvasGroup>(true);
        _redFlashCanvasGroupOriginalAlphas = new float[_redFlashCanvasGroups.Length];
        for (int i = 0; i < _redFlashCanvasGroups.Length; i++)
        {
            if (_redFlashCanvasGroups[i] != null)
                _redFlashCanvasGroupOriginalAlphas[i] = _redFlashCanvasGroups[i].alpha;
        }

        _redFlashGraphics = _redFlash.GetComponentsInChildren<Graphic>(true);
        _redFlashGraphicOriginalColors = new Color[_redFlashGraphics.Length];
        for (int i = 0; i < _redFlashGraphics.Length; i++)
        {
            if (_redFlashGraphics[i] != null)
                _redFlashGraphicOriginalColors[i] = _redFlashGraphics[i].color;
        }

        _redFlashSpriteRenderers = _redFlash.GetComponentsInChildren<SpriteRenderer>(true);
        _redFlashSpriteOriginalColors = new Color[_redFlashSpriteRenderers.Length];
        for (int i = 0; i < _redFlashSpriteRenderers.Length; i++)
        {
            if (_redFlashSpriteRenderers[i] != null)
                _redFlashSpriteOriginalColors[i] = _redFlashSpriteRenderers[i].color;
        }
    }

    // Look for a playable animation state and register the default clip if it is missing.
    private AnimationState ResolveRedFlashState()
    {
        if (_redFlash == null)
            return null;

        if (_redFlash.clip != null)
        {
            AnimationState defaultState = _redFlash[_redFlash.clip.name];
            if (defaultState == null)
            {
                _redFlash.AddClip(_redFlash.clip, _redFlash.clip.name);
                defaultState = _redFlash[_redFlash.clip.name];
            }

            if (defaultState != null)
                return defaultState;
        }

        foreach (AnimationState state in _redFlash)
        {
            if (state != null)
                return state;
        }

        if (!_redFlashWarningShown)
        {
            _redFlashWarningShown = true;
            Debug.LogWarning(
                $"{name}: Damage flash Animation has no playable clip. Assign a default clip and add it to the Animation component's Animations list.",
                this);
        }

        return null;
    }

    // Start the hit feedback using the available screen effect.
    private void PlayDamageFlash()
    {
        if (_redFlash == null)
            return;

        if (_redFlashCanvasGroups.Length == 0 &&
            _redFlashGraphics.Length == 0 &&
            _redFlashSpriteRenderers.Length == 0)
        {
            CacheRedFlashVisuals();
        }

        RestoreRedFlashOriginalVisuals();

        _redFlash.enabled = true;
        _redFlash.Stop();

        AnimationState state = ResolveRedFlashState();
        if (state == null)
        {
            ClearRedFlashImmediately();
            return;
        }

        state.enabled = true;
        state.weight = 1f;
        state.time = 0f;
        state.speed = 1f;
        state.wrapMode = WrapMode.ClampForever;

        bool started = _redFlash.Play(state.name, PlayMode.StopAll);
        if (!started)
        {
            if (!_redFlashWarningShown)
            {
                _redFlashWarningShown = true;
                Debug.LogWarning($"{name}: Could not start damage flash animation '{state.name}'.", this);
            }

            ClearRedFlashImmediately();
            return;
        }

        _redFlashState = _redFlash[state.name];
        if (_redFlashState == null)
            _redFlashState = state;

        _redFlashState.enabled = true;
        _redFlashState.weight = 1f;
        _redFlashState.speed = 0f;
        _redFlashState.wrapMode = WrapMode.ClampForever;
        _redFlashState.time = 0f;
        _redFlash.Sample();

        _redFlashElapsed = 0f;
        _redFlashDuration = Mathf.Max(0.01f, _redFlashState.length);
        _redFlashPlaying = true;
    }

    // Advance the hit effect and restore the original overlay when it finishes.
    private void UpdateDamageFlash()
    {
        if (!_redFlashPlaying)
            return;

        GameManager gameManager = GameManager.Instance;
        bool screenShouldBeClear =
            Health <= 0f ||
            DeathToggle ||
            Time.timeScale <= 0f ||
            (clearDamageFlashOnPauseOrDeath && gameManager != null &&
                (gameManager.Paused || gameManager.PlayerDead || gameManager.RoundMenuOpen));

        if (screenShouldBeClear)
        {
            ClearRedFlashImmediately();
            return;
        }

        if (_redFlash == null || _redFlashState == null)
        {
            ClearRedFlashImmediately();
            return;
        }

        _redFlashElapsed += Time.unscaledDeltaTime;
        _redFlashState.time = Mathf.Min(_redFlashElapsed, _redFlashDuration);
        _redFlash.Sample();

        if (_redFlashElapsed >= _redFlashDuration)
            ClearRedFlashImmediately();
    }

    // Put the overlay back to its original appearance.
    private void RestoreRedFlashOriginalVisuals()
    {
        for (int i = 0; i < _redFlashCanvasGroups.Length; i++)
        {
            if (_redFlashCanvasGroups[i] != null)
                _redFlashCanvasGroups[i].alpha = _redFlashCanvasGroupOriginalAlphas[i];
        }

        for (int i = 0; i < _redFlashGraphics.Length; i++)
        {
            if (_redFlashGraphics[i] != null)
                _redFlashGraphics[i].color = _redFlashGraphicOriginalColors[i];
        }

        for (int i = 0; i < _redFlashSpriteRenderers.Length; i++)
        {
            if (_redFlashSpriteRenderers[i] != null)
                _redFlashSpriteRenderers[i].color = _redFlashSpriteOriginalColors[i];
        }
    }

    // Stop the flash and restore the original visuals when the player leaves play or revives.
    private void ClearRedFlashImmediately()
    {
        _redFlashPlaying = false;
        _redFlashElapsed = 0f;
        _redFlashDuration = 0f;

        if (_redFlash != null)
        {
            _redFlash.Stop();
            _redFlash.enabled = false;
        }

        if (_redFlashState != null)
        {
            _redFlashState.enabled = false;
            _redFlashState.speed = 1f;
            _redFlashState = null;
        }

        for (int i = 0; i < _redFlashCanvasGroups.Length; i++)
        {
            if (_redFlashCanvasGroups[i] != null)
                _redFlashCanvasGroups[i].alpha = 0f;
        }

        for (int i = 0; i < _redFlashGraphics.Length; i++)
        {
            if (_redFlashGraphics[i] == null)
                continue;

            Color colour = _redFlashGraphics[i].color;
            colour.a = 0f;
            _redFlashGraphics[i].color = colour;
        }

        for (int i = 0; i < _redFlashSpriteRenderers.Length; i++)
        {
            if (_redFlashSpriteRenderers[i] == null)
                continue;

            Color colour = _redFlashSpriteRenderers[i].color;
            colour.a = 0f;
            _redFlashSpriteRenderers[i].color = colour;
        }
    }

    private void OnDisable()
    {
        if (bloodReloadIconImage != null && _bloodReloadHudColorsCached)
            bloodReloadIconImage.color = _bloodReloadIconOriginalColor;
        if (bloodReloadRadialFillImage != null && _bloodReloadHudColorsCached)
            bloodReloadRadialFillImage.color = _bloodReloadRadialOriginalColor;
        ClearRedFlashImmediately();
    }

    private void OnDestroy()
    {
        ClearRedFlashImmediately();
    }

    // INCOMING DAMAGE
    // Reduce health, play hit feedback and delay recovery. Lethal damage enters the death sequence.
    public void TakeDamage(float amount, float damageMultiplier = 1f)
    {
        if (Health <= 0f)
            return;

        float finalDamage = Mathf.Max(0f, amount * damageMultiplier);
        if (finalDamage <= 0f)
            return;

        float healthAfterDamage = Mathf.Max(0f, Health - finalDamage);

        if (healthAfterDamage <= 0f)
            ClearRedFlashImmediately();
        else
            PlayDamageFlash();

        if (healthAfterDamage < Health)
            ResetKillStreak();

        Health = healthAfterDamage;

        ExtendHealthRegenDelayFromNow();
        StopHealthRegeneration();
        WaitForHealthRegen = true;
    }

    // Move the next possible regeneration time forward after a hit.
    private void ExtendHealthRegenDelayFromNow()
    {
        float normalDelayEnd = Time.time + Mathf.Max(0f, WaitUntilRegen);
        _healthRegenBlockedUntil = Mathf.Max(
            _healthRegenBlockedUntil,
            normalDelayEnd
        );
    }

    // Check fall protection before applying landing damage.
    public void TakeFallDamage(float amount)
    {
        if (IsFallDamageImmune)
            return;

        TakeDamage(amount);
    }

    // Apply the current revive perk to the time available in last stand.
    public float ModifyLastStandDuration(float baseDuration)
    {
        return Mathf.Max(0f, baseDuration);
    }

    // HEALING AND REGENERATION
    // Limit restored health to the player's current maximum.
    public void Heal(float amount)
    {
        Health = Mathf.Clamp(Health + amount, 0f, MaxHealth);

        if (Health >= MaxHealth)
        {
            if (_regenHealth != null)
            {
                StopCoroutine(_regenHealth);
                _regenHealth = null;
            }

            WaitForHealthRegen = false;
            _healthRegenBlockedUntil = Time.time;
        }
    }

    // Start a timed healing effect from a perk.
    public void StartTemporaryPerkRegeneration(float duration, float healthPerSecond)
    {
        if (duration <= 0f || healthPerSecond <= 0f ||
            Health <= 0f || DeathToggle || !isActiveAndEnabled)
        {
            return;
        }

        if (_temporaryPerkRegenRoutine != null)
        {
            StopCoroutine(_temporaryPerkRegenRoutine);
            _temporaryPerkRegenRoutine = null;
        }

        _temporaryPerkRegenRoutine = StartCoroutine(
            TemporaryPerkRegenerationRoutine(duration, healthPerSecond));
    }

    private IEnumerator TemporaryPerkRegenerationRoutine(
        float duration,
        float healthPerSecond)
    {
        float endTime = Time.time + duration;

        while (Time.time < endTime &&
               Health > 0f &&
               Health < MaxHealth &&
               !DeathToggle)
        {
            Heal(healthPerSecond * Time.deltaTime);
            yield return null;
        }

        _temporaryPerkRegenRoutine = null;
    }

    // SIX PACK
    // Recalculate maximum health from the perk tier and the damage needed to survive extra hits.
    public void SetSixPackTier(int tier)
    {
        SetSixPackTier(
            tier,
            standardEnemyHitDamage,
            healthThresholdEpsilon,
            baseHealthRegenPerSecond,
            1.25f
        );
    }

    public void SetSixPackTier(
        int tier,
        float thresholdEpsilon,
        float regenPerSecond,
        float tierThreeRegenMultiplier)
    {
        SetSixPackTier(
            tier,
            standardEnemyHitDamage,
            thresholdEpsilon,
            regenPerSecond,
            tierThreeRegenMultiplier
        );
    }

    // Adjust health and regeneration using the supplied hit size and tier bonuses.
    public void SetSixPackTier(
        int tier,
        float hitDamage,
        float thresholdEpsilon,
        float regenPerSecond,
        float tierThreeRegenMultiplier)
    {
        standardEnemyHitDamage = Mathf.Max(0.01f, hitDamage);
        healthThresholdEpsilon = Mathf.Max(0.001f, thresholdEpsilon);
        baseHealthRegenPerSecond = Mathf.Max(0f, regenPerSecond);
        _configuredTierThreeRegenMultiplier = Mathf.Max(1f, tierThreeRegenMultiplier);

        InitializeHealthValues();
        if (!_healthInitialized)
            return;

        tier = Mathf.Clamp(tier, 0, 3);
        float previousMaxHealth = MaxHealth;
        _sixPackTier = tier;

        float newMaxHealth = _baseMaxHealth;
        if (tier >= 1)
            newMaxHealth = CalculateHealthForAdditionalHits(1);
        if (tier >= 2)
            newMaxHealth = CalculateHealthForAdditionalHits(2);

        MaxHealth = newMaxHealth;

        if (Health > 0f)
        {
            if (MaxHealth > previousMaxHealth)
            {
                float healthDifference = MaxHealth - previousMaxHealth;

                Health = Mathf.Min(MaxHealth, Health + healthDifference);
            }
            else
            {
                Health = Mathf.Min(Health, MaxHealth);
            }
        }

        _healthRegenMultiplier = tier >= 3 ? _configuredTierThreeRegenMultiplier : 1f;

        Debug.Log(
            "Six Pack Tier: " + tier +
            " | Max Health: " + MaxHealth +
            " | Regen Multiplier: " + _healthRegenMultiplier,
            this
        );
    }

    // Convert the extra hits allowed by the perk into health.
    private float CalculateHealthForAdditionalHits(int additionalHits)
    {
        float hitDamage = Mathf.Max(0.01f, standardEnemyHitDamage);
        int baseSurvivableHits = Mathf.Max(
            0,
            Mathf.CeilToInt(_baseMaxHealth / hitDamage) - 1
        );

        int targetSurvivableHits = baseSurvivableHits + additionalHits;
        return targetSurvivableHits * hitDamage + healthThresholdEpsilon;
    }

    // Pause recovery while Blood Reload is active and until the post-use delay has passed.
    private IEnumerator RegenHealth()
    {
        while (Health > 0f && Health < MaxHealth &&
               (_bloodReloadActive || Time.time < _healthRegenBlockedUntil))
        {
            yield return null;
        }

        while (Health > 0f && Health < MaxHealth)
        {
            if (_bloodReloadActive || Time.time < _healthRegenBlockedUntil)
            {
                yield return null;
                continue;
            }

            float regenRate = baseHealthRegenPerSecond * _healthRegenMultiplier;
            if (regenRate <= 0f)
                break;

            Health = Mathf.MoveTowards(
                Health,
                MaxHealth,
                regenRate * Time.deltaTime
            );

            yield return null;
        }

        WaitForHealthRegen = false;
        _regenHealth = null;
    }

    // DEATH AND WEAPON SHUTDOWN
    // End health spending and regeneration, then check for an automatic Bottom Shelf revive.
    private void Death()
    {
        ResetKillStreak();
        if (_bloodReloadActive)
            EndBloodReload();

        AmountOfDowns++;
        StopHealthRegeneration();

        PerkSystemManager manager = PerkSystemManager.Instance;

        if (manager != null &&
            HasBottomShelfAutomaticRespawnCallback &&
            manager.TryConsumeBottomShelfT3())
        {
            manager.RemovePerksOnDeath(this);
            SetPlayerDead(true);
            DisableCurrentGun();
            onBottomShelfAutomaticRespawn.Invoke();
            return;
        }

        if (manager != null)
            manager.RemovePerksOnDeath(this);

        if (_gameplayMenus != null && _gameplayMenus.ReviveQTE != null)
        {
            _gameplayMenus.ReviveQTE.SetActive(true);

            ReviveQTE reviveQTE =
                _gameplayMenus.ReviveQTE.GetComponent<ReviveQTE>();

            if (reviveQTE != null)
                reviveQTE.ResetMinigame();
        }

        DisableCurrentGun();
        SetPlayerDead(true);
    }

    private void SetPlayerDead(bool isDead)
    {
        if (GameManager.Instance != null)
            GameManager.Instance.PlayerDead = isDead;
    }

    // Prevent weapon use while the player is down.
    private void DisableCurrentGun()
    {
        if (_gameplayMenus == null ||
            _gameplayMenus.PlayerCurrentGun == null ||
            _gameplayMenus.PlayerCurrentGun.CurrentGun == null)
        {
            return;
        }

        _gameplayMenus.PlayerCurrentGun.CurrentGun.SetActive(false);
    }

    private void StopHealthRegeneration()
    {
        if (_regenHealth != null)
        {
            StopCoroutine(_regenHealth);
            _regenHealth = null;
        }

        WaitForHealthRegen = false;
    }
}