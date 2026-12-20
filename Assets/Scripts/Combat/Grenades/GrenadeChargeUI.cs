/// Shows the player's remaining grenades and updates the icons when charges change.
/// The inventory owns the charge count. The order of the image array determines which icons disappear
/// first.

using UnityEngine;
using UnityEngine.UI;

public sealed class GrenadeChargeUI : MonoBehaviour
{
    [Header("Player Inventory")]
    [SerializeField] private GrenadeInventory inventory;

    [Header("Charge Images")]
    [Tooltip("Assign in visual depth order: front image first, furthest-back image last.")]
    [SerializeField] private Image[] chargeImagesFrontToBack;

    private void Awake()
    {
        ResolveInventory();
    }

    private bool subscribed;

    private void OnEnable()
    {
        TrySubscribe();
        Refresh();
    }

    private void Start()
    {
        TrySubscribe();
        Refresh();
    }

    // Retry the connection if the player's inventory was unavailable at startup.
    private void Update()
    {
        if (!subscribed)
        {
            TrySubscribe();
            Refresh();
        }
    }

    // Stop listening to the inventory while this display is inactive.
    private void OnDisable()
    {
        if (inventory != null && subscribed)
            inventory.ChargesChanged -= HandleChargesChanged;
        subscribed = false;
    }

    private void ResolveInventory()
    {
        if (inventory == null)
            inventory = FindFirstObjectByType<GrenadeInventory>();
    }

    // Listen for charge changes once the inventory is available.
    private void TrySubscribe()
    {
        ResolveInventory();
        if (inventory != null && !subscribed)
        {
            inventory.ChargesChanged += HandleChargesChanged;
            subscribed = true;
        }
    }

    // CHARGE DISPLAY
    // Refresh the icons immediately after a throw, refund or refill.
    private void HandleChargesChanged(int current, int maximum)
    {
        Refresh(current, maximum);
    }

    public void Refresh()
    {
        ResolveInventory();
        if (inventory == null)
        {
            Refresh(0, 0);
            return;
        }

        Refresh(inventory.CurrentCharges, inventory.MaximumCharges);
    }

    private void Refresh(int current, int maximum)
    {
        if (chargeImagesFrontToBack == null)
            return;

        int visibleCount = Mathf.Clamp(current, 0, chargeImagesFrontToBack.Length);
        for (int i = 0; i < chargeImagesFrontToBack.Length; i++)
        {
            Image icon = chargeImagesFrontToBack[i];
            if (icon != null)
                icon.gameObject.SetActive(i < visibleCount);
        }
    }

    // Switch the display to the new player's inventory.
    public void SetInventory(GrenadeInventory newInventory)
    {
        if (inventory == newInventory)
            return;

        if (inventory != null && subscribed)
            inventory.ChargesChanged -= HandleChargesChanged;

        inventory = newInventory;
        subscribed = false;

        if (isActiveAndEnabled)
            TrySubscribe();

        Refresh();
    }
}