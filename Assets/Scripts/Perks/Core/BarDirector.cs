/// Displays the perks on offer at one bar and keeps its purchase slots in sync.
/// PerkSystemManager picks the offers. This bar passes them to its three PerkInteraction stations.

using UnityEngine;

public class BarDirector : MonoBehaviour
{
    [Header("Bar Definition")]
    [SerializeField] private PerkBarDefinition barDefinition;

    [Header("Physical Offer Stations")]
    [SerializeField] private PerkInteraction[] offerStations = new PerkInteraction[3];

    [Header("Bar Access")]
    [SerializeField] private bool barOpenAtStart = true;

    private PerkSystemManager manager;
    private PerkDefinition[] currentOffers = new PerkDefinition[3];
    private bool isBarOpen;

    public PerkBarDefinition Definition => barDefinition;
    public PerkDefinition[] CurrentOffers => currentOffers;
    public bool IsBarOpen => isBarOpen;

    // Connect each station to the manager and copy the bar's starting open state.
    public void Initialize(PerkSystemManager systemManager)
    {
        manager = systemManager;
        isBarOpen = barOpenAtStart;

        if (barDefinition == null)
        {
            Debug.LogError(name + " is missing its PerkBarDefinition.", this);
            return;
        }

        if (offerStations == null || offerStations.Length != 3)
            Debug.LogWarning(name + " should have exactly three offer stations.", this);

        if (offerStations == null)
            return;

        for (int i = 0; i < offerStations.Length; i++)
        {
            PerkInteraction station = offerStations[i];
            if (station == null)
            {
                Debug.LogWarning(name + " has a missing offer station at index " + i + ".", this);
                continue;
            }

            station.Initialize(manager, this, isBarOpen);
        }
    }

    // Give each display slot its current offer.
    public void SetOffers(PerkDefinition[] offers)
    {
        int stationCount = offerStations != null ? offerStations.Length : 0;
        currentOffers = new PerkDefinition[stationCount];

        for (int i = 0; i < stationCount; i++)
        {
            PerkDefinition perk = offers != null && i < offers.Length ? offers[i] : null;
            currentOffers[i] = perk;

            if (offerStations[i] != null)
                offerStations[i].SetOffer(perk);
        }
    }

    // Clear only the station that sold the perk. The other offers stay available.
    public void NotifyOfferPurchased(PerkInteraction station)
    {
        if (station == null || offerStations == null)
            return;

        for (int i = 0; i < offerStations.Length; i++)
        {
            if (offerStations[i] != station)
                continue;

            currentOffers[i] = null;
            station.ClearOffer();
            return;
        }
    }

    // Change access to every station without rolling a new selection.
    public void SetBarOpen(bool open)
    {
        isBarOpen = open;

        if (offerStations == null)
            return;

        foreach (PerkInteraction station in offerStations)
        {
            if (station != null)
                station.SetBarOpen(isBarOpen);
        }
    }

    public void RefreshVisuals()
    {
        if (offerStations == null)
            return;

        foreach (PerkInteraction station in offerStations)
        {
            if (station != null)
                station.RefreshVisuals();
        }
    }
}