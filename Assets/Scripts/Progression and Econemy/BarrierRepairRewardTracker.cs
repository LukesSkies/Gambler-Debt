/// Limits how many points each player can earn from repairs in one round.
/// EnemySpawner reports the percentage restored. The return value is the payment after the cap.

using System.Collections.Generic;
using UnityEngine;

public static class BarrierRepairRewardTracker
{
    private sealed class PlayerRoundEarnings
    {
        public int EarnedPoints;
    }

    private static readonly Dictionary<int, PlayerRoundEarnings> EarningsByPlayer =
        new Dictionary<int, PlayerRoundEarnings>();

    private static int _trackedRound = int.MinValue;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    // Clear previous earnings when Unity starts a new play session.
    private static void ResetStatics()
    {
        EarningsByPlayer.Clear();
        _trackedRound = int.MinValue;
    }

    // All barriers share the same allowance for each player.
    public static int AwardRepairPoints(Points playerPoints, int percentRestored)
    {
        if (playerPoints == null || percentRestored <= 0)
            return 0;

        int round = GameManager.Instance != null
            ? Mathf.Max(1, GameManager.Instance.Round)
            : 1;

        if (_trackedRound != round)
        {
            EarningsByPlayer.Clear();
            _trackedRound = round;
        }

        int cap = 40 + (50 * (round - 1));
        int playerId = playerPoints.GetInstanceID();

        if (!EarningsByPlayer.TryGetValue(playerId, out PlayerRoundEarnings earnings))
        {
            earnings = new PlayerRoundEarnings();
            EarningsByPlayer.Add(playerId, earnings);
        }

        int requestedPoints = percentRestored * 10;
        int remainingPoints = Mathf.Max(0, cap - earnings.EarnedPoints);
        int pointsToAward = Mathf.Min(requestedPoints, remainingPoints);

        if (pointsToAward <= 0)
            return 0;

        earnings.EarnedPoints += pointsToAward;
        playerPoints.AddPoints(pointsToAward);
        return pointsToAward;
    }

    // Treat an old round's balance as zero even before the first repair.
    public static int GetPointsEarnedThisRound(Points playerPoints)
    {
        if (playerPoints == null)
            return 0;

        int round = GameManager.Instance != null
            ? Mathf.Max(1, GameManager.Instance.Round)
            : 1;

        if (_trackedRound != round)
            return 0;

        return EarningsByPlayer.TryGetValue(
            playerPoints.GetInstanceID(),
            out PlayerRoundEarnings earnings)
            ? earnings.EarnedPoints
            : 0;
    }

    // ROUND LIMIT
    // Start at 40 points and raise the allowance by 50 each round.
    public static int GetCurrentRoundCap()
    {
        int round = GameManager.Instance != null
            ? Mathf.Max(1, GameManager.Instance.Round)
            : 1;

        return 40 + (50 * (round - 1));
    }
}
