/// Defines a bar's name, icon and pool of available perks.
/// Assign this asset to BarDirector. PerkSystemManager chooses offers from the six perk slots here.

using UnityEngine;

[CreateAssetMenu(fileName = "New Perk Bar", menuName = "Perks/Perk Bar Definition")]
public class PerkBarDefinition : ScriptableObject
{
    [Header("Bar Information")]
    [SerializeField] private string barName;
    [SerializeField] private Sprite barSprite;

    [Header("Available Perks")]
    // Use distinct effects so each slot contributes a different choice to the bar.
    [SerializeField] private PerkDefinition[] perks = new PerkDefinition[6];

    public string BarName => barName;
    public Sprite BarSprite => barSprite;
    public PerkDefinition[] Perks => perks;
}
