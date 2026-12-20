/// Animates the slot reels and resolves paid weapon spins and free melee spins.
/// Paid spins create a weapon to collect. Knife hits use the player's separate free spin allowance in
/// Points.

using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class NewSlotMachine : MonoBehaviour, IInteractable
{
    [Header("Settings")]
    [SerializeField] private int _totalItems = 40;
    [SerializeField] private int _winningIndex = 35;
    [SerializeField] private int _pointCost;

    [Header("Animation")]
    [SerializeField] private float _spinDuration = 6f;
    [SerializeField] private AnimationCurve _easeCurve;

    [Header("Melee Free Spin")]
    [SerializeField] private bool _allowMeleeFreeSpin = true;
    [SerializeField, Min(0f)] private float _pointsOutcomeWeight = 10f;
    [SerializeField, Min(0f)] private float _nothingOutcomeWeight = 25f;
    [SerializeField, Min(0f)] private float _selfDamageOutcomeWeight = 65f;

    [Header("Melee Free Spin Reward")]
    [SerializeField, Min(0)] private int _minimumFreeSpinPointsReward = 100;
    [SerializeField, Min(0)] private int _maximumFreeSpinPointsReward = 250;
    [SerializeField, Min(1)] private int _freeSpinPointsRewardStep = 10;
    [SerializeField, Min(0)] private int _maxMeleeFreeSpinsPerPlayerPerRound = 1;
    [SerializeField, Min(0f)] private float _freeSpinSelfDamage = 30f;
    [SerializeField] private TextMeshProUGUI _freeSpinResultText;

    private enum SpinMode
    {
        PaidWeapon,
        MeleeFreeSpin
    }

    private enum FreeSpinOutcome
    {
        Points,
        Nothing,
        SelfDamage
    }

    private SpinMode _spinMode = SpinMode.PaidWeapon;
    private FreeSpinOutcome _pendingFreeSpinOutcome = FreeSpinOutcome.Nothing;
    private Points _freeSpinPlayerPoints;
    private PlayerHP _freeSpinPlayerHealth;
    private int _pendingFreeSpinPointsReward;
    private bool _warnedMissingFreeSpinReferences;

    private readonly List<GameObject> slots = new List<GameObject>();
    private HorizontalLayoutGroup layoutGroup;
    private float itemWidth;
    private float itemSpacing;
    private float itemStride => itemWidth + itemSpacing;

    private Coroutine _spinCoroutine;
    private bool _isSpinning;
    private bool _itemSpawned;

    [SerializeField] private string _winningItemName;

    private RectTransform _itemStrip;
    private RectTransform _viewport;
    private Transform _itemSpawn;
    private GameObject _newGun;
    private GameObject _newPlayerGunReferance;

    private void OnValidate()
    {
        _minimumFreeSpinPointsReward = Mathf.Max(0, _minimumFreeSpinPointsReward);
        _maximumFreeSpinPointsReward = Mathf.Max(0, _maximumFreeSpinPointsReward);
        _freeSpinPointsRewardStep = Mathf.Max(1, _freeSpinPointsRewardStep);
        _maxMeleeFreeSpinsPerPlayerPerRound = Mathf.Max(0, _maxMeleeFreeSpinsPerPlayerPerRound);
        _freeSpinSelfDamage = Mathf.Max(0f, _freeSpinSelfDamage);
    }

    // Check the reel layout and reward spawn references before building the first strip.
    private void Start()
    {
        Transform mesh = transform.Find("Mesh");
        Transform screen = mesh != null ? mesh.Find("Screen") : null;
        Transform canvas = screen != null ? screen.Find("Canvas") : null;
        Transform background = canvas != null ? canvas.Find("Background") : null;
        _viewport = background != null ? background.GetComponent<RectTransform>() : null;

        Transform layout = _viewport != null ? _viewport.Find("LayoutGroup") : null;
        _itemStrip = layout != null ? layout.GetComponent<RectTransform>() : null;
        layoutGroup = layout != null ? layout.GetComponent<HorizontalLayoutGroup>() : null;

        Transform gunHolder = mesh != null ? mesh.Find("GunHolder") : null;
        _itemSpawn = gunHolder != null ? gunHolder.Find("GunPosition") : null;

        if (_viewport == null || _itemStrip == null || layoutGroup == null || _itemSpawn == null)
        {
            Debug.LogError("NewSlotMachine is missing part of its Mesh/Screen/Canvas or GunHolder hierarchy.", this);
            enabled = false;
            return;
        }

        _easeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        if (_freeSpinResultText != null)
        {
            _freeSpinResultText.text = string.Empty;
            _freeSpinResultText.gameObject.SetActive(false);
        }

        GenerateStrip();
    }

    // Stop the current spin before replacing its reel items.
    public void ResetStrip()
    {
        if (_spinCoroutine != null)
        {
            StopCoroutine(_spinCoroutine);
            _spinCoroutine = null;
        }

        _isSpinning = false;
        _itemStrip.anchoredPosition = new Vector2(0f, _itemStrip.anchoredPosition.y);

        foreach (Transform child in _itemStrip)
            Destroy(child.gameObject);

        slots.Clear();
        itemWidth = 0f;
        GenerateStrip();
    }

    // REEL SETUP
    // Build the reel from the slot item prefab and weapon sprites stored in GameManager.
    private void GenerateStrip()
    {
        if (GameManager.Instance == null || GameManager.Instance.SlotItemPrefab == null)
        {
            Debug.LogError("NewSlotMachine requires GameManager.SlotItemPrefab.", this);
            return;
        }

        if (GameManager.Instance.SlotMachineGunSprites == null ||
            GameManager.Instance.SlotMachineGunSprites.Count == 0)
        {
            Debug.LogError("GameManager.SlotMachineGunSprites is empty.", this);
            return;
        }

        _totalItems = Mathf.Max(1, _totalItems);
        _winningIndex = Mathf.Clamp(_winningIndex, 0, _totalItems - 1);

        for (int i = 0; i < _totalItems; i++)
        {
            GameObject slot = Instantiate(GameManager.Instance.SlotItemPrefab, _itemStrip);
            slots.Add(slot);
            AssignRandomItem(slot, i == _winningIndex);
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(_itemStrip);
        itemSpacing = layoutGroup.spacing;

        if (slots.Count > 0)
        {
            RectTransform firstSlot = slots[0].GetComponent<RectTransform>();
            if (firstSlot != null)
                itemWidth = firstSlot.rect.width;
        }
    }

    // Keep track of the item selected to land in the winning position.
    private void AssignRandomItem(GameObject slot, bool isWinner)
    {
        if (slot == null || GameManager.Instance.SlotMachineGunSprites.Count == 0)
            return;

        Image image = slot.GetComponentInChildren<Image>();
        int randomItem = Random.Range(0, GameManager.Instance.SlotMachineGunSprites.Count);
        Sprite chosenSprite = GameManager.Instance.SlotMachineGunSprites[randomItem];

        if (image != null)
            image.sprite = chosenSprite;

        slot.name = chosenSprite != null ? chosenSprite.name : "EmptySlotItem";

        if (isWinner)
            _winningItemName = slot.name;
    }

    // SPIN ANIMATION
    // Ease the strip to the winning slot before resolving the pending spin type.
    private IEnumerator SpinAnimation()
    {
        _isSpinning = true;
        yield return null;

        float effectiveSpinDuration = _spinDuration;
        if (PerkSystemManager.Instance != null)
        {
            effectiveSpinDuration = PerkSystemManager.Instance.ModifySlotMachineSpinDuration(_spinDuration);
        }
        effectiveSpinDuration = Mathf.Max(0.01f, effectiveSpinDuration);

        float viewportCenter = _viewport.rect.width / 2f;
        float targetX = -(_winningIndex * itemStride) + viewportCenter - (itemWidth / 2f);

        float startX = _itemStrip.anchoredPosition.x;
        float elapsed = 0f;

        while (elapsed < effectiveSpinDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / effectiveSpinDuration);
            float eased = _easeCurve.Evaluate(t);

            float newX = Mathf.Lerp(startX, targetX, eased);
            _itemStrip.anchoredPosition = new Vector2(newX, _itemStrip.anchoredPosition.y);
            yield return null;
        }

        _itemStrip.anchoredPosition = new Vector2(targetX, _itemStrip.anchoredPosition.y);
        _isSpinning = false;
        _spinCoroutine = null;

        if (_spinMode == SpinMode.MeleeFreeSpin)
        {
            CompleteMeleeFreeSpin();
            yield break;
        }

        SpawnPaidWeaponReward();
    }

    // Create the weapon selected by the paid spin.
    private void SpawnPaidWeaponReward()
    {
        switch (_winningItemName)
        {
            case "M1928":
                _newGun = Instantiate(GameManager.Instance.SlotMachineGuns[0], _itemSpawn);
                break;
            case "P90":
                _newGun = Instantiate(GameManager.Instance.SlotMachineGuns[1], _itemSpawn);
                break;
            default:
                Debug.LogWarning("Slot machine rolled an item with no configured weapon prefab: " + _winningItemName, this);
                break;
        }

        _itemSpawned = _newGun != null;
    }

    // Check the player's free spin allowance before starting the reel.
    public bool TryStartMeleeFreeSpin(Points playerPoints, PlayerHP playerHealth)
    {
        if (!_allowMeleeFreeSpin || _isSpinning || _itemSpawned)
            return false;

        if (playerPoints == null || playerHealth == null)
        {
            if (!_warnedMissingFreeSpinReferences)
            {
                _warnedMissingFreeSpinReferences = true;
                Debug.LogError(
                    $"{name}: Melee free spins require the hitting player to have both Points and PlayerHP components in their own hierarchy.",
                    this);
            }

            return false;
        }

        if (!playerPoints.TryConsumeMeleeSlotMachineFreeSpin(_maxMeleeFreeSpinsPerPlayerPerRound))
        {
            SetFreeSpinFeedback("NO FREE SPINS LEFT THIS ROUND");
            return false;
        }

        _spinMode = SpinMode.MeleeFreeSpin;
        _freeSpinPlayerPoints = playerPoints;
        _freeSpinPlayerHealth = playerHealth;
        _pendingFreeSpinOutcome = RollFreeSpinOutcome();
        _pendingFreeSpinPointsReward = _pendingFreeSpinOutcome == FreeSpinOutcome.Points
            ? RollFreeSpinPointsReward()
            : 0;
        SetFreeSpinFeedback("FREE SPIN...");

        _spinCoroutine = StartCoroutine(SpinAnimation());
        return true;
    }

    private int RollFreeSpinPointsReward()
    {
        int minimum = Mathf.Max(0, _minimumFreeSpinPointsReward);
        int maximum = Mathf.Max(0, _maximumFreeSpinPointsReward);

        if (maximum < minimum)
        {
            int swap = minimum;
            minimum = maximum;
            maximum = swap;
        }

        int step = Mathf.Max(1, _freeSpinPointsRewardStep);
        int numberOfSteps = Mathf.Max(0, (maximum - minimum) / step);
        int selectedStep = Random.Range(0, numberOfSteps + 1);

        return minimum + (selectedStep * step);
    }

    // Roll for points, no reward or damage to the player.
    private FreeSpinOutcome RollFreeSpinOutcome()
    {
        float pointsWeight = Mathf.Max(0f, _pointsOutcomeWeight);
        float nothingWeight = Mathf.Max(0f, _nothingOutcomeWeight);
        float damageWeight = Mathf.Max(0f, _selfDamageOutcomeWeight);
        float totalWeight = pointsWeight + nothingWeight + damageWeight;

        if (totalWeight <= 0f)
            return FreeSpinOutcome.Nothing;

        float roll = Random.Range(0f, totalWeight);

        if (roll < pointsWeight)
            return FreeSpinOutcome.Points;

        roll -= pointsWeight;
        if (roll < nothingWeight)
            return FreeSpinOutcome.Nothing;

        if (damageWeight > 0f)
            return FreeSpinOutcome.SelfDamage;
        if (nothingWeight > 0f)
            return FreeSpinOutcome.Nothing;

        return FreeSpinOutcome.Points;
    }

    // Apply the result when the reel stops.
    private void CompleteMeleeFreeSpin()
    {
        switch (_pendingFreeSpinOutcome)
        {
            case FreeSpinOutcome.Points:
                if (_freeSpinPlayerPoints != null && _pendingFreeSpinPointsReward > 0)
                    _freeSpinPlayerPoints.AddPoints(_pendingFreeSpinPointsReward);

                SetFreeSpinFeedback($"+{_pendingFreeSpinPointsReward} POINTS!");
                break;

            case FreeSpinOutcome.Nothing:
                SetFreeSpinFeedback("NOTHING.");
                break;

            case FreeSpinOutcome.SelfDamage:
                SetFreeSpinFeedback($"MACHINE BACKFIRED! -{_freeSpinSelfDamage:0.#} HEALTH");

                if (_freeSpinPlayerHealth != null && _freeSpinSelfDamage > 0f)
                    _freeSpinPlayerHealth.TakeDamage(_freeSpinSelfDamage);
                break;
        }

        _spinMode = SpinMode.PaidWeapon;
        _freeSpinPlayerPoints = null;
        _freeSpinPlayerHealth = null;
        _pendingFreeSpinOutcome = FreeSpinOutcome.Nothing;
        _pendingFreeSpinPointsReward = 0;

        ResetStrip();
    }

    // Show the result message or hide the label when the message is empty.
    private void SetFreeSpinFeedback(string message)
    {
        if (_freeSpinResultText == null)
            return;

        if (string.IsNullOrEmpty(message))
        {
            _freeSpinResultText.text = string.Empty;
            _freeSpinResultText.gameObject.SetActive(false);
            return;
        }

        _freeSpinResultText.gameObject.SetActive(true);
        _freeSpinResultText.text = message;
    }

    // PAID INTERACTION
    // Switch the prompt between paying for a spin and collecting a waiting weapon.
    public bool CanInteract(TextMeshProUGUI interactText, NewPlayerInteraction playerInteraction)
    {
        if (interactText == null)
            return false;

        // Let the player collect a prize before paying for another spin.
        if (!_isSpinning && _itemSpawned)
        {
            interactText.text = "Press F to Pickup Item";
            interactText.gameObject.SetActive(true);
            return true;
        }

        if (!_isSpinning && !_itemSpawned)
        {
            interactText.text = "Press F for Slot Machine [Cost: " + _pointCost + "]";
            interactText.gameObject.SetActive(true);
            return true;
        }

        interactText.gameObject.SetActive(false);
        return false;
    }

    // Spend points to start a paid spin or take the waiting weapon without a second charge.
    public bool Interact(NewPlayerInteraction playerInteraction)
    {
        if (playerInteraction == null)
            return false;

        Points playerPoints = playerInteraction.GetComponent<Points>();
        if (playerPoints == null)
            return false;

        if (!_isSpinning && !_itemSpawned && playerPoints.Money >= _pointCost)
        {
            playerPoints.RemovePoints(_pointCost);
            _spinMode = SpinMode.PaidWeapon;
            _freeSpinPlayerPoints = null;
            _freeSpinPlayerHealth = null;
            _pendingFreeSpinOutcome = FreeSpinOutcome.Nothing;
            _pendingFreeSpinPointsReward = 0;
            SetFreeSpinFeedback(string.Empty);
            _spinCoroutine = StartCoroutine(SpinAnimation());
            return true;
        }

        if (!_isSpinning && _itemSpawned)
        {
            PlayerCurrentGun playerCurrentGun = playerInteraction.GetComponent<PlayerCurrentGun>();
            if (playerCurrentGun == null || playerCurrentGun.GunHolder == null)
                return false;

            Transform playerGunSpawn = playerCurrentGun.GunHolder;

            switch (_winningItemName)
            {
                case "M1928":
                    _newPlayerGunReferance = Instantiate(GameManager.Instance.GunGameObjects[0], playerGunSpawn);
                    break;
                case "P90":
                    _newPlayerGunReferance = Instantiate(GameManager.Instance.GunGameObjects[1], playerGunSpawn);
                    break;
                default:
                    return false;
            }

            if (_newGun != null)
                Destroy(_newGun);
            if (playerCurrentGun.CurrentGun != null)
                Destroy(playerCurrentGun.CurrentGun);

            playerCurrentGun.CurrentGun = _newPlayerGunReferance;
            _newPlayerGunReferance.SetActive(true);

            Transform weaponMesh = _newPlayerGunReferance.transform.Find("WeaponMesh");
            playerCurrentGun.GunAnimator = weaponMesh != null
                ? weaponMesh.GetComponent<Animator>()
                : null;

            _newGun = null;
            _newPlayerGunReferance = null;
            _itemSpawned = false;
            ResetStrip();
            return true;
        }

        return false;
    }
}