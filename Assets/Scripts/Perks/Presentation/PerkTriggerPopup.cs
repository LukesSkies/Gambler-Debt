/// Briefly shows a perk icon on the HUD when its effect activates.
/// PerkSystemManager supplies the sprite. The display duration and fade control how long it stays on
/// screen.

using System.Collections;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasGroup))]
public class PerkTriggerPopup : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private Image popupImage;
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("Timing")]
    [Min(0f)][SerializeField] private float fadeInDuration = 0.15f;
    [Min(0f)][SerializeField] private float holdDuration = 1.1f;
    [Min(0f)][SerializeField] private float fadeOutDuration = 0.25f;

    private Coroutine displayRoutine;

    private void Awake()
    {
        if (popupImage == null)
            popupImage = GetComponentInChildren<Image>(true);

        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();

        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();

        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        if (popupImage != null)
        {
            popupImage.preserveAspect = true;
            popupImage.raycastTarget = false;
            popupImage.enabled = false;
        }
    }

    // Replace the previous notification and restart its display time for the latest effect.
    public void Show(Sprite sprite)
    {
        if (popupImage == null)
            popupImage = GetComponentInChildren<Image>(true);
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();

        if (sprite == null || popupImage == null || canvasGroup == null)
            return;

        if (displayRoutine != null)
            StopCoroutine(displayRoutine);

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        popupImage.sprite = sprite;
        popupImage.enabled = true;
        canvasGroup.alpha = 0f;
        displayRoutine = StartCoroutine(DisplayRoutine());
    }

    // Keep the icon visible for a moment before fading it out.
    private IEnumerator DisplayRoutine()
    {
        yield return Fade(0f, 1f, fadeInDuration);

        float holdTimer = 0f;
        while (holdTimer < holdDuration)
        {
            holdTimer += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return Fade(1f, 0f, fadeOutDuration);

        if (popupImage != null)
            popupImage.enabled = false;

        displayRoutine = null;
        gameObject.SetActive(false);
    }

    private IEnumerator Fade(float from, float to, float duration)
    {
        if (duration <= 0f)
        {
            canvasGroup.alpha = to;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            canvasGroup.alpha = Mathf.Lerp(from, to, t);
            yield return null;
        }

        canvasGroup.alpha = to;
    }
}
