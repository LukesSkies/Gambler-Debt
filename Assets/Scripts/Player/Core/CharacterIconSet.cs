using UnityEngine;

[CreateAssetMenu(fileName = "CharacterIcons", menuName = "Gamblers Debt/Character Icon Set")]
public sealed class CharacterIconSet : ScriptableObject
{
    [SerializeField] private Sprite baseIcon;
    [SerializeField] private Sprite killStreakIcon;
    [SerializeField] private Sprite criticalHealthIcon;

    public Sprite GetIcon(PlayerHP player)
    {
        if (player != null && player.IsCriticalHealth)
            return criticalHealthIcon != null ? criticalHealthIcon : baseIcon;

        if (player != null && player.IsOnKillStreak && killStreakIcon != null)
            return killStreakIcon;

        return baseIcon;
    }
}