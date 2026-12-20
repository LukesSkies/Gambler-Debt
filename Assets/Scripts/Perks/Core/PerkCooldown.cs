/// Displays a perk's cooldown by changing the fill of its coloured icon.
/// PerkSlotUI supplies the coloured image. The grey layer underneath stays visible during recovery.

using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class PerkCooldown : MonoBehaviour
{
    [Header("Fill Direction")]
    [SerializeField] private bool invertFillDirection;

    [SerializeField] private Image.Origin360 fillOrigin = Image.Origin360.Top;

    [Header("Testing")]
    [SerializeField] private bool useTestKeyInEditor = true;

    [SerializeField] private KeyCode testKey = KeyCode.P;

    [Min(0.1f)]
    [SerializeField] private float testCooldownDuration = 5f;

    private Image radialPerkImage;
    private float cooldownDuration;
    private Coroutine cooldownRoutine;
    private bool isOnCooldown;

    public bool IsOnCooldown => isOnCooldown;

    private void Update()
    {
#if UNITY_EDITOR
        if (useTestKeyInEditor &&
            testKey != KeyCode.None &&
            Input.GetKeyDown(testKey))
        {
            TestCooldownNow();
        }
#endif
    }

    // Connect the cooldown to the coloured layer above the grey icon.
    public void Configure(
        PerkDefinition perk,
        int tier,
        Image radialImage)
    {
        StopCurrentCooldown();

        radialPerkImage = radialImage;

        if (radialPerkImage == null)
        {
            Debug.LogError(
                "PerkCooldown: No radial Perk Image was passed from PerkSlotUI.",
                this
            );

            cooldownDuration = 0f;
            return;
        }

        bool cooldownUnlocked =
            perk != null &&
            (
                (perk.EffectType == PerkEffectType.DraftDodger && tier >= 1) ||
                (perk.EffectType == PerkEffectType.HairOfTheDog && tier >= 2) ||
                (perk.EffectType == PerkEffectType.BloodyMary && tier >= 1) ||
                (perk.EffectType == PerkEffectType.TequilaSunrise && tier >= 1) ||
                (perk.EffectType == PerkEffectType.MindEraser && tier >= 1) ||
                (perk.EffectType == PerkEffectType.TheBouncer && tier >= 2)
            );

        float configuredDuration = perk != null
            ? perk.CooldownDuration
            : 0f;

        if (PerkSystemManager.Instance != null && perk != null)
        {
            configuredDuration =
                PerkSystemManager.Instance.GetPerkCooldownDuration(
                    perk.EffectType,
                    configuredDuration
                );
        }

        cooldownDuration = cooldownUnlocked
            ? Mathf.Max(0f, configuredDuration)
            : 0f;

        ApplyFillSettings();

        radialPerkImage.fillAmount = 1f;
        radialPerkImage.enabled = perk != null;
        radialPerkImage.raycastTarget = false;
    }

    private void ApplyFillSettings()
    {
        if (radialPerkImage == null)
            return;

        radialPerkImage.type = Image.Type.Filled;
        radialPerkImage.fillMethod = Image.FillMethod.Radial360;
        radialPerkImage.fillOrigin = (int)fillOrigin;
        radialPerkImage.fillClockwise = !invertFillDirection;
        radialPerkImage.raycastTarget = false;
    }

    // PERK ACTIVATION
    // Start the visual countdown when the equipped effect activates.
    public void ActivatePerk()
    {
        StartCooldown(cooldownDuration);
    }

    public void ActivatePerk(float durationOverride)
    {
        StartCooldown(Mathf.Max(0f, durationOverride));
    }

    [ContextMenu("Test Cooldown Now")]
    public void TestCooldownNow()
    {
        StartCooldown(Mathf.Max(0.1f, testCooldownDuration));
    }

    // Handle instant recovery separately so a zero duration never starts a timed fill.
    private void StartCooldown(float duration)
    {
        if (isOnCooldown)
            return;

        if (radialPerkImage == null)
        {
            Debug.LogError(
                "PerkCooldown: Radial image has not been configured.",
                this
            );
            return;
        }

        if (duration <= 0f)
        {
            Debug.LogWarning(
                "PerkCooldown: No cooldown duration is configured.",
                this
            );
            return;
        }

        StopCurrentCooldown();

        ApplyFillSettings();

        radialPerkImage.enabled = true;
        radialPerkImage.fillAmount = 0f;

        isOnCooldown = true;

        cooldownRoutine = StartCoroutine(CooldownRoutine(duration));
    }

    // Update the radial fill while keeping the icon visible.
    private IEnumerator CooldownRoutine(float duration)
    {
        float elapsedTime = 0f;

        while (elapsedTime < duration)
        {
            elapsedTime += Time.deltaTime;

            radialPerkImage.fillAmount =
                Mathf.Clamp01(elapsedTime / duration);

            yield return null;
        }

        radialPerkImage.fillAmount = 1f;
        radialPerkImage.enabled = true;

        isOnCooldown = false;
        cooldownRoutine = null;
    }

    // Stop the previous timer before starting another.
    private void StopCurrentCooldown()
    {
        if (cooldownRoutine != null)
        {
            StopCoroutine(cooldownRoutine);
            cooldownRoutine = null;
        }

        isOnCooldown = false;
    }

    // Stop the running timer when the slot leaves the HUD.
    private void OnDisable()
    {
        StopCurrentCooldown();

        if (radialPerkImage != null)
            radialPerkImage.fillAmount = 1f;
    }
}