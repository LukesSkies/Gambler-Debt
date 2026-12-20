/// Displays one perk offer at a bar and handles the player's purchase.
/// BarDirector assigns the offer. PerkSystemManager checks ownership, takes payment and applies the
/// upgrade.

using TMPro;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class PerkInteraction : MonoBehaviour, IInteractable
{
    [Header("3D Drink Spawn Point")]
    [SerializeField] private Transform visualAnchor;

    private PerkSystemManager manager;
    private BarDirector ownerBar;
    private PerkDefinition activePerk;
    private GameObject spawnedVisual;
    private Collider interactionCollider;
    private bool barIsOpen = true;

    public PerkDefinition ActivePerk => activePerk;

    private void Awake()
    {
        interactionCollider = GetComponent<Collider>();

        if (visualAnchor == null)
            visualAnchor = transform;
    }

    public void Initialize(
        PerkSystemManager systemManager,
        BarDirector barDirector,
        bool isBarOpen)
    {
        manager = systemManager;
        ownerBar = barDirector;
        barIsOpen = isBarOpen;
        RefreshVisuals();
    }

    // OFFER SETUP
    // Replace the previous display with the assigned perk and refresh its availability.
    public void SetOffer(PerkDefinition perk)
    {
        ClearSpawnedVisual();
        activePerk = perk;
        SpawnOfferVisual();
        RefreshVisuals();
    }

    // Remove the purchased model so the empty station cannot sell it again.
    public void ClearOffer()
    {
        activePerk = null;
        ClearSpawnedVisual();
        RefreshVisuals();
    }

    // Create the world model for the current offer.
    private void SpawnOfferVisual()
    {
        if (activePerk == null)
            return;

        if (activePerk.WorldPrefab == null)
        {
            Debug.LogError(
                "Perk '" + activePerk.PerkName +
                "' has no World Prefab assigned. Assign its 3D drink prefab in the PerkDefinition asset.",
                activePerk
            );
            return;
        }

        if (visualAnchor == null)
            visualAnchor = transform;

        spawnedVisual = Instantiate(
            activePerk.WorldPrefab,
            visualAnchor,
            false
        );

        spawnedVisual.transform.localPosition = Vector3.zero;
        spawnedVisual.transform.localRotation = Quaternion.identity;

        Collider[] spawnedColliders =
            spawnedVisual.GetComponentsInChildren<Collider>(true);

        foreach (Collider spawnedCollider in spawnedColliders)
            spawnedCollider.enabled = false;
    }

    private void ClearSpawnedVisual()
    {
        if (spawnedVisual == null)
            return;

        if (Application.isPlaying)
            Destroy(spawnedVisual);
        else
            DestroyImmediate(spawnedVisual);

        spawnedVisual = null;
    }

    // BAR AVAILABILITY
    // Refresh the station when access to the bar changes.
    public void SetBarOpen(bool open)
    {
        barIsOpen = open;
        RefreshVisuals();
    }

    public void RefreshVisuals()
    {
        if (interactionCollider == null)
            interactionCollider = GetComponent<Collider>();

        bool hasUsableOffer =
            activePerk != null &&
            activePerk.WorldPrefab != null &&
            spawnedVisual != null;

        if (interactionCollider != null)
            interactionCollider.enabled = hasUsableOffer && barIsOpen;
    }

    // PURCHASE
    // Build the purchase prompt from the available offer and the player's next tier.
    public bool CanInteract(
        TextMeshProUGUI interactText,
        NewPlayerInteraction playerInteraction)
    {
        if (activePerk == null || manager == null || !barIsOpen)
            return false;

        if (playerInteraction == null)
            return false;

        if (manager.HasPurchasedThisShopCycle(activePerk))
            return false;

        int ownedTier = manager.GetOwnedTier(activePerk);
        if (ownedTier >= 3)
            return false;

        if (playerInteraction.GetComponent<Points>() == null)
            return false;

        int nextTier = ownedTier + 1;
        int cost = manager.GetConfiguredTierCost(nextTier);

        if (interactText != null)
        {
            interactText.richText = true;
            interactText.text =
                "Press <color=yellow>F</color> for " +
                activePerk.PerkName +
                " [Cost: " + cost.ToString() + "]";
        }

        return true;
    }

    // Send the offer and this station to the manager so it can clear the correct display after payment.
    public bool Interact(NewPlayerInteraction playerInteraction)
    {
        if (activePerk == null || manager == null || playerInteraction == null)
            return false;

        return manager.TryPurchase(
            activePerk,
            playerInteraction,
            this
        );
    }

    private void OnDestroy()
    {
        if (spawnedVisual != null)
            Destroy(spawnedVisual);
    }
}