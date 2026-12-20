/// Sells grenade capacity and refills at a wall station.
/// GrenadeInventory stores the upgrade per player. Set the first purchase and repeat prices on this
/// station.

using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class GrenadeSupplyStation : MonoBehaviour, IInteractable
{
    [Header("Wall Buy Costs")]
    [Tooltip("Charged on the first successful purchase, which unlocks the four-grenade capacity. Editable per station.")]
    [SerializeField, Min(0)] private int firstPurchaseCost = 250;

    [Tooltip("Charged on every purchase after the first capacity unlock. Editable per station.")]
    [SerializeField, Min(0)] private int refillCost = 125;

    [SerializeField] private string purchasePrompt = "Buy Grenades";

    [Header("References - Same Pattern As WallBuy")]
    [Tooltip("Assign the filled/activated grenade visual. Keep the ghost/unfilled visual as a separate GameObject that stays visible.")]
    [SerializeField] private GameObject activatedGrenadeVisual;

    private Animation activatedGrenadeAnimation;
    private bool grenadeWallBuyActive;
    private bool warnedMissingAnimation;

    public int PointCost => refillCost;
    public int FirstPurchaseCost => firstPurchaseCost;
    public int RefillCost => refillCost;
    public bool HasActivatedVisual => grenadeWallBuyActive;

    private void Awake()
    {
        ResolveActivatedAnimation();
    }

    private void Start()
    {
        grenadeWallBuyActive = false;

        if (activatedGrenadeVisual == null)
        {
            Debug.LogError(
                $"{name}: Activated Grenade Visual is not assigned. Assign the separate filled grenade visual in the Inspector.",
                this);
            return;
        }

        if (activatedGrenadeVisual == gameObject)
        {
            Debug.LogError(
                $"{name}: Activated Grenade Visual cannot be the same GameObject as GrenadeSupplyStation. Assign the separate filled visual.",
                this);
            activatedGrenadeVisual = null;
            return;
        }

        activatedGrenadeVisual.SetActive(false);
    }

    private void OnValidate()
    {
        firstPurchaseCost = Mathf.Max(0, firstPurchaseCost);
        refillCost = Mathf.Max(0, refillCost);

        if (string.IsNullOrWhiteSpace(purchasePrompt))
            purchasePrompt = "Buy Grenades";
    }

    // Choose the price for the player's current upgrade status.
    private int GetPurchaseCost(GrenadeInventory inventory)
    {
        if (inventory == null)
            return firstPurchaseCost;

        return inventory.HasCapacityUpgrade ? refillCost : firstPurchaseCost;
    }

    // Play the station's activation animation once after the first successful sale.
    private void Update()
    {
        if (!grenadeWallBuyActive || activatedGrenadeVisual == null || activatedGrenadeVisual.activeSelf)
            return;

        activatedGrenadeVisual.SetActive(true);
        PlayActivatedVisualAnimation();
    }

    // STATION VISUALS
    // Look up the animation before the activated model is hidden.
    private void ResolveActivatedAnimation()
    {
        if (activatedGrenadeVisual == null)
        {
            activatedGrenadeAnimation = null;
            return;
        }

        activatedGrenadeAnimation = activatedGrenadeVisual.GetComponent<Animation>();
        if (activatedGrenadeAnimation == null)
            activatedGrenadeAnimation = activatedGrenadeVisual.GetComponentInChildren<Animation>(true);
    }

    // Hold the final pose after the station activates.
    private void PlayActivatedVisualAnimation()
    {
        if (activatedGrenadeAnimation == null)
            ResolveActivatedAnimation();

        if (activatedGrenadeAnimation == null)
        {
            if (!warnedMissingAnimation)
            {
                warnedMissingAnimation = true;
                Debug.LogError(
                    $"{name}: Activated Grenade Visual was enabled, but no legacy Animation component was found. " +
                    "WallBuy.cs uses Animation.Play(), so add an Animation component to the assigned visual (or one of its children) and assign its fill clip as the default clip.",
                    this);
            }
            return;
        }

        activatedGrenadeAnimation.enabled = true;

        foreach (AnimationState state in activatedGrenadeAnimation)
        {
            if (state != null)
                state.wrapMode = WrapMode.ClampForever;
        }

        bool started = activatedGrenadeAnimation.Play();
        if (!started)
        {
            Debug.LogError(
                $"{name}: Animation.Play() could not start on '{activatedGrenadeAnimation.name}'. " +
                "Assign the grenade fill clip as the default clip on this Animation component. Also make sure the clip is imported as Legacy.",
                activatedGrenadeAnimation);
        }
        else
        {
            Debug.Log(
                $"{name}: Grenade wall-buy activation animation started on '{activatedGrenadeAnimation.name}'.",
                this);
        }
    }

    // PURCHASE
    // Choose the upgrade or refill prompt using the buyer's current inventory.
    public bool CanInteract(TextMeshProUGUI interactText, NewPlayerInteraction playerInteraction)
    {
        GrenadeInventory inventory = ResolveInventory(playerInteraction);
        if (inventory == null || !inventory.CanPurchaseWallBuyRefill)
        {
            if (interactText != null)
                interactText.gameObject.SetActive(false);
            return false;
        }

        if (interactText != null)
        {
            string key = playerInteraction != null
                ? playerInteraction.GetInteractButtonDisplayName()
                : "F";

            if (string.IsNullOrWhiteSpace(key))
                key = "F";

            int displayedCost = GetPurchaseCost(inventory);
            interactText.richText = true;
            interactText.text =
                $"Press <color=#FFD84D>{key}</color> to {purchasePrompt} [Cost: {displayedCost:N0}]";
            interactText.gameObject.SetActive(true);
        }

        return true;
    }

    // Check the buyer's balance and capacity before completing the refill.
    public bool Interact(NewPlayerInteraction playerInteraction)
    {
        if (playerInteraction == null)
            return false;

        GrenadeInventory inventory = ResolveInventory(playerInteraction);
        Points points = ResolvePoints(playerInteraction);

        if (inventory == null || points == null)
            return false;

        int purchaseCost = GetPurchaseCost(inventory);

        if (points.Money < purchaseCost || !inventory.CanPurchaseWallBuyRefill)
            return false;

        if (!inventory.TryPurchaseWallBuyRefill())
            return false;

        points.RemovePoints(purchaseCost);

        Debug.Log(
            $"{name}: Grenade wall-buy purchase charged {purchaseCost} points. " +
            $"Inventory: {inventory.CurrentCharges}/{inventory.MaximumCharges}. " +
            $"Next refill price: {refillCost}.",
            this);

        if (!grenadeWallBuyActive)
            grenadeWallBuyActive = true;

        return true;
    }

    // Find the inventory belonging to the player using the station.
    private static GrenadeInventory ResolveInventory(NewPlayerInteraction playerInteraction)
    {
        if (playerInteraction == null)
            return null;

        GrenadeInventory inventory = playerInteraction.GetComponent<GrenadeInventory>();
        if (inventory == null)
            inventory = playerInteraction.GetComponentInParent<GrenadeInventory>();
        if (inventory == null)
            inventory = playerInteraction.GetComponentInChildren<GrenadeInventory>(true);
        return inventory;
    }

    private static Points ResolvePoints(NewPlayerInteraction playerInteraction)
    {
        if (playerInteraction == null)
            return null;

        Points points = playerInteraction.GetComponent<Points>();
        if (points == null)
            points = playerInteraction.GetComponentInParent<Points>();
        if (points == null)
            points = playerInteraction.GetComponentInChildren<Points>(true);
        return points;
    }
}