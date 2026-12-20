/// Manages perk purchases, active effects, cooldowns and the offers at each bar.
/// Start with TryPurchase for upgrades, ApplyOwnedPerkEffects for stats or RefreshAllOffers for shops.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class PerkSystemManager : MonoBehaviour
{
    public static PerkSystemManager Instance { get; private set; }

    [Header("Round Settings")]
    [Min(1)]
    [SerializeField] private int roundsBetweenOfferRefresh = 3;

    [Header("Perk Offer Variety")]
    [Tooltip("A perk's recent appearances are counted across this many offer refreshes. Perks shown less often are prioritised, helping every bar rotate fairly.")]
    [Min(1)][SerializeField] private int recentOfferHistoryCycles = 3;

    [Header("Perk Slot Settings")]
    [Min(1)]
    [SerializeField] private int maxPerkSlots = 6;

    [Header("Bar Directors")]
    [SerializeField] private BarDirector[] barDirectors;

    [Header("Equipped Perk HUD Slots")]
    [SerializeField] private PerkSlotUI[] equippedSlots = new PerkSlotUI[6];

    [Header("Perk Trigger Popup")]
    [Tooltip("HUD image popup used by perks with trigger effects. Leave empty to disable popups.")]
    [SerializeField] private PerkTriggerPopup triggerPopup;

    [Header("Tier Costs")]
    [Min(0)][SerializeField] private int tierOneCost = 2500;
    [Min(0)][SerializeField] private int tierTwoCost = 5000;
    [Min(0)][SerializeField] private int tierThreeCost = 7500;

    [Header("Six Pack Tuning")]
    [Min(0.001f)][SerializeField] private float sixPackHealthThresholdEpsilon = 0.01f;
    [Min(0f)][SerializeField] private float sixPackBaseRegenPerSecond = 10f;
    [Min(1f)][SerializeField] private float sixPackTierThreeRegenMultiplier = 1.25f;

    [Header("Bottom Shelf Tuning")]
    [Tooltip("Movement multiplier applied to the revive marker when it is inside the slowdown band. 0.5 = half speed.")]
    [Range(0.05f, 1f)][SerializeField] private float bottomShelfRevivePointSpeedMultiplier = 0.5f;
    [Tooltip("How far outside the safe zone (in UI local units/pixels) the revive marker starts slowing down.")]
    [Min(0f)][SerializeField] private float bottomShelfReviveSlowdownDistance = 100f;

    [Header("Fast Lane Tuning")]
    [Min(1f)][SerializeField] private float fastLaneMovementMultiplier = 1.07f;
    [Min(1f)][SerializeField] private float fastLaneSlideSpeedMultiplier = 1.15f;

    [Header("Draft Dodger Tuning")]
    [Min(0.1f)][SerializeField] private float draftDodgerTriggerRadius = 2f;
    [Range(0.05f, 1f)][SerializeField] private float draftDodgerEnemySpeedMultiplier = 0.5f;
    [Min(0f)][SerializeField] private float draftDodgerBaseSlowDuration = 2f;
    [Min(0f)][SerializeField] private float draftDodgerSharedCooldown = 8f;
    [Min(0f)][SerializeField] private float draftDodgerReloadBoostDuration = 4f;
    [Range(1f, 2f)][SerializeField] private float draftDodgerReloadBoostMultiplier = 1.15f;
    [SerializeField] private LayerMask draftDodgerEnemyLayers = ~0;

    [Header("Agile Eel Tuning")]
    [Min(1f)][SerializeField] private float agileEelTierOneReloadAndBuildMultiplier = 1.15f;
    [Min(1f)][SerializeField] private float agileEelTierTwoReloadAndBuildMultiplier = 1.30f;
    [Min(1f)][SerializeField] private float agileEelTierThreeSlotSpinMultiplier = 1.25f;

    [Header("Hair of the Dog Tuning")]
    [Min(1f)][SerializeField] private float hairOfTheDogFireRateMultiplier = 1.2f;
    [Range(0f, 1f)][SerializeField] private float hairOfTheDogAmmoRefundChance = 0.2f;
    [Min(1)][SerializeField] private int hairOfTheDogAmmoRefundAmount = 2;
    [Min(0f)][SerializeField] private float hairOfTheDogDoubleKillWindow = 3f;
    [Min(0f)][SerializeField] private float hairOfTheDogAmmoRefundCooldown = 10f;
    [Range(0f, 2f)][SerializeField] private float hairOfTheDogRepeatHitBonus = 0.2f;
    [Min(0f)][SerializeField] private float hairOfTheDogRepeatHitWindow = 1f;
    [Min(0f)][SerializeField] private float hairOfTheDogPerEnemyCooldown = 2f;

    [Header("Armed and Dangerous Tuning")]
    [Range(0f, 1f)][SerializeField] private float armedAndDangerousTierThreeBonusRefundChance = 0.20f;

    [Header("Tequila Sunrise Tuning")]
    [Range(0f, 1f)][SerializeField] private float tequilaSunriseIgnitionChance = 0.20f;
    [Min(0f)][SerializeField] private float tequilaSunriseDetonationDamage = 100f;
    [Min(0f)][SerializeField] private float tequilaSunriseSpreadRadius = 4f;
    [SerializeField] private LayerMask tequilaSunriseEnemyLayers = ~0;
    [Min(0f)][SerializeField] private float tequilaSunriseActivationCooldown = 8f;
    [Tooltip("Points awarded only when the enemy survives the detonation. Zero uses 10.")]
    [Min(0)][SerializeField] private int tequilaSunriseDamagePoints = 10;
    [Tooltip("Total kill reward for a lethal detonation. Zero uses 100.")]
    [Min(0)][SerializeField] private int tequilaSunriseKillPoints = 100;

    [Header("Mind Eraser Tuning")]
    [Range(0f, 1f)][SerializeField] private float mindEraserConfusionChance = 0.20f;
    [Min(0.1f)][SerializeField] private float mindEraserConfusionRadius = 6f;
    [Min(0.1f)][SerializeField] private float mindEraserConfusionDuration = 3f;
    [Min(0f)][SerializeField] private float mindEraserActivationCooldown = 12f;
    [SerializeField] private LayerMask mindEraserEnemyLayers = ~0;
    [Range(1f, 2f)][SerializeField] private float mindEraserConfusedMeleeDamageMultiplier = 1.20f;

    [Header("The Bouncer Tuning")]
    [Tooltip("Player health at or below this fraction of maximum health counts as critical health.")]
    [Range(0.05f, 0.75f)][SerializeField] private float bouncerCriticalHealthFraction = 0.30f;
    [Range(1f, 2f)][SerializeField] private float bouncerCriticalMeleeDamageMultiplier = 1.25f;
    [Min(0.1f)][SerializeField] private float bouncerTierTwoRegenDuration = 4f;
    [Min(0f)][SerializeField] private float bouncerTierTwoRegenPerSecond = 10f;
    [Min(0f)][SerializeField] private float bouncerTierTwoCooldown = 12f;
    [Range(0f, 1f)][SerializeField] private float bouncerTierThreeBurstHealFraction = 0.20f;
    [Min(0.1f)][SerializeField] private float bouncerTierThreeKnockbackRadius = 3.5f;
    [Min(0f)][SerializeField] private float bouncerTierThreeKnockbackForce = 7f;
    [Min(0.01f)][SerializeField] private float bouncerTierThreeKnockbackDuration = 0.25f;
    [Min(0f)][SerializeField] private float bouncerTierThreeCooldown = 20f;
    [Tooltip("Include enemy body colliders. An empty mask checks all layers for enemies.")]
    [SerializeField] private LayerMask bouncerEnemyLayers = ~0;

    [Header("Bloody Mary Tuning")]
    [Tooltip("Radius of Bloody Mary's pulse and blood field, in world units.")]
    [Min(0.1f)][SerializeField] private float bloodyMaryPulseRadius = 5f;
    [Tooltip("How long nearby enemies are unable to move or attack after the pulse. Tune to taste.")]
    [Min(0.05f)][SerializeField] private float bloodyMaryStaggerDuration = 0.9f;
    [Min(0f)][SerializeField] private float bloodyMaryActivationCooldown = 15f;
    [Tooltip("25% slow means enemies move at 75% of their normal speed.")]
    [Range(0.05f, 1f)][SerializeField] private float bloodyMaryFieldSpeedMultiplier = 0.75f;
    [Min(0.1f)][SerializeField] private float bloodyMaryFieldBaseDuration = 5f;
    [Min(0.1f)][SerializeField] private float bloodyMaryFieldMaximumDuration = 10f;
    [Tooltip("Include enemy body colliders. An empty mask checks all layers for enemies.")]
    [SerializeField] private LayerMask bloodyMaryEnemyLayers = ~0;

    [Header("The Mixer Tuning")]
    [Range(1f, 2f)][SerializeField] private float theMixerWeaponDamageMultiplier = 1.15f;
    [Min(0.1f)][SerializeField] private float theMixerTierOnePrimedDuration = 4f;
    [Min(0.1f)][SerializeField] private float theMixerTierThreePrimedDuration = 7f;
    [Min(0.1f)][SerializeField] private float theMixerSplashRadius = 3f;
    [Min(0f)][SerializeField] private float theMixerSplashDamage = 50f;
    [Min(0f)][SerializeField] private float theMixerPerEnemySplashCooldown = 3f;
    [SerializeField] private LayerMask theMixerEnemyLayers = ~0;

    private readonly HashSet<PerkEffectType> purchasedPerksThisShopCycle =
        new HashSet<PerkEffectType>();

    private readonly Dictionary<BarDirector, Queue<HashSet<PerkEffectType>>> recentOffersByBar =
        new Dictionary<BarDirector, Queue<HashSet<PerkEffectType>>>();

    private PlayerHP trackedPlayerHP;
    private PlayerMove trackedPlayerMove;

    private int lastObservedRound;
    private int bottomShelfProtectedRound = int.MinValue;
    private bool bottomShelfT3ConsumedThisRun;
    private float nextDraftDodgerActivationTime;
    private float draftDodgerReloadBoostEndTime;

    private float lastHairOfTheDogKillTime = -999f;
    private float nextHairOfTheDogAmmoRefundTime;
    private float nextTequilaSunriseActivationTime;
    private float nextMindEraserActivationTime;
    private float nextBouncerTierTwoActivationTime;
    private float nextBouncerTierThreeActivationTime;
    private float nextBloodyMaryActivationTime;
    private bool bloodyMaryFieldActive;
    private Vector3 bloodyMaryFieldCentre;
    private float bloodyMaryFieldStartedAt;
    private float bloodyMaryFieldExpiresAt;
    private readonly Dictionary<EnemyHealth, float> theMixerPrimedUntil =
        new Dictionary<EnemyHealth, float>();
    private readonly Dictionary<EnemyHealth, float> theMixerNextSplashTime =
        new Dictionary<EnemyHealth, float>();

    private struct TequilaSunriseMark
    {
        public UnityEngine.Object weaponOwner;
        public Points scoringPlayer;
    }

    private readonly Dictionary<EnemyHealth, TequilaSunriseMark> tequilaSunriseMarks =
        new Dictionary<EnemyHealth, TequilaSunriseMark>();
    private int lastAppliedTheMixerTier = -1;
    private int lastAppliedDraftDodgerTier = -1;
    private int lastAppliedHairOfTheDogTier = -1;
    private int lastAppliedMindEraserTier = -1;
    private int lastAppliedBouncerTier = -1;

    private const int OffersPerBar = 3;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("There is more than one PerkSystemManager in the scene.", this);
            enabled = false;
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError("PerkSystemManager requires a GameManager.", this);
            return;
        }

        InitializeBars();
        lastObservedRound = GameManager.Instance.Round;
        RefreshAllOffers();

        if (trackedPlayerHP == null)
            trackedPlayerHP = FindFirstObjectByType<PlayerHP>();
        if (trackedPlayerMove == null)
            trackedPlayerMove = FindFirstObjectByType<PlayerMove>();
        ApplyOwnedPerkEffects();
    }

    // Watch for a new shop cycle or a round reset before replacing bar offers.
    private void Update()
    {
        UpdateBloodyMaryField();

        if (GameManager.Instance == null)
            return;

        int currentRound = GameManager.Instance.Round;
        if (currentRound == lastObservedRound)
            return;

        if (currentRound < lastObservedRound)
        {
            ResetForNewRun();
            RefreshAllOffers();
        }
        else
        {
            int interval = Mathf.Max(1, roundsBetweenOfferRefresh);
            int previousCycle = lastObservedRound / interval;
            int currentCycle = currentRound / interval;

            if (currentCycle > previousCycle)
                RefreshAllOffers();
        }

        lastObservedRound = currentRound;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // BAR SETUP
    // Connect each bar and its stations to this manager before issuing offers.
    private void InitializeBars()
    {
        if (barDirectors == null)
            return;

        foreach (BarDirector bar in barDirectors)
        {
            if (bar == null)
                continue;

            bar.Initialize(this);

            if (bar.Definition != null &&
                (bar.Definition.Perks == null || bar.Definition.Perks.Length < 6))
            {
                Debug.LogWarning(bar.Definition.BarName + " should contain six assigned perks.", bar);
            }
        }
    }

    // PRICES AND COOLDOWNS
    // Keep the original fixed prices available for older callers.
    public static int GetTierCost(int tier)
    {
        switch (tier)
        {
            case 1: return 2500;
            case 2: return 5000;
            case 3: return 7500;
            default: return 0;
        }
    }

    // Read the Inspector price used for live purchases and prompts.
    public int GetConfiguredTierCost(int tier)
    {
        switch (tier)
        {
            case 1: return tierOneCost;
            case 2: return tierTwoCost;
            case 3: return tierThreeCost;
            default: return 0;
        }
    }

    // Select the display duration for the effect that just triggered.
    public float GetPerkCooldownDuration(PerkEffectType effectType, float fallbackDuration)
    {
        switch (effectType)
        {
            case PerkEffectType.DraftDodger:
                return draftDodgerSharedCooldown;
            case PerkEffectType.HairOfTheDog:
                return hairOfTheDogAmmoRefundCooldown;
            case PerkEffectType.TequilaSunrise:
                return tequilaSunriseActivationCooldown;
            case PerkEffectType.MindEraser:
                return mindEraserActivationCooldown;
            case PerkEffectType.TheBouncer:
                return GetOwnedTier(PerkEffectType.TheBouncer) >= 3
                    ? bouncerTierThreeCooldown
                    : bouncerTierTwoCooldown;
            case PerkEffectType.BloodyMary:
                return bloodyMaryActivationCooldown;
            default:
                return Mathf.Max(0f, fallbackDuration);
        }
    }

    public void ShowPerkTriggerPopup(PerkEffectType effectType)
    {
        if (triggerPopup == null)
            return;

        PerkSlotUI slot = FindSlotForEffect(effectType);
        if (slot == null || slot.CurrentPerk == null)
            return;

        Sprite sprite = slot.CurrentPerk.TriggerPopupSprite;
        if (sprite == null)
            sprite = slot.CurrentPerk.GetTierSprite(slot.CurrentTier);

        if (sprite != null)
            triggerPopup.Show(sprite);
    }

    // Match perks by effect so duplicate assets share the same upgrade tier.
    public int GetOwnedTier(PerkDefinition perk)
    {
        return perk == null ? 0 : GetOwnedTier(perk.EffectType);
    }

    public int GetOwnedTier(PerkEffectType effectType)
    {
        if (effectType == PerkEffectType.None || equippedSlots == null)
            return 0;

        int highestTier = 0;
        int slotCount = GetUsableSlotCount();

        for (int i = 0; i < slotCount; i++)
        {
            PerkSlotUI slot = equippedSlots[i];
            if (slot == null || slot.IsEmpty || slot.CurrentPerk == null)
                continue;

            if (slot.CurrentPerk.EffectType == effectType)
                highestTier = Mathf.Max(highestTier, slot.CurrentTier);
        }

        return highestTier;
    }

    public bool CanShootDuringGrenade => GetOwnedTier(PerkEffectType.ArmedAndDangerous) >= 1;

    // ARMED AND DANGEROUS
    // Expose the shoot-while-holding-a-grenade check to older weapon code.
    public bool HasArmedAndDangerousTierOne() => CanShootDuringGrenade;

    // Give each thrown grenade one chance to refund a charge on its first kill.
    public void ProcessArmedAndDangerousGrenadeKill(GrenadeInventory inventory, int tier)
    {
        if (inventory == null || tier < 2 || inventory.IsFull)
            return;

        inventory.RefundCharge();
        ShowPerkTriggerPopup(PerkEffectType.ArmedAndDangerous);

        //  2 && tequilaSunriseSpreadRadius=Collect spread targets first so new burns wait until the next
        // reload.
        if (tier >= 3 && Random.value < armedAndDangerousTierThreeBonusRefundChance && !inventory.IsFull)
            inventory.RefundCharge();
    }

    // TEQUILA SUNRISE
    // Remember which weapon started the burn so swapping guns cannot transfer the detonation.
    public void TryIgniteWithTequilaSunrise(
        EnemyHealth enemy,
        UnityEngine.Object weaponOwner,
        Points scoringPlayer)
    {
        if (enemy == null || enemy.Health <= 0f || weaponOwner == null ||
            GetOwnedTier(PerkEffectType.TequilaSunrise) < 1)
            return;

        if (enemy.IsBurning || Random.value >= tequilaSunriseIgnitionChance)
            return;

        // Resolve the shooter at impact, even if a physical projectile lands after a weapon swap.
        Points shooter = ResolveTequilaScoringPlayer(weaponOwner, scoringPlayer);
        if (shooter == null)
        {
            Debug.LogWarning("Tequila Sunrise needs a Points component on the firing player.", this);
            return;
        }

        enemy.SetBurning(true);
        tequilaSunriseMarks[enemy] = new TequilaSunriseMark
        {
            weaponOwner = weaponOwner,
            scoringPlayer = shooter
        };
        ShowPerkTriggerPopup(PerkEffectType.TequilaSunrise);
    }

    public void TryIgniteWithTequilaSunrise(EnemyHealth enemy)
    {
        UnityEngine.Object weaponOwner = ResolveCurrentlyEquippedWeapon();
        TryIgniteWithTequilaSunrise(
            enemy,
            weaponOwner,
            null);
    }

    // Only detonate burns started by the weapon being reloaded.
    public void TryDetonateTequilaSunriseBurningEnemies(
        UnityEngine.Object reloadingWeapon,
        Points scoringPlayer)
    {
        int tier = GetOwnedTier(PerkEffectType.TequilaSunrise);
        if (tier < 1 || reloadingWeapon == null ||
            Time.time < nextTequilaSunriseActivationTime)
            return;

        // Ignore delayed reload events from a holstered weapon before touching the cooldown.
        Component weapon = reloadingWeapon as Component;
        if (weapon == null || !weapon.gameObject.activeInHierarchy)
            return;

        PlayerCurrentGun loadout = weapon.GetComponentInParent<PlayerCurrentGun>();
        if (loadout != null && loadout.CurrentGun != weapon.gameObject)
            return;

        Points owner = ResolveTequilaScoringPlayer(weapon, scoringPlayer);
        if (owner == null)
            return;

        List<EnemyHealth> burningTargets = new List<EnemyHealth>();
        List<EnemyHealth> staleMarks = new List<EnemyHealth>();

        foreach (KeyValuePair<EnemyHealth, TequilaSunriseMark> pair in tequilaSunriseMarks)
        {
            EnemyHealth enemy = pair.Key;
            if (enemy == null || enemy.Health <= 0f || !enemy.IsBurning)
            {
                staleMarks.Add(enemy);
                continue;
            }

            if (pair.Value.weaponOwner == null || pair.Value.scoringPlayer == null)
            {
                enemy.SetBurning(false);
                staleMarks.Add(enemy);
                continue;
            }

            if (pair.Value.weaponOwner == reloadingWeapon && pair.Value.scoringPlayer == owner)
                burningTargets.Add(enemy);
        }

        for (int i = 0; i < staleMarks.Count; i++)
            tequilaSunriseMarks.Remove(staleMarks[i]);

        if (burningTargets.Count == 0)
            return;

        nextTequilaSunriseActivationTime = Time.time + tequilaSunriseActivationCooldown;
        StartPerkCooldown(PerkEffectType.TequilaSunrise);
        ShowPerkTriggerPopup(PerkEffectType.TequilaSunrise);

        HashSet<EnemyHealth> alreadyBurning = new HashSet<EnemyHealth>(burningTargets);
        HashSet<EnemyHealth> newlyIgnited = new HashSet<EnemyHealth>();
        if (tier >= 2 && tequilaSunriseSpreadRadius > 0f)
        {
            for (int i = 0; i < burningTargets.Count; i++)
            {
                EnemyHealth source = burningTargets[i];
                if (source == null)
                    continue;

                Collider[] nearby = Physics.OverlapSphere(
                    source.transform.position,
                    tequilaSunriseSpreadRadius,
                    tequilaSunriseEnemyLayers,
                    QueryTriggerInteraction.Collide);

                for (int j = 0; j < nearby.Length; j++)
                {
                    if (nearby[j] == null)
                        continue;

                    EnemyHealth neighbour = ResolveHitHealth(nearby[j]);
                    if (neighbour == null || neighbour == source || neighbour.Health <= 0f ||
                        neighbour.IsBurning || alreadyBurning.Contains(neighbour) ||
                        !newlyIgnited.Add(neighbour))
                        continue;
                }
            }
        }

        for (int i = 0; i < burningTargets.Count; i++)
        {
            EnemyHealth enemy = burningTargets[i];
            if (enemy == null || enemy.Health <= 0f)
                continue;

            if (!tequilaSunriseMarks.TryGetValue(enemy, out TequilaSunriseMark mark))
                continue;

            enemy.SetBurning(false);
            tequilaSunriseMarks.Remove(enemy);

            float damage = tequilaSunriseDetonationDamage * (tier >= 3 ? 1.25f : 1f);
            enemy.TakeDamageWithScoring(
                damage,
                1f,
                mark.scoringPlayer,
                null,
                tequilaSunriseDamagePoints > 0 ? tequilaSunriseDamagePoints : 10,
                0,
                tequilaSunriseKillPoints > 0 ? tequilaSunriseKillPoints : 100,
                true);
        }

        if (tier >= 2)
        {
            foreach (EnemyHealth enemy in newlyIgnited)
            {
                if (enemy == null || enemy.Health <= 0f || enemy.IsBurning)
                    continue;

                enemy.SetBurning(true);
                tequilaSunriseMarks[enemy] = new TequilaSunriseMark
                {
                    weaponOwner = reloadingWeapon,
                    scoringPlayer = owner
                };
            }
        }
    }

    public void TryDetonateTequilaSunriseBurningEnemies(Points scoringPlayer)
    {
        TryDetonateTequilaSunriseBurningEnemies(
            ResolveCurrentlyEquippedWeapon(),
            scoringPlayer);
    }

    // Resolve credit from the firing player only. A scene search could pay a different player.
    private static Points ResolveTequilaScoringPlayer(UnityEngine.Object source, Points supplied)
    {
        Component weapon = source as Component;
        if (weapon == null)
            return supplied;

        Points scorer = weapon.GetComponentInParent<Points>();
        if (scorer != null)
            return scorer;

        PlayerCurrentGun loadout = weapon.GetComponentInParent<PlayerCurrentGun>();
        if (loadout != null)
        {
            scorer = loadout.GetComponentInChildren<Points>(true);
            if (scorer != null)
                return scorer;
        }

        return supplied;
    }

    private UnityEngine.Object ResolveCurrentlyEquippedWeapon()
    {
        PlayerCurrentGun playerGun = trackedPlayerHP != null
            ? trackedPlayerHP.GetComponentInParent<PlayerCurrentGun>()
            : FindFirstObjectByType<PlayerCurrentGun>();

        if (playerGun == null || playerGun.CurrentGun == null)
            return null;

        RaycastGun raycastGun = playerGun.CurrentGun.GetComponent<RaycastGun>();
        if (raycastGun != null)
            return raycastGun;

        Gun projectileGun = playerGun.CurrentGun.GetComponent<Gun>();
        return projectileGun;
    }

    // Show the exact location and extent of a live field when this manager is selected.
    private void OnDrawGizmosSelected()
    {
        if (!bloodyMaryFieldActive)
            return;

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(bloodyMaryFieldCentre, bloodyMaryPulseRadius);
    }

    // NEARBY ENEMIES
    // A body collider can reference a health component on another branch of the prefab.
    private static EnemyHealth ResolveHitHealth(Collider hit)
    {
        EnemyTakeDamage part = hit.GetComponentInParent<EnemyTakeDamage>();
        if (part != null && part.EnemyHealth != null)
            return part.EnemyHealth;

        EnemyHealth health = hit.GetComponentInParent<EnemyHealth>();
        if (health != null)
            return health;

        EnemyAI ai = hit.GetComponentInParent<EnemyAI>();
        return ai != null ? ai.CombatHealth : null;
    }

    private Collider[] nearbyHits = new Collider[64];
    private readonly HashSet<EnemyAI> nearbyEnemies = new HashSet<EnemyAI>();
    private float nextFieldScan;

    // Reuse the query buffer across field updates. Expand it if the horde fills every slot.
    private void CollectNearbyEnemies(Vector3 centre, float radius, LayerMask layers)
    {
        nearbyEnemies.Clear();
        int count;
        do
        {
            count = Physics.OverlapSphereNonAlloc(centre, radius, nearbyHits,
                layers.value == 0 ? Physics.AllLayers : layers.value, QueryTriggerInteraction.Collide);
            if (count < nearbyHits.Length)
                break;
            System.Array.Resize(ref nearbyHits, nearbyHits.Length * 2);
        } while (true);

        for (int i = 0; i < count; i++)
        {
            Collider hit = nearbyHits[i];
            nearbyHits[i] = null;
            if (hit == null)
                continue;

            EnemyHealth health = ResolveHitHealth(hit);
            if (health == null || health.Health <= 0f)
                continue;

            EnemyAI ai = health.GetComponentInParent<EnemyAI>();
            if (ai == null) ai = hit.GetComponentInParent<EnemyAI>();
            if (ai == null) ai = health.GetComponentInChildren<EnemyAI>();
            if (ai != null && ai.isActiveAndEnabled)
                nearbyEnemies.Add(ai);
        }
    }

    // BLOODY MARY
    // Check the cooldown after a completed Blood Reload before affecting nearby enemies.
    public void TryActivateBloodyMaryPulse(Vector3 pulseCentre)
    {
        int tier = GetOwnedTier(PerkEffectType.BloodyMary);
        if (tier < 1 || Time.time < nextBloodyMaryActivationTime)
            return;

        nextBloodyMaryActivationTime = Time.time + bloodyMaryActivationCooldown;

        CollectNearbyEnemies(pulseCentre, bloodyMaryPulseRadius, bloodyMaryEnemyLayers);
        foreach (EnemyAI enemy in nearbyEnemies)
            enemy.ApplyStagger(bloodyMaryStaggerDuration);

        if (tier >= 2)
        {
            nextFieldScan = 0f;
            bloodyMaryFieldActive = true;
            bloodyMaryFieldCentre = pulseCentre;
            bloodyMaryFieldStartedAt = Time.time;
            bloodyMaryFieldExpiresAt = Time.time + Mathf.Min(
                bloodyMaryFieldBaseDuration,
                bloodyMaryFieldMaximumDuration);
        }

        StartPerkCooldown(PerkEffectType.BloodyMary);
        ShowPerkTriggerPopup(PerkEffectType.BloodyMary);
    }

    // Update which enemies are affected while the field is active.
    private void UpdateBloodyMaryField()
    {
        if (!bloodyMaryFieldActive)
            return;

        if (GetOwnedTier(PerkEffectType.BloodyMary) < 2 || Time.time >= bloodyMaryFieldExpiresAt)
        {
            EndBloodyMaryField();
            return;
        }

        if (Time.time < nextFieldScan)
            return;

        // Refresh ten times a second and let the slow expire shortly after an enemy leaves.
        nextFieldScan = Time.time + 0.1f;
        CollectNearbyEnemies(bloodyMaryFieldCentre, bloodyMaryPulseRadius, bloodyMaryEnemyLayers);
        foreach (EnemyAI enemy in nearbyEnemies)
        {
            NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
            if (agent == null)
                continue;

            PerkEnemySlowReceiver receiver = agent.GetComponent<PerkEnemySlowReceiver>();
            if (receiver == null)
                receiver = agent.gameObject.AddComponent<PerkEnemySlowReceiver>();

            receiver.ApplySlow(Mathf.Max(0.2f, Time.deltaTime * 2.5f),
                bloodyMaryFieldSpeedMultiplier, PerkEffectType.BloodyMary);
        }
    }

    // Clear the field's slow when its duration ends or the required tier is lost.
    private void EndBloodyMaryField()
    {
        if (!bloodyMaryFieldActive)
            return;

        bloodyMaryFieldActive = false;
        ClearSlowForEffect(PerkEffectType.BloodyMary);
    }

    // Remove this effect without clearing slows from other perks.
    private void ClearSlowForEffect(PerkEffectType effectType)
    {
        PerkEnemySlowReceiver[] receivers = FindObjectsByType<PerkEnemySlowReceiver>(FindObjectsSortMode.None);
        for (int i = 0; i < receivers.Length; i++)
        {
            if (receivers[i] != null)
                receivers[i].ClearSlow(effectType);
        }
    }

    // Update effects that depend on an enemy dying.
    public void NotifyEnemyDeathForBloodyMaryAndMixer(EnemyHealth enemy, Vector3 deathPosition)
    {
        if (bloodyMaryFieldActive &&
            GetOwnedTier(PerkEffectType.BloodyMary) >= 3 &&
            Time.time < bloodyMaryFieldExpiresAt &&
            Vector3.Distance(deathPosition, bloodyMaryFieldCentre) <= bloodyMaryPulseRadius)
        {
            float maximumEndTime = bloodyMaryFieldStartedAt + bloodyMaryFieldMaximumDuration;
            bloodyMaryFieldExpiresAt = Mathf.Min(
                bloodyMaryFieldExpiresAt + 1f,
                maximumEndTime);
            ShowPerkTriggerPopup(PerkEffectType.BloodyMary);
        }

        if (enemy != null)
        {
            theMixerPrimedUntil.Remove(enemy);
            theMixerNextSplashTime.Remove(enemy);
            tequilaSunriseMarks.Remove(enemy);
        }
    }

    // THE MIXER
    // Prime enemies that survived equipment damage for a follow-up hit.
    public void NotifyTheMixerEquipmentDamage(EnemyHealth enemy)
    {
        int tier = GetOwnedTier(PerkEffectType.TheMixer);
        if (tier < 1 || enemy == null || enemy.Health <= 0f)
            return;

        PrimeEnemyForTheMixer(enemy, GetTheMixerPrimedDuration(tier));
        ShowPerkTriggerPopup(PerkEffectType.TheMixer);
    }

    // Check whether the target is still primed before granting bonus weapon damage.
    public float GetTheMixerWeaponDamageMultiplier(EnemyHealth enemy)
    {
        if (enemy == null || GetOwnedTier(PerkEffectType.TheMixer) < 1)
            return 1f;

        return IsPrimedForTheMixer(enemy) ? theMixerWeaponDamageMultiplier : 1f;
    }

    // Check whether the follow-up hit came from a different source.
    public void NotifyTheMixerDifferentDamageSourceHit(
        EnemyHealth primedTarget,
        Vector3 targetPosition,
        Points scoringPlayer)
    {
        if (primedTarget == null || GetOwnedTier(PerkEffectType.TheMixer) < 2 ||
            !IsPrimedForTheMixer(primedTarget))
            return;

        if (theMixerNextSplashTime.TryGetValue(primedTarget, out float nextTime) && Time.time < nextTime)
            return;

        theMixerNextSplashTime[primedTarget] = Time.time + theMixerPerEnemySplashCooldown;
        ApplyTheMixerSplash(targetPosition, primedTarget, scoringPlayer);
        ShowPerkTriggerPopup(PerkEffectType.TheMixer);
    }

    private bool IsPrimedForTheMixer(EnemyHealth enemy)
    {
        if (enemy == null || !theMixerPrimedUntil.TryGetValue(enemy, out float expiresAt))
            return false;

        if (Time.time >= expiresAt)
        {
            theMixerPrimedUntil.Remove(enemy);
            return false;
        }

        return true;
    }

    private float GetTheMixerPrimedDuration(int tier)
    {
        return tier >= 3
            ? theMixerTierThreePrimedDuration
            : theMixerTierOnePrimedDuration;
    }

    // Start the time window for a follow-up hit.
    private void PrimeEnemyForTheMixer(EnemyHealth enemy, float duration)
    {
        if (enemy == null || enemy.Health <= 0f || duration <= 0f)
            return;

        theMixerPrimedUntil[enemy] = Time.time + duration;
    }

    // Apply splash damage around the target.
    private void ApplyTheMixerSplash(Vector3 centre, EnemyHealth sourceEnemy, Points scoringPlayer)
    {
        if (theMixerSplashRadius <= 0f || theMixerSplashDamage <= 0f)
            return;

        Collider[] nearby = Physics.OverlapSphere(
            centre,
            theMixerSplashRadius,
            theMixerEnemyLayers,
            QueryTriggerInteraction.Collide);

        HashSet<EnemyHealth> affected = new HashSet<EnemyHealth>();
        GameManager gameManager = GameManager.Instance;
        int splashKillPoints = gameManager != null ? gameManager.GetStandardKillPoints() : 60;
        int tier = GetOwnedTier(PerkEffectType.TheMixer);

        for (int i = 0; i < nearby.Length; i++)
        {
            if (nearby[i] == null)
                continue;

            EnemyHealth enemy = nearby[i].GetComponentInParent<EnemyHealth>();
            if (enemy == null || enemy == sourceEnemy || enemy.Health <= 0f || !affected.Add(enemy))
                continue;

            enemy.TakeDamageWithScoring(
                theMixerSplashDamage,
                1f,
                scoringPlayer,
                null,
                gameManager != null ? gameManager.GetDamageHitPoints() : 10,
                0,
                splashKillPoints,
                true);

            if (tier >= 3 && enemy.Health > 0f)
                PrimeEnemyForTheMixer(enemy, theMixerTierThreePrimedDuration);
        }
    }

    // MIND ERASER
    // Check whether this kill can trigger or spread confusion to nearby enemies.
    public void NotifyMindEraserEnemyKilled(
        EnemyHealth killedEnemy,
        bool killedEnemyWasConfused,
        bool wasPlayerCreditedKill,
        Vector3 deathPosition)
    {
        if (killedEnemy == null)
            return;

        int tier = GetOwnedTier(PerkEffectType.MindEraser);
        if (tier <= 0 || Time.time < nextMindEraserActivationTime)
            return;

        bool spreadFromConfusedKill = tier >= 3 && killedEnemyWasConfused;
        if (!spreadFromConfusedKill)
        {
            if (!wasPlayerCreditedKill || Random.value >= mindEraserConfusionChance)
                return;
        }

        ConfuseNearbyEnemies(deathPosition);
        nextMindEraserActivationTime = Time.time + mindEraserActivationCooldown;
        StartPerkCooldown(PerkEffectType.MindEraser);
        ShowPerkTriggerPopup(PerkEffectType.MindEraser);
    }

    // Find nearby enemies that can turn on each other.
    private void ConfuseNearbyEnemies(Vector3 centre)
    {
        if (mindEraserConfusionRadius <= 0f)
            return;

        Collider[] nearby = Physics.OverlapSphere(
            centre,
            mindEraserConfusionRadius,
            mindEraserEnemyLayers,
            QueryTriggerInteraction.Collide);

        HashSet<EnemyAI> affectedEnemies = new HashSet<EnemyAI>();
        for (int i = 0; i < nearby.Length; i++)
        {
            if (nearby[i] == null)
                continue;

            EnemyAI enemyAI = nearby[i].GetComponentInParent<EnemyAI>();
            EnemyHealth enemyHealth = nearby[i].GetComponentInParent<EnemyHealth>();
            if (enemyAI == null || enemyHealth == null || enemyHealth.Health <= 0f)
                continue;

            if (affectedEnemies.Add(enemyAI))
                enemyAI.ApplyMindEraserConfusion(mindEraserConfusionDuration);
        }
    }

    public bool IsPlayerAtCriticalHealth(PlayerHP playerHealth)
    {
        return playerHealth != null &&
               playerHealth.Health > 0f &&
               playerHealth.MaxHealth > 0f &&
               playerHealth.Health <= playerHealth.MaxHealth * bouncerCriticalHealthFraction;
    }

    // BOUNCER
    // Return the melee bonus for the player's current Bouncer tier.
    public float GetMeleeDamageMultiplier(EnemyHealth target, PlayerHP playerHealth)
    {
        float multiplier = 1f;

        if (GetOwnedTier(PerkEffectType.MindEraser) >= 2 && target != null)
        {
            EnemyAI targetAI = target.GetComponent<EnemyAI>();
            if (targetAI != null && targetAI.IsConfused)
                multiplier *= mindEraserConfusedMeleeDamageMultiplier;
        }

        if (GetOwnedTier(PerkEffectType.TheBouncer) >= 3 &&
            IsPlayerAtCriticalHealth(playerHealth))
        {
            multiplier *= bouncerCriticalMeleeDamageMultiplier;
        }

        return multiplier;
    }

    // Check the equipped tier before applying effects that require a melee kill.
    public void NotifyBouncerMeleeKill(PlayerHP playerHealth, Vector3 playerPosition)
    {
        int tier = GetOwnedTier(PerkEffectType.TheBouncer);
        if (tier < 2 || playerHealth == null || playerHealth.Health <= 0f)
            return;

        // The regeneration coroutine heals immediately. Capture eligibility before that first tick.
        bool criticalAtKill = IsPlayerAtCriticalHealth(playerHealth);
        bool tierTwoTriggered = false;
        if (Time.time >= nextBouncerTierTwoActivationTime)
        {
            nextBouncerTierTwoActivationTime = Time.time + bouncerTierTwoCooldown;
            playerHealth.StartTemporaryPerkRegeneration(
                bouncerTierTwoRegenDuration,
                bouncerTierTwoRegenPerSecond);
            tierTwoTriggered = true;
        }

        bool tierThreeTriggered = false;
        if (tier >= 3 &&
            criticalAtKill &&
            Time.time >= nextBouncerTierThreeActivationTime)
        {
            nextBouncerTierThreeActivationTime = Time.time + bouncerTierThreeCooldown;
            float burstHeal = playerHealth.MaxHealth * bouncerTierThreeBurstHealFraction;
            playerHealth.Heal(burstHeal);
            KnockBackNearbyEnemies(playerPosition);
            tierThreeTriggered = true;
        }

        if (tierThreeTriggered)
        {
            StartPerkCooldown(PerkEffectType.TheBouncer);
            ShowPerkTriggerPopup(PerkEffectType.TheBouncer);
        }
        else if (tierTwoTriggered)
        {
            StartPerkCooldown(PerkEffectType.TheBouncer);
            ShowPerkTriggerPopup(PerkEffectType.TheBouncer);
        }
    }

    // Push nearby enemies away from the impact.
    private void KnockBackNearbyEnemies(Vector3 centre)
    {
        CollectNearbyEnemies(centre, bouncerTierThreeKnockbackRadius, bouncerEnemyLayers);
        foreach (EnemyAI enemy in nearbyEnemies)
        {
            enemy.ApplyKnockback(centre, bouncerTierThreeKnockbackForce,
                bouncerTierThreeKnockbackDuration);
        }
    }

    // PERK SLOTS
    // Find the existing slot for an upgrade so the same effect cannot occupy two slots.
    private PerkSlotUI FindSlotForEffect(PerkEffectType effectType)
    {
        if (effectType == PerkEffectType.None || equippedSlots == null)
            return null;

        PerkSlotUI bestSlot = null;
        int slotCount = GetUsableSlotCount();

        for (int i = 0; i < slotCount; i++)
        {
            PerkSlotUI slot = equippedSlots[i];
            if (slot == null || slot.IsEmpty || slot.CurrentPerk == null ||
                slot.CurrentPerk.EffectType != effectType)
            {
                continue;
            }

            if (bestSlot == null || slot.CurrentTier > bestSlot.CurrentTier)
                bestSlot = slot;
        }

        return bestSlot;
    }

    private PerkSlotUI FindEmptySlot()
    {
        if (equippedSlots == null)
            return null;

        int slotCount = GetUsableSlotCount();
        for (int i = 0; i < slotCount; i++)
        {
            PerkSlotUI slot = equippedSlots[i];
            if (slot != null && slot.IsEmpty)
                return slot;
        }

        return null;
    }

    private int GetUsableSlotCount()
    {
        if (equippedSlots == null)
            return 0;

        return Mathf.Min(maxPerkSlots, equippedSlots.Length);
    }

    public bool HasFreePerkSlot()
    {
        return FindEmptySlot() != null;
    }

    public bool HasPerkEffect(PerkEffectType effectType)
    {
        return GetOwnedTier(effectType) > 0;
    }

    // Start the timer on the slot showing this effect.
    public void StartPerkCooldown(PerkEffectType effectType)
    {
        PerkSlotUI slot = FindSlotForEffect(effectType);

        if (slot == null || slot.CurrentPerk == null)
            return;

        float duration = GetPerkCooldownDuration(
            effectType,
            slot.CurrentPerk.CooldownDuration
        );

        PerkCooldown cooldown = slot.GetComponent<PerkCooldown>();

        if (cooldown == null)
        {
            cooldown = slot.GetComponentInChildren<PerkCooldown>(true);
        }

        if (cooldown != null)
        {
            cooldown.ActivatePerk(duration);
        }
        else
        {
            slot.ActivatePerk();
        }
    }

    // PURCHASE RULES
    // Check purchases by effect across all bars until the next refresh.
    public bool HasPurchasedThisShopCycle(PerkDefinition perk)
    {
        return perk != null && purchasedPerksThisShopCycle.Contains(perk.EffectType);
    }

    // Check funds, tier and required components. Only a first purchase needs an empty slot.
    public bool CanPurchase(PerkDefinition perk, NewPlayerInteraction playerInteraction)
    {
        if (perk == null || playerInteraction == null)
            return false;

        Points playerPoints = playerInteraction.GetComponent<Points>();
        if (playerPoints == null || HasPurchasedThisShopCycle(perk))
            return false;

        int currentTier = GetOwnedTier(perk);
        if (currentTier >= 3)
            return false;

        if (perk.EffectType == PerkEffectType.None ||
            perk.EffectType == PerkEffectType.LegacyUnused)
            return false;

        int nextTier = currentTier + 1;
        if (playerPoints.Money < GetConfiguredTierCost(nextTier))
            return false;

        if (currentTier == 0 && FindEmptySlot() == null)
            return false;

        if (perk.EffectType == PerkEffectType.SixPack &&
            playerInteraction.GetComponent<PlayerHP>() == null)
            return false;

        if (perk.EffectType == PerkEffectType.FastLane &&
            playerInteraction.GetComponent<PlayerMove>() == null)
            return false;

        return true;
    }

    // Charge the buyer, update the slot and player stats, then clear the sold offer and refresh the
    // bars.
    public bool TryPurchase(
        PerkDefinition perk,
        NewPlayerInteraction playerInteraction,
        PerkInteraction sourceStation)
    {
        if (!CanPurchase(perk, playerInteraction))
            return false;

        Points playerPoints = playerInteraction.GetComponent<Points>();
        if (playerPoints == null)
            return false;

        trackedPlayerHP = playerInteraction.GetComponent<PlayerHP>();
        trackedPlayerMove = playerInteraction.GetComponent<PlayerMove>();

        int nextTier = GetOwnedTier(perk.EffectType) + 1;
        int cost = GetConfiguredTierCost(nextTier);

        PerkSlotUI targetSlot = FindSlotForEffect(perk.EffectType);
        if (targetSlot == null)
            targetSlot = FindEmptySlot();

        if (targetSlot == null)
            return false;

        playerPoints.RemovePoints(cost);
        targetSlot.SetPerk(perk, nextTier);
        purchasedPerksThisShopCycle.Add(perk.EffectType);

        ApplyOwnedPerkEffects();

        if (sourceStation != null)
        {
            foreach (BarDirector bar in barDirectors)
            {
                if (bar != null)
                    bar.NotifyOfferPurchased(sourceStation);
            }
        }

        RefreshAllOfferVisuals();
        Debug.Log("Purchased " + perk.PerkName + " - Tier " + nextTier, this);
        return true;
    }

    // MOVEMENT BONUSES
    // Read the current Fast Lane bonus when PlayerMove calculates speed.
    public float GetMovementSpeedMultiplier()
    {
        return GetOwnedTier(PerkEffectType.FastLane) >= 1 ? fastLaneMovementMultiplier : 1f;
    }

    public bool HasInfiniteSprint()
    {
        return GetOwnedTier(PerkEffectType.FastLane) >= 1;
    }

    public float GetSprintDurationMultiplier()
    {
        return 1f;
    }

    public float GetSlideSpeedMultiplier()
    {
        return GetOwnedTier(PerkEffectType.FastLane) >= 2 ? fastLaneSlideSpeedMultiplier : 1f;
    }

    public bool IsFallDamageImmune()
    {
        return GetOwnedTier(PerkEffectType.FastLane) >= 3;
    }

    // WEAPON AND INTERACTION SPEED
    // Return the firing speed factor used when the weapon schedules its next shot.
    public float GetFireRateMultiplier()
    {
        return GetOwnedTier(PerkEffectType.HairOfTheDog) >= 1
            ? hairOfTheDogFireRateMultiplier
            : 1f;
    }

    public float GetReloadSpeedMultiplier()
    {
        int agileTier = GetOwnedTier(PerkEffectType.AgileEel);
        float multiplier = agileTier >= 2
            ? agileEelTierTwoReloadAndBuildMultiplier
            : agileTier >= 1 ? agileEelTierOneReloadAndBuildMultiplier : 1f;

        if (Time.time < draftDodgerReloadBoostEndTime)
            multiplier += draftDodgerReloadBoostMultiplier - 1f;

        return multiplier;
    }

    public float GetBarrierBuildSpeedMultiplier()
    {
        int tier = GetOwnedTier(PerkEffectType.AgileEel);
        return tier >= 2
            ? agileEelTierTwoReloadAndBuildMultiplier
            : tier >= 1 ? agileEelTierOneReloadAndBuildMultiplier : 1f;
    }

    // Convert the build speed bonus into the wait between repair steps.
    public float ModifyBarrierBuildDuration(float baseDuration)
    {
        return Mathf.Max(0f, baseDuration) / GetBarrierBuildSpeedMultiplier();
    }

    public float GetSlotMachineSpinSpeedMultiplier()
    {
        return GetOwnedTier(PerkEffectType.AgileEel) >= 3
            ? agileEelTierThreeSlotSpinMultiplier
            : 1f;
    }

    public float ModifySlotMachineSpinDuration(float baseDuration)
    {
        return Mathf.Max(0f, baseDuration) / GetSlotMachineSpinSpeedMultiplier();
    }

    // REVIVE BONUSES
    // Control how quickly the marker crosses the revive bar.
    public float GetBottomShelfRevivePointSpeedMultiplier(float distanceOutsideSafeZone)
    {
        if (GetOwnedTier(PerkEffectType.BottomShelf) < 1)
            return 1f;

        if (bottomShelfReviveSlowdownDistance <= 0f)
            return distanceOutsideSafeZone <= 0f
                ? bottomShelfRevivePointSpeedMultiplier
                : 1f;

        float distanceFactor = 1f - Mathf.Clamp01(
            distanceOutsideSafeZone / bottomShelfReviveSlowdownDistance
        );

        return Mathf.Lerp(
            1f,
            bottomShelfRevivePointSpeedMultiplier,
            distanceFactor
        );
    }

    public float GetBottomShelfLastStandDurationMultiplier() => 1f;

    public float GetHairOfTheDogRepeatHitMultiplier()
    {
        return GetOwnedTier(PerkEffectType.HairOfTheDog) >= 3
            ? 1f + hairOfTheDogRepeatHitBonus
            : 1f;
    }

    public float HairOfTheDogRepeatHitWindow => hairOfTheDogRepeatHitWindow;
    public float HairOfTheDogPerEnemyCooldown => hairOfTheDogPerEnemyCooldown;

    // DRAFT DODGER
    // Find nearby enemies and apply the slow only when at least one valid target is in range.
    public bool TryActivateDraftDodger(Vector3 playerPosition)
    {
        int tier = GetOwnedTier(PerkEffectType.DraftDodger);
        if (tier <= 0 || Time.time < nextDraftDodgerActivationTime)
            return false;

        Collider[] nearby = Physics.OverlapSphere(
            playerPosition,
            draftDodgerTriggerRadius,
            draftDodgerEnemyLayers,
            QueryTriggerInteraction.Collide
        );

        HashSet<PerkEnemySlowReceiver> targets =
            new HashSet<PerkEnemySlowReceiver>();

        foreach (Collider hit in nearby)
        {
            if (hit == null)
                continue;

            PerkEnemySlowReceiver receiver =
                hit.GetComponentInParent<PerkEnemySlowReceiver>();

            if (receiver == null)
            {
                NavMeshAgent enemyAgent = hit.GetComponentInParent<NavMeshAgent>();
                if (enemyAgent != null && enemyAgent.enabled)
                {
                    receiver = enemyAgent.GetComponent<PerkEnemySlowReceiver>();
                    if (receiver == null)
                    {
                        receiver = enemyAgent.gameObject.AddComponent<PerkEnemySlowReceiver>();
                    }
                }
            }

            if (receiver != null && receiver.isActiveAndEnabled)
                targets.Add(receiver);
        }

        if (targets.Count == 0)
            return false;

        int additionalEnemies = Mathf.Max(0, targets.Count - 1);
        float extension = tier >= 3
            ? Mathf.Min(additionalEnemies * 0.5f, 2f)
            : 0f;

        float slowDuration = draftDodgerBaseSlowDuration + extension;

        foreach (PerkEnemySlowReceiver target in targets)
            target.ApplySlow(slowDuration, draftDodgerEnemySpeedMultiplier);

        ShowPerkTriggerPopup(PerkEffectType.DraftDodger);
        nextDraftDodgerActivationTime = Time.time + draftDodgerSharedCooldown;
        StartPerkCooldown(PerkEffectType.DraftDodger);

        if (tier >= 2)
            draftDodgerReloadBoostEndTime = Time.time + draftDodgerReloadBoostDuration;

        return true;
    }

    // Track the kill chain across weapon swaps.
    public void NotifyConfirmedEnemyKill()
    {
        if (GetOwnedTier(PerkEffectType.HairOfTheDog) < 2)
        {
            lastHairOfTheDogKillTime = -999f;
            return;
        }

        bool isDoubleKill =
            Time.time - lastHairOfTheDogKillTime <= hairOfTheDogDoubleKillWindow;

        lastHairOfTheDogKillTime = Time.time;

        if (!isDoubleKill || Time.time < nextHairOfTheDogAmmoRefundTime)
            return;

        nextHairOfTheDogAmmoRefundTime = Time.time + hairOfTheDogAmmoRefundCooldown;
        StartPerkCooldown(PerkEffectType.HairOfTheDog);

        if (Random.value > hairOfTheDogAmmoRefundChance)
            return;

        PlayerCurrentGun currentGun = null;
        if (trackedPlayerHP != null)
            currentGun = trackedPlayerHP.GetComponent<PlayerCurrentGun>();
        if (currentGun == null)
            currentGun = FindFirstObjectByType<PlayerCurrentGun>();

        int roundsReturned = 0;
        if (currentGun != null && currentGun.CurrentGun != null)
        {
            RaycastGun raycastGun = currentGun.CurrentGun.GetComponent<RaycastGun>();
            if (raycastGun != null)
            {
                roundsReturned = raycastGun.TryAddMagazineRounds(hairOfTheDogAmmoRefundAmount);
            }
            else
            {
                Gun projectileGun = currentGun.CurrentGun.GetComponent<Gun>();
                if (projectileGun != null)
                    roundsReturned = projectileGun.TryAddMagazineRounds(hairOfTheDogAmmoRefundAmount);
            }
        }

        if (roundsReturned > 0)
        {
            ShowPerkTriggerPopup(PerkEffectType.HairOfTheDog);
        }
        else
        {
            Debug.LogWarning(
                "Hair of the Dog qualified for an ammo refund, but the active weapon is not a supported RaycastGun or Gun, or its magazine is full.",
                this
            );
        }
    }

    // Check whether Bottom Shelf can revive the player automatically.
    public bool TryConsumeBottomShelfT3()
    {
        if (bottomShelfT3ConsumedThisRun ||
            GetOwnedTier(PerkEffectType.BottomShelf) < 3)
            return false;

        PerkSlotUI slot = FindSlotForEffect(PerkEffectType.BottomShelf);
        if (slot == null)
            return false;

        ShowPerkTriggerPopup(PerkEffectType.BottomShelf);
        bottomShelfT3ConsumedThisRun = true;
        PerkEffectType consumedEffect = slot.CurrentPerk != null
            ? slot.CurrentPerk.EffectType
            : PerkEffectType.None;
        slot.ClearSlot();
        if (consumedEffect != PerkEffectType.None && GetOwnedTier(consumedEffect) == 0)
            purchasedPerksThisShopCycle.Remove(consumedEffect);
        CompactPerkSlots();

        ApplyOwnedPerkEffects();
        RefreshAllOfferVisuals();

        Debug.Log("Bottom Shelf Tier 3 was consumed for its once-per-run save.", this);
        return true;
    }

    // RUN RESET AND DEATH
    // Clear the previous run's perks and temporary effect state before rebuilding offers.
    public void ResetForNewRun()
    {
        bottomShelfT3ConsumedThisRun = false;
        bottomShelfProtectedRound = int.MinValue;
        nextDraftDodgerActivationTime = 0f;
        draftDodgerReloadBoostEndTime = 0f;
        lastHairOfTheDogKillTime = -999f;
        nextHairOfTheDogAmmoRefundTime = 0f;
        nextTequilaSunriseActivationTime = 0f;
        nextMindEraserActivationTime = 0f;
        nextBouncerTierTwoActivationTime = 0f;
        nextBouncerTierThreeActivationTime = 0f;
        nextBloodyMaryActivationTime = 0f;
        EndBloodyMaryField();
        theMixerPrimedUntil.Clear();
        theMixerNextSplashTime.Clear();
        foreach (EnemyHealth enemy in tequilaSunriseMarks.Keys)
            if (enemy != null) enemy.SetBurning(false);
        tequilaSunriseMarks.Clear();
        purchasedPerksThisShopCycle.Clear();
        recentOffersByBar.Clear();
    }

    // Push health and movement tiers to PlayerHP and PlayerMove after ownership changes.
    private void ApplyOwnedPerkEffects()
    {
        if (trackedPlayerHP == null)
            trackedPlayerHP = FindFirstObjectByType<PlayerHP>();
        if (trackedPlayerMove == null)
            trackedPlayerMove = FindFirstObjectByType<PlayerMove>();

        int draftDodgerTier = GetOwnedTier(PerkEffectType.DraftDodger);
        if (lastAppliedDraftDodgerTier > 0 && draftDodgerTier == 0)
        {
            draftDodgerReloadBoostEndTime = 0f;
            nextDraftDodgerActivationTime = 0f;

            PerkEnemySlowReceiver[] activeSlowReceivers =
                FindObjectsByType<PerkEnemySlowReceiver>(FindObjectsSortMode.None);
            foreach (PerkEnemySlowReceiver receiver in activeSlowReceivers)
            {
                if (receiver != null)
                    receiver.ClearSlow(PerkEffectType.DraftDodger);
            }
        }
        lastAppliedDraftDodgerTier = draftDodgerTier;

        int hairOfTheDogTier = GetOwnedTier(PerkEffectType.HairOfTheDog);
        if (lastAppliedHairOfTheDogTier >= 2 && hairOfTheDogTier < 2)
        {
            lastHairOfTheDogKillTime = -999f;
            nextHairOfTheDogAmmoRefundTime = 0f;
        }

        if (lastAppliedHairOfTheDogTier >= 3 && hairOfTheDogTier < 3)
        {
            RaycastGun[] raycastGuns = FindObjectsByType<RaycastGun>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (RaycastGun gun in raycastGuns)
            {
                if (gun != null)
                    gun.ClearHairOfTheDogRepeatHitMemory();
            }

            Gun[] projectileGuns = FindObjectsByType<Gun>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (Gun gun in projectileGuns)
            {
                if (gun != null)
                    gun.ClearHairOfTheDogRepeatHitMemory();
            }
        }
        lastAppliedHairOfTheDogTier = hairOfTheDogTier;

        int mindEraserTier = GetOwnedTier(PerkEffectType.MindEraser);
        if (lastAppliedMindEraserTier > 0 && mindEraserTier == 0)
        {
            nextMindEraserActivationTime = 0f;
            EnemyAI[] activeEnemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            foreach (EnemyAI enemyAI in activeEnemies)
            {
                if (enemyAI != null)
                    enemyAI.ClearMindEraserConfusion();
            }
        }
        lastAppliedMindEraserTier = mindEraserTier;

        int bouncerTier = GetOwnedTier(PerkEffectType.TheBouncer);
        if (lastAppliedBouncerTier > 0 && bouncerTier == 0)
        {
            nextBouncerTierTwoActivationTime = 0f;
            nextBouncerTierThreeActivationTime = 0f;
        }
        lastAppliedBouncerTier = bouncerTier;

        int bloodyMaryTier = GetOwnedTier(PerkEffectType.BloodyMary);
        if (bloodyMaryFieldActive && bloodyMaryTier < 2)
            EndBloodyMaryField();
        if (bloodyMaryTier == 0)
            nextBloodyMaryActivationTime = 0f;

        int theMixerTier = GetOwnedTier(PerkEffectType.TheMixer);
        if (lastAppliedTheMixerTier > 0 && theMixerTier == 0)
        {
            theMixerPrimedUntil.Clear();
            theMixerNextSplashTime.Clear();
        }
        lastAppliedTheMixerTier = theMixerTier;

        if (trackedPlayerHP != null)
        {
            trackedPlayerHP.SetSixPackTier(
                GetOwnedTier(PerkEffectType.SixPack),
                sixPackHealthThresholdEpsilon,
                sixPackBaseRegenPerSecond,
                sixPackTierThreeRegenMultiplier
            );
        }

        if (trackedPlayerMove != null)
        {
            trackedPlayerMove.SetFastLaneTier(
                GetOwnedTier(PerkEffectType.FastLane),
                fastLaneMovementMultiplier,
                fastLaneSlideSpeedMultiplier
            );
        }
    }

    // Apply the death penalty, close gaps in the HUD and recalculate the remaining bonuses.
    public void RemovePerksOnDeath(PlayerHP dyingPlayer = null)
    {
        if (equippedSlots == null)
            return;

        if (dyingPlayer != null)
        {
            trackedPlayerHP = dyingPlayer;
            trackedPlayerMove = dyingPlayer.GetComponent<PlayerMove>();
        }

        List<PerkSlotUI> removableSlots = new List<PerkSlotUI>();
        PerkSlotUI bottomShelfSlot = FindSlotForEffect(PerkEffectType.BottomShelf);
        int currentRound = GameManager.Instance != null ? GameManager.Instance.Round : 0;

        bool protectBottomShelfThisDown =
            bottomShelfSlot != null &&
            bottomShelfSlot.CurrentTier >= 2 &&
            bottomShelfProtectedRound != currentRound;

        if (protectBottomShelfThisDown)
        {
            bottomShelfProtectedRound = currentRound;
            ShowPerkTriggerPopup(PerkEffectType.BottomShelf);
        }

        int slotCount = GetUsableSlotCount();
        for (int i = 0; i < slotCount; i++)
        {
            PerkSlotUI slot = equippedSlots[i];
            if (slot == null || slot.IsEmpty)
                continue;

            if (protectBottomShelfThisDown && slot == bottomShelfSlot)
                continue;

            removableSlots.Add(slot);
        }

        if (removableSlots.Count == 0)
        {
            CompactPerkSlots();
            ApplyOwnedPerkEffects();
            RefreshAllOfferVisuals();
            return;
        }

        int amountToRemove = removableSlots.Count <= 2
            ? removableSlots.Count
            : 2;

        for (int i = 0; i < amountToRemove; i++)
        {
            int randomIndex = Random.Range(0, removableSlots.Count);
            PerkSlotUI selectedSlot = removableSlots[randomIndex];
            PerkDefinition removedPerk = selectedSlot.CurrentPerk;
            selectedSlot.ClearSlot();

            if (removedPerk != null && GetOwnedTier(removedPerk.EffectType) == 0)
                purchasedPerksThisShopCycle.Remove(removedPerk.EffectType);

            removableSlots.RemoveAt(randomIndex);
        }

        CompactPerkSlots();
        ApplyOwnedPerkEffects();
        RefreshAllOfferVisuals();
    }

    // Close gaps left by removed perks.
    private void CompactPerkSlots()
    {
        if (equippedSlots == null)
            return;

        List<PerkDefinition> perksToKeep = new List<PerkDefinition>();
        List<int> tiersToKeep = new List<int>();
        List<PerkSlotUI> validSlots = new List<PerkSlotUI>();

        int slotCount = GetUsableSlotCount();
        for (int i = 0; i < slotCount; i++)
        {
            PerkSlotUI slot = equippedSlots[i];
            if (slot == null)
                continue;

            validSlots.Add(slot);

            if (!slot.IsEmpty && slot.CurrentPerk != null && slot.CurrentTier > 0)
            {
                perksToKeep.Add(slot.CurrentPerk);
                tiersToKeep.Add(slot.CurrentTier);
            }
        }

        foreach (PerkSlotUI slot in validSlots)
            slot.ClearSlot();

        for (int i = 0; i < perksToKeep.Count && i < validSlots.Count; i++)
            validSlots[i].SetPerk(perksToKeep[i], tiersToKeep[i]);
    }

    // BAR OFFERS
    // Roll a new selection for each bar and reset the purchase restrictions for this cycle.
    public void RefreshAllOffers()
    {
        if (barDirectors == null)
            return;

        purchasedPerksThisShopCycle.Clear();

        foreach (BarDirector bar in barDirectors)
        {
            if (bar == null || bar.Definition == null)
                continue;

            PerkDefinition[] newOffers = ChooseThreePerks(
                bar,
                bar.Definition.Perks,
                bar.CurrentOffers
            );

            bar.SetOffers(newOffers);
            RecordBarOfferHistory(bar, newOffers);
        }

        Debug.Log(
            "Perk offers refreshed at Round " +
            (GameManager.Instance != null ? GameManager.Instance.Round : 0),
            this
        );
    }

    // Use the bar's recent offers when picking the next set.
    private PerkDefinition[] ChooseThreePerks(
        BarDirector bar,
        PerkDefinition[] allPerks,
        PerkDefinition[] previousOffers)
    {
        Dictionary<PerkEffectType, PerkDefinition> uniqueByEffect =
            new Dictionary<PerkEffectType, PerkDefinition>();

        if (allPerks != null)
        {
            foreach (PerkDefinition perk in allPerks)
            {
                if (perk == null ||
                    perk.EffectType == PerkEffectType.None ||
                    perk.EffectType == PerkEffectType.LegacyUnused)
                {
                    continue;
                }

                if (!uniqueByEffect.ContainsKey(perk.EffectType))
                    uniqueByEffect.Add(perk.EffectType, perk);
            }
        }

        List<PerkDefinition> availablePerks = new List<PerkDefinition>(uniqueByEffect.Values);
        int offerCount = Mathf.Min(OffersPerBar, availablePerks.Count);
        if (offerCount == 0)
            return new PerkDefinition[0];

        Queue<HashSet<PerkEffectType>> history = GetBarOfferHistory(bar);
        PerkDefinition[] selectedPerks = new PerkDefinition[offerCount];

        for (int selectedIndex = 0; selectedIndex < offerCount; selectedIndex++)
        {
            int lowestRecentCount = int.MaxValue;
            List<PerkDefinition> leastSeen = new List<PerkDefinition>();

            // Favour perks that have appeared least often at this bar.
            foreach (PerkDefinition candidate in availablePerks)
            {
                int appearanceCount = CountRecentAppearances(history, candidate.EffectType);

                if (appearanceCount < lowestRecentCount)
                {
                    lowestRecentCount = appearanceCount;
                    leastSeen.Clear();
                    leastSeen.Add(candidate);
                }
                else if (appearanceCount == lowestRecentCount)
                {
                    leastSeen.Add(candidate);
                }
            }

            int randomIndex = Random.Range(0, leastSeen.Count);
            PerkDefinition chosen = leastSeen[randomIndex];
            selectedPerks[selectedIndex] = chosen;
            availablePerks.Remove(chosen);
        }

        if (SameOfferSelection(selectedPerks, previousOffers) && availablePerks.Count > 0)
        {
            for (int attempt = 0; attempt < 12 && SameOfferSelection(selectedPerks, previousOffers); attempt++)
            {
                List<PerkDefinition> shuffled = new List<PerkDefinition>(uniqueByEffect.Values);
                for (int i = shuffled.Count - 1; i > 0; i--)
                {
                    int swapIndex = Random.Range(0, i + 1);
                    PerkDefinition temporary = shuffled[i];
                    shuffled[i] = shuffled[swapIndex];
                    shuffled[swapIndex] = temporary;
                }

                for (int i = 0; i < offerCount; i++)
                    selectedPerks[i] = shuffled[i];
            }
        }

        return selectedPerks;
    }

    // Keep a separate history for each bar.
    private Queue<HashSet<PerkEffectType>> GetBarOfferHistory(BarDirector bar)
    {
        if (!recentOffersByBar.TryGetValue(bar, out Queue<HashSet<PerkEffectType>> history))
        {
            history = new Queue<HashSet<PerkEffectType>>();
            recentOffersByBar.Add(bar, history);
        }

        return history;
    }

    private static int CountRecentAppearances(
        Queue<HashSet<PerkEffectType>> history,
        PerkEffectType effectType)
    {
        int count = 0;
        foreach (HashSet<PerkEffectType> previousRefresh in history)
        {
            if (previousRefresh.Contains(effectType))
                count++;
        }

        return count;
    }

    // Store recent effect sets so repeated offers can be given lower priority.
    private void RecordBarOfferHistory(BarDirector bar, PerkDefinition[] offers)
    {
        if (bar == null)
            return;

        HashSet<PerkEffectType> effects = new HashSet<PerkEffectType>();
        if (offers != null)
        {
            foreach (PerkDefinition perk in offers)
            {
                if (perk != null && perk.EffectType != PerkEffectType.None)
                    effects.Add(perk.EffectType);
            }
        }

        Queue<HashSet<PerkEffectType>> history = GetBarOfferHistory(bar);
        history.Enqueue(effects);

        int maximumHistory = Mathf.Max(1, recentOfferHistoryCycles);
        while (history.Count > maximumHistory)
            history.Dequeue();
    }

    // Check whether the new selection repeats the previous set.
    private bool SameOfferSelection(PerkDefinition[] first, PerkDefinition[] second)
    {
        if (first == null || second == null || first.Length != second.Length)
            return false;

        for (int i = 0; i < first.Length; i++)
        {
            bool found = false;
            for (int j = 0; j < second.Length; j++)
            {
                if (first[i] == second[j])
                {
                    found = true;
                    break;
                }
            }

            if (!found)
                return false;
        }

        return true;
    }

    private void RefreshAllOfferVisuals()
    {
        if (barDirectors == null)
            return;

        foreach (BarDirector bar in barDirectors)
        {
            if (bar != null)
                bar.RefreshVisuals();
        }
    }

}