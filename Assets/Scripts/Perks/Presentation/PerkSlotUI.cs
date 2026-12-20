/// Displays an equipped perk, its cooldown and its inspection popup.
/// PerkSystemManager reads these slots to find owned effects and tiers. Keep the stored perk and icon
/// together.

using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class PerkSlotUI : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler
{
    [Header("Perk Images")]
    [SerializeField] private Image perkImage;
    [SerializeField] private Image cooldownImage;

    [Header("Cooldown")]
    [SerializeField] private PerkCooldown perkCooldown;

    [Header("Starting State")]
    [SerializeField] private bool startEmpty = true;

    public PerkDefinition CurrentPerk { get; private set; }

    public int CurrentTier { get; private set; }

    public bool IsEmpty => CurrentPerk == null;

    private RectTransform HoverRect =>
        transform as RectTransform;

    private void Awake()
    {
        if (startEmpty)
            ClearSlot();
    }

    // Store the definition and tier before refreshing the icon and cooldown display.
    public void SetPerk(PerkDefinition perk, int tier)
    {
        if (perk == null)
            return;

        CurrentPerk = perk;
        CurrentTier = Mathf.Clamp(tier, 1, 3);

        UpdateVisuals();
    }

    // Layer the coloured cooldown image over the grey background.
    private void UpdateVisuals()
    {
        if (CurrentPerk == null)
        {
            ClearSlot();
            return;
        }

        Sprite tierSprite = CurrentPerk.GetTierSprite(CurrentTier);

        if (cooldownImage != null)
        {
            cooldownImage.sprite = tierSprite;
            cooldownImage.enabled = tierSprite != null;
            cooldownImage.raycastTarget = false;
            cooldownImage.type = Image.Type.Simple;
            cooldownImage.color = Color.grey;
        }

        if (perkImage != null)
        {
            perkImage.sprite = tierSprite;
            perkImage.enabled = tierSprite != null;
            perkImage.raycastTarget = false;

            perkImage.type = Image.Type.Filled;
            perkImage.fillMethod = Image.FillMethod.Radial360;
            perkImage.fillAmount = 1f;
        }

        if (perkCooldown != null)
        {
            perkCooldown.Configure(
                CurrentPerk,
                CurrentTier,
                perkImage
            );
        }
    }

    // Remove ownership and clear the old perk's display before the slot is reused.
    public void ClearSlot()
    {
        if (PerkInspectUI.Instance != null)
            PerkInspectUI.Instance.Hide(HoverRect);

        CurrentPerk = null;
        CurrentTier = 0;

        if (perkImage != null)
        {
            perkImage.sprite = null;
            perkImage.fillAmount = 1f;
            perkImage.enabled = false;
        }

        if (cooldownImage != null)
        {
            cooldownImage.sprite = null;
            cooldownImage.enabled = false;
        }

        if (perkCooldown != null)
        {
            perkCooldown.Configure(null, 0, perkImage);
        }
    }

    // Show perk details while the pointer is over the slot.
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (IsEmpty)
            return;

        if (PerkInspectUI.Instance == null)
            return;

        PerkInspectUI.Instance.Show(
            CurrentPerk,
            CurrentTier,
            HoverRect
        );
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (PerkInspectUI.Instance != null)
            PerkInspectUI.Instance.Hide(HoverRect);
    }

    // Pass the effect activation to the cooldown display for this slot.
    public void ActivatePerk()
    {
        if (IsEmpty || perkCooldown == null)
            return;

        perkCooldown.ActivatePerk();
    }
}