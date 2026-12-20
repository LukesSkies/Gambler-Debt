/// Defines perk effects and the artwork and descriptions shown for each tier.
/// PerkSystemManager tracks ownership by EffectType. Keep the tier artwork and text in matching order.

using UnityEngine;

public enum PerkEffectType
{
    None = 0,
    SixPack = 1,

    // Keep this value reserved so old assets retain their effect numbers.
    [InspectorName("Legacy - Reassign This Perk")]
    LegacyUnused = 2,

    BottomShelf = 3,
    FastLane = 4,
    DraftDodger = 5,
    HairOfTheDog = 6,
    AgileEel = 7,
    ArmedAndDangerous = 8,
    TequilaSunrise = 9,
    MindEraser = 10,
    TheBouncer = 11,
    BloodyMary = 12,
    TheMixer = 13
}

[CreateAssetMenu(fileName = "New Perk", menuName = "Perks/Perk Definition")]
public class PerkDefinition : ScriptableObject
{
    [Header("Perk Information")]
    [SerializeField] private string perkName;

    [Header("3D World Visual")]
    [Tooltip("The actual 3D drink prefab spawned at the physical bar station.")]
    [SerializeField] private GameObject worldPrefab;

    [Header("Gameplay Effect")]
    [SerializeField] private PerkEffectType effectType;

    [Header("HUD Tier Images")]
    [Tooltip("Optional icons used only by the player's equipped perk HUD.")]
    [SerializeField] private Sprite[] tierSprites = new Sprite[3];

    [Header("Trigger Popup Image")]
    [Tooltip("Image shown briefly when this perk triggers. If empty, the current tier HUD sprite is used.")]
    [SerializeField] private Sprite triggerPopupSprite;

    [Header("Inspect Display")]
    [Tooltip("Optional artwork for a separate inspection popup. Not used by the 3D drink station.")]
    [SerializeField] private Sprite inspectSprite;

    [Min(0.1f)]
    [SerializeField] private float inspectScale = 1f;

    [Header("Cooldown")]
    [Tooltip("Only used for perks that display an activation cooldown. Passive perks can leave this at 0.")]
    [Min(0f)]
    [SerializeField] private float cooldownDuration = 0f;

    [Header("Descriptions")]
    [TextArea(2, 5)]
    [SerializeField] private string[] tierDescriptions = new string[3];

    public string PerkName =>
        string.IsNullOrWhiteSpace(perkName) ? name : perkName;

    public GameObject WorldPrefab => worldPrefab;
    public PerkEffectType EffectType => effectType;
    public Sprite InspectSprite => inspectSprite;
    public Sprite TriggerPopupSprite => triggerPopupSprite;
    public float InspectScale => inspectScale;
    public float CooldownDuration => cooldownDuration;

    // TIER DISPLAY
    // Convert the tier to an array index and use the nearest available sprite.
    public Sprite GetTierSprite(int tier)
    {
        if (tierSprites == null || tierSprites.Length == 0)
            return null;

        int index = Mathf.Clamp(tier - 1, 0, tierSprites.Length - 1);
        return tierSprites[index];
    }

    // Return empty text when the asset has no descriptions.
    public string GetTierDescription(int tier)
    {
        if (tierDescriptions == null || tierDescriptions.Length == 0)
            return string.Empty;

        int index = Mathf.Clamp(tier - 1, 0, tierDescriptions.Length - 1);
        return tierDescriptions[index];
    }
}