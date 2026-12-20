using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class PlayerPortraitHUD : MonoBehaviour
{
    [SerializeField] private PlayerHP player;
    [SerializeField] private CharacterIconSet character;
    private Image portrait;
    private Sprite originalSprite;

    private void Awake()
    {
        portrait = GetComponent<Image>();
        originalSprite = portrait.sprite;
    }

    private void OnEnable()
    {
        Refresh();
    }

    // Called by the spawn system with the actual player and selected character.
    public void Bind(PlayerHP owner, CharacterIconSet icons)
    {
        player = owner;
        character = icons;
        Refresh();
    }

    private void LateUpdate()
    {
        Refresh();
    }

    private void Refresh()
    {
        if (portrait == null)
            return;

        Sprite next = character != null ? character.GetIcon(player) : null;
        if (next == null)
            next = originalSprite;

        if (portrait.sprite != next)
            portrait.sprite = next;
    }
}