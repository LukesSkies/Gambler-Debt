/// Manages the round counter, starting HUD and enemy counts for the older round system.
/// NewRound prepares ZombieSpawner directly. WaveManager controls progression in scenes using adaptive
/// waves.

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RoundSystem : MonoBehaviour
{
    private static RoundSystem _instance;

    public static RoundSystem Instance
    {
        get
        {
            if (_instance == null)
                Debug.LogError("Need Round System in the scene :(");
            return _instance;
        }
    }

    [Header("HUD")]
    [SerializeField] private List<GameObject> _hudUI;
    [SerializeField] private Animation _blackScreenFadeIn;
    [SerializeField] private Animation _hudFadeIn;
    [SerializeField] private TextMeshProUGUI _roundText;

    [Header("Round Counter Interaction")]
    [SerializeField] private Button _roundCounterButton;
    [Min(0)][SerializeField] private int pointsForStartingNextRound = 2500;
    [SerializeField] private Points _playerPoints;

    private bool _hudFadeInTrigger;

    [Header("Zombie Values")]
    [SerializeField] public float ZombieSpawnRate;
    [SerializeField] public float WalkingZombieSpeed;
    [SerializeField] public float JoggingZombieSpeed;
    [SerializeField] public float RunningZombieSpeed;
    public float ZombieCount;
    private int _highRoundZombieSpawnRateChange;

    private int[] _soloLowRound = { 6, 8, 13, 18, 24, 27, 28, 28, 29, 33, 34, 36, 39, 41, 44, 47, 50, 53, 56 };
    private int[] _duoLowRound = { 7, 9, 15, 21, 27, 31, 32, 33, 34, 42, 45, 49, 54, 59, 64, 70, 76, 82, 89 };
    private int[] _trioLowRound = { 11, 14, 23, 32, 41, 47, 48, 50, 51, 62, 68, 74, 81, 89, 97, 105, 114, 123, 133 };
    private int[] _squadLowRound = { 14, 18, 30, 42, 54, 62, 64, 66, 68, 83, 91, 99, 108, 118, 129, 140, 152, 164, 178 };
    private int[] _amountOfRunningZombies = { 0, 0, 0, 0, 8, 17, 25, 28 };
    private int[] _amountOfJoggingZombies = { 0, 0, 2, 11, 14, 9, 3, 0 };
    private int[] _amountOfWalkingZombies = { 6, 8, 11, 7, 2, 1, 0 };

    public int[] MaxZombieCount = { 24, 30, 36, 42 };
    private float[] _zombieSpawnRateLowRound = { 2, 1.9f, 1.8f, 1.7f, 1.65f, 1.55f, 1.45f, 1.40f, 1.35f, 1.25f };

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Debug.LogError("There is more than one RoundSystem in the scene.", this);
            enabled = false;
            return;
        }

        _instance = this;
        _hudFadeInTrigger = false;

        if (_roundCounterButton == null && _roundText != null)
            _roundCounterButton = _roundText.GetComponent<Button>();
    }

    // Connect the round counter button and cache the HUD elements for the opening fade.
    private void Start()
    {
        if (GameManager.Instance == null)
            return;

        ZombieCount = GetZombieCount(GameManager.Instance.PlayerCount, 1);
        ZombieSpawnRate = GetZombieSpawnRate(1);

        if (_playerPoints == null)
            _playerPoints = FindFirstObjectByType<Points>();

        if (_roundCounterButton != null)
            _roundCounterButton.onClick.AddListener(StartNextRoundFromCounter);
        else
            Debug.LogWarning("RoundSystem has no Round Counter Button assigned.", this);

        if (_hudUI != null)
        {
            foreach (GameObject hudUI in _hudUI)
            {
                if (hudUI == null)
                    continue;

                if (hudUI.TryGetComponent<Image>(out Image uiImage))
                {
                    Color tempColour = uiImage.color;
                    tempColour.a = 0f;
                    uiImage.color = tempColour;
                }
                else if (hudUI.TryGetComponent<TextMeshProUGUI>(out TextMeshProUGUI uiText))
                {
                    Color tempColourText = uiText.color;
                    tempColourText.a = 0f;
                    uiText.color = tempColourText;
                }
            }
        }

        if (_roundText != null)
            _roundText.text = GameManager.Instance.Round.ToString();
    }

    private void Update()
    {
        if (_blackScreenFadeIn != null && !_blackScreenFadeIn.isPlaying && !_hudFadeInTrigger)
        {
            _hudFadeInTrigger = true;
            if (_hudFadeIn != null)
                _hudFadeIn.Play();
        }
    }

    private void OnDestroy()
    {
        if (_roundCounterButton != null)
            _roundCounterButton.onClick.RemoveListener(StartNextRoundFromCounter);

        if (_instance == this)
            _instance = null;
    }

    // ROUND POPULATION
    // Use the table for the current team size through round 19, then calculate later populations.
    public int GetZombieCount(int playerCount, int round)
    {
        round = Mathf.Max(1, round);

        switch (playerCount)
        {
            case 1:
                if (round < 20) return _soloLowRound[round - 1];
                return Convert.ToInt32(Mathf.Round((float)(0.09f * round * round - 0.0029 * round + 23.958)));

            case 2:
                if (round < 20) return _duoLowRound[round - 1];
                return Convert.ToInt32(Mathf.Round((float)(0.1882f * round * round - 0.4313f * round + 29.212)));

            case 3:
                if (round < 20) return _trioLowRound[round - 1];
                return Convert.ToInt32(Mathf.Round((float)(0.2637f * round * round - 0.1802f * round + 35.015f)));

            case 4:
                if (round < 20) return _squadLowRound[round - 1];
                return Convert.ToInt32(Mathf.Round((float)(0.35714f * round * round - 0.0714f * round + 50.4286)));

            default:
                return 0;
        }
    }

    // Choose the interval for the current round range and apply the late-round adjustments.
    private float GetZombieSpawnRate(int round)
    {
        if (round <= 10)
            return _zombieSpawnRateLowRound[Mathf.Max(0, round - 1)];

        if (round <= 20)
            return ZombieSpawnRate - 0.05f;

        _highRoundZombieSpawnRateChange++;
        if (_highRoundZombieSpawnRateChange == 3)
        {
            _highRoundZombieSpawnRateChange = 0;
            return Mathf.Max(ZombieSpawnRate - 0.05f, 0.1f);
        }

        return ZombieSpawnRate;
    }

    // Split the round population into walking, jogging and running enemies.
    private int GetWalkingZombieAmount(int round)
    {
        if (round < 7)
            return _amountOfWalkingZombies[round - 1];

        return _amountOfWalkingZombies[6];
    }

    private int GetJoggingZombieAmount(int round)
    {
        if (round < 8)
            return _amountOfJoggingZombies[round - 1];

        return _amountOfJoggingZombies[7];
    }

    private int GetRunningZombieAmount(int round)
    {
        if (round < 9)
            return _amountOfRunningZombies[round - 1];

        return ZombieSpawner.Instance.RoundZombieCount;
    }

    // ROUND ADVANCEMENT
    // Ignore clicks while dead and award the configured bonus for starting a round manually.
    public void StartNextRoundFromCounter()
    {
        if (GameManager.Instance == null || GameManager.Instance.PlayerDead)
            return;

        NewRound();

        if (_playerPoints == null)
            _playerPoints = FindFirstObjectByType<Points>();

        if (_playerPoints != null && pointsForStartingNextRound > 0)
            _playerPoints.AddPoints(pointsForStartingNextRound);
    }

    // Advance the counter, notify grenade inventories and reset the enemy quotas for ZombieSpawner.
    public void NewRound()
    {
        if (GameManager.Instance == null || ZombieSpawner.Instance == null)
            return;

        GameManager.Instance.Round++;

        if (_roundText != null)
            _roundText.text = GameManager.Instance.Round.ToString();

        int round = GameManager.Instance.Round;
        GrenadeInventory.NotifyAllPlayersRoundStarted(round);
        ZombieSpawner.Instance.RoundZombieCount = GetZombieCount(GameManager.Instance.PlayerCount, round);
        ZombieSpawner.Instance.RoundZombieWalkingCount = GetWalkingZombieAmount(round);
        ZombieSpawner.Instance.RoundZombieJoggingCount = GetJoggingZombieAmount(round);
        ZombieSpawner.Instance.RoundZombieRunningCount = GetRunningZombieAmount(round);

        ZombieSpawnRate = GetZombieSpawnRate(round);
        GameManager.Instance.ZombieHealth = GameManager.Instance.GetZombieHealth(round);

        ZombieSpawner.Instance.CurrentJoggingZombieCount = 0;
        ZombieSpawner.Instance.CurrentWalkingZombieCount = 0;
        ZombieSpawner.Instance.CurrentRunningZombieCount = 0;
    }
}