/// Tracks one player's grenade supply, capacity upgrades and round refills.
/// Grenade spends charges, GrenadeSupplyStation sells refills and GrenadeChargeUI listens for changes.

using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class GrenadeInventory : MonoBehaviour
{
    [Header("Starting Inventory")]
    [SerializeField, Min(0)] private int startingCharges = 2;
    [SerializeField, Min(1)] private int standardMaximumCharges = 2;
    [SerializeField, Min(1)] private int upgradedMaximumCharges = 4;

    [Header("Runtime State (Debug)")]
    [SerializeField, Min(0)] private int currentCharges;
    [SerializeField, Min(0)] private int maximumCharges;
    [Tooltip("Unlocked by the first grenade wall-buy purchase. The upgrade lasts until a new run starts.")]
    [SerializeField] private bool fourChargeUpgradePurchased;
    [SerializeField] private int lastProcessedRound;

    private bool initialized;

    public event Action<int, int> ChargesChanged;

    public int CurrentCharges { get { EnsureInitialized(); return currentCharges; } }
    public int MaximumCharges { get { EnsureInitialized(); return maximumCharges; } }
    public int WallBuyTargetCapacity => Mathf.Max(standardMaximumCharges, upgradedMaximumCharges);
    public bool HasCapacityUpgrade { get { EnsureInitialized(); return fourChargeUpgradePurchased; } }
    public bool IsFull => CurrentCharges >= MaximumCharges;

    public bool CanPurchaseWallBuyRefill
    {
        get
        {
            EnsureInitialized();
            return currentCharges < WallBuyTargetCapacity;
        }
    }

    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnValidate()
    {
        standardMaximumCharges = Mathf.Max(1, standardMaximumCharges);
        upgradedMaximumCharges = Mathf.Max(standardMaximumCharges, upgradedMaximumCharges);
        startingCharges = Mathf.Clamp(startingCharges, 0, standardMaximumCharges);
        currentCharges = Mathf.Max(0, currentCharges);
        maximumCharges = Mathf.Max(0, maximumCharges);
    }

    private void EnsureInitialized()
    {
        if (initialized)
            return;

        maximumCharges = Mathf.Max(1, standardMaximumCharges);
        currentCharges = Mathf.Clamp(startingCharges, 0, maximumCharges);

        GameManager manager = FindFirstObjectByType<GameManager>();
        lastProcessedRound = manager != null ? Mathf.Max(0, manager.Round) : 0;
        fourChargeUpgradePurchased = false;
        initialized = true;
        NotifyChargesChanged();
    }

    // GRENADE USE
    // Return false when empty so Grenade can cancel the cook before the fuse starts.
    public bool TryConsumeCharge()
    {
        EnsureInitialized();

        if (currentCharges <= 0)
            return false;

        currentCharges--;
        NotifyChargesChanged();
        return true;
    }

    public void RefundCharge()
    {
        TryRefundCharge();
    }

    // Report success only if there was room to return a grenade.
    public bool TryRefundCharge()
    {
        EnsureInitialized();

        if (currentCharges >= maximumCharges)
            return false;

        currentCharges++;
        NotifyChargesChanged();
        return true;
    }

    // Restore one charge per elapsed round up to the unlocked limit.
    public void NotifyRoundStarted(int roundNumber)
    {
        EnsureInitialized();
        roundNumber = Mathf.Max(1, roundNumber);

        if (roundNumber <= lastProcessedRound)
            return;

        int roundsAdvanced = roundNumber - lastProcessedRound;
        currentCharges = Mathf.Min(maximumCharges, currentCharges + roundsAdvanced);
        lastProcessedRound = roundNumber;
        NotifyChargesChanged();
    }

    // The first purchase raises capacity to four. Later purchases refill it.
    public bool TryPurchaseWallBuyRefill()
    {
        EnsureInitialized();

        int targetCapacity = WallBuyTargetCapacity;
        if (currentCharges >= targetCapacity)
            return false;

        fourChargeUpgradePurchased = true;
        maximumCharges = targetCapacity;
        currentCharges = maximumCharges;
        NotifyChargesChanged();
        return true;
    }

    public bool PurchaseFourChargeCapacity()
    {
        return TryPurchaseWallBuyRefill();
    }

    // Restore the starting loadout for a new run.
    public void ResetForNewRun(int firstRound)
    {
        EnsureInitialized();
        fourChargeUpgradePurchased = false;
        maximumCharges = Mathf.Max(1, standardMaximumCharges);
        currentCharges = Mathf.Clamp(startingCharges, 0, maximumCharges);
        lastProcessedRound = Mathf.Max(0, firstRound - 1);
        NotifyChargesChanged();
    }

    // Pass the round number to each inventory so repeated notifications cannot stack refills.
    public static void NotifyAllPlayersRoundStarted(int roundNumber)
    {
        GrenadeInventory[] inventories = FindObjectsByType<GrenadeInventory>(FindObjectsSortMode.None);
        for (int i = 0; i < inventories.Length; i++)
        {
            if (inventories[i] != null)
                inventories[i].NotifyRoundStarted(roundNumber);
        }
    }

    public static void ResetAllForNewRun(int firstRound)
    {
        GrenadeInventory[] inventories = FindObjectsByType<GrenadeInventory>(FindObjectsSortMode.None);
        for (int i = 0; i < inventories.Length; i++)
        {
            if (inventories[i] != null)
                inventories[i].ResetForNewRun(firstRound);
        }
    }

    // Tell the HUD when the available count or capacity changes.
    private void NotifyChargesChanged()
    {
        ChargesChanged?.Invoke(currentCharges, maximumCharges);
    }
}