/// Starts waves, waits for the last enemy to die and schedules the next wave.
/// WaveDirector builds the plan, WaveSpawner places the enemies and WavePerformanceRecorder reports the
/// result.

using System.Collections;
using TMPro;
using UnityEngine;

[DefaultExecutionOrder(-10000)]
[DisallowMultipleComponent]
public sealed class WaveManager : MonoBehaviour
{
    public static WaveManager Instance { get; private set; }

    private enum WaveState
    {
        WaitingToStart,
        Active,
        Intermission,
        Stopped
    }

    [Header("Manager references")]
    [SerializeField] private WaveDirector waveDirector;
    [SerializeField] private WaveSpawner waveSpawner;
    [SerializeField] private WavePerformanceRecorder recorder;
    [SerializeField] private TempoDirector tempoDirector;
    [SerializeField] private GameManager gameManager;
    [SerializeField] private RoundSystem roundSystem;

    [Header("Start settings")]
    [SerializeField] private bool startFirstWaveAutomatically = true;
    [SerializeField, Min(1)] private int startingRound = 1;
    [SerializeField, Range(1, 4)] private int fallbackPlayerCount = 1;
    [SerializeField, Min(0f)] private float fallbackIntermissionSeconds = 12f;
    [SerializeField] private bool resetTempoWhenStartingANewRun = true;

    [Header("Runtime debug")]
    [SerializeField] private int currentRound;
    [SerializeField] private int currentPlayerCount = 1;
    [SerializeField] private float lastIntermissionUsed;
    [SerializeField] private bool waveActive;

    private WaveState state = WaveState.WaitingToStart;
    private Coroutine intermissionCoroutine;
    private Coroutine completionCoroutine;
    private bool runInitialized;

    public int CurrentRound => currentRound;
    public int CurrentPlayerCount => currentPlayerCount;
    public bool WaveActive => waveActive;
    public float LastIntermissionUsed => lastIntermissionUsed;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Multiple WaveManager instances detected. Destroying duplicate.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        FindReferences();
    }

    // Wait one frame for scene setup, then connect player recorders and verify required wave components.
    private IEnumerator Start()
    {
        yield return null;

        FindReferences();
        AttachPlayerBridges();

        if (gameManager == null || waveDirector == null || waveSpawner == null || recorder == null)
        {
            Debug.LogError(
                "WaveManager cannot start. Required references are GameManager, WaveDirector, WaveSpawner and WavePerformanceRecorder.",
                this);
            state = WaveState.Stopped;
            yield break;
        }

        if (tempoDirector == null)
            tempoDirector = FindFirstObjectByType<TempoDirector>();

        waveSpawner.ConfigureDirectors(waveDirector, tempoDirector);

        waveSpawner.TakeOverLegacySpawner();

        if (startFirstWaveAutomatically)
            StartWave(Mathf.Max(1, startingRound));
        else
            state = WaveState.WaitingToStart;
    }

    // Wait until the spawner reports the wave clear before scheduling the final recording pass.
    private void Update()
    {
        if (state == WaveState.Active && waveActive && waveSpawner != null &&
            waveSpawner.IsWaveCleared && completionCoroutine == null)
        {
            completionCoroutine = StartCoroutine(CompleteAfterDestroyCallbacks());
        }
    }

    private void OnDestroy()
    {
        if (intermissionCoroutine != null)
            StopCoroutine(intermissionCoroutine);

        if (completionCoroutine != null)
            StopCoroutine(completionCoroutine);

        if (Instance == this)
            Instance = null;
    }

    // RUN START
    // Ignore repeated start requests while a wave or its intermission is active.
    public void StartFirstWave()
    {
        if (state == WaveState.Active || state == WaveState.Intermission)
            return;

        StartWave(Mathf.Max(1, startingRound));
    }

    // Cancel pending transitions and prevent the spawner from adding more enemies.
    public void StopWaveProgression()
    {
        if (intermissionCoroutine != null)
        {
            StopCoroutine(intermissionCoroutine);
            intermissionCoroutine = null;
        }

        if (completionCoroutine != null)
        {
            StopCoroutine(completionCoroutine);
            completionCoroutine = null;
        }

        if (waveSpawner != null)
            waveSpawner.StopWave();

        waveActive = false;
        state = WaveState.Stopped;
    }

    // Prepare the wave settings and recorder before spawning enemies.
    private void StartWave(int roundNumber)
    {
        FindReferences();

        if (waveDirector == null || waveSpawner == null || recorder == null || gameManager == null)
        {
            Debug.LogError("WaveManager is missing a required reference and cannot start a wave.", this);
            state = WaveState.Stopped;
            return;
        }

        InitializeRunIfNeeded();

        currentPlayerCount = ResolvePlayerCount();
        currentRound = Mathf.Max(1, roundNumber);

        gameManager.Round = currentRound;

        waveSpawner.ConfigureDirectors(waveDirector, tempoDirector);
        WaveConfiguration configuration = waveDirector.PreviewWave(currentRound, currentPlayerCount);
        if (configuration == null)
        {
            Debug.LogError("WaveDirector returned a null WaveConfiguration.", this);
            state = WaveState.Stopped;
            return;
        }

        PrepareGameManagerHealthForRound(configuration);
        AttachPlayerBridges();

        if (roundSystem != null)
        {
            roundSystem.ZombieCount = configuration.totalDemonCount;
            roundSystem.ZombieSpawnRate = configuration.spawnInterval;
        }

        if (!waveSpawner.BeginWave(configuration))
        {
            state = WaveState.Stopped;
            return;
        }

        recorder.BeginWave(configuration);

        waveActive = true;
        state = WaveState.Active;
    }

    // Wait for enemy destruction callbacks so the last kill counts.
    private IEnumerator CompleteAfterDestroyCallbacks()
    {
        yield return new WaitForEndOfFrame();
        yield return null;
        completionCoroutine = null;

        if (state == WaveState.Active && waveActive && waveSpawner != null && waveSpawner.IsWaveCleared)
            CompleteCurrentWave();
    }

    // Finish recording before calculating the next break.
    private void CompleteCurrentWave()
    {
        if (!waveActive || state != WaveState.Active)
            return;

        RaycastGun.ResetAllBloodReloadedMagazinesAtWaveEnd();

        waveActive = false;
        state = WaveState.Intermission;
        waveSpawner.StopWave();

        recorder.EndWave();

        float intermission = tempoDirector != null
            ? tempoDirector.NextIntermissionSeconds
            : fallbackIntermissionSeconds;

        lastIntermissionUsed = Mathf.Max(0f, intermission);
        intermissionCoroutine = StartCoroutine(BeginNextWaveAfterIntermission(lastIntermissionUsed));

        Debug.Log(
            $"WaveManager cleared Round {currentRound}. Next wave in {lastIntermissionUsed:F1} seconds.",
            this);
    }

    // INTERMISSION
    // Wait for the calculated break and confirm progression is still active before starting again.
    private IEnumerator BeginNextWaveAfterIntermission(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        intermissionCoroutine = null;

        if (state != WaveState.Intermission)
            yield break;

        StartWave(currentRound + 1);
    }

    // PLAYER AND RUN SETUP
    // Use the current team size or the configured fallback, clamped to one through four.
    private int ResolvePlayerCount()
    {
        if (gameManager != null && gameManager.PlayerCount >= 1)
            return Mathf.Clamp(gameManager.PlayerCount, 1, 4);

        return Mathf.Clamp(fallbackPlayerCount, 1, 4);
    }

    // Apply new run resets once so later waves retain the team's learned performance.
    private void InitializeRunIfNeeded()
    {
        if (runInitialized)
            return;

        if (resetTempoWhenStartingANewRun && tempoDirector != null)
            tempoDirector.ResetForNewRun();

        runInitialized = true;
    }

    // Keep the shared enemy health value in sync with this round.
    private void PrepareGameManagerHealthForRound(WaveConfiguration configuration)
    {
        if (configuration == null || configuration.roundNumber <= 9)
            return;

        gameManager.ZombieHealth = Mathf.RoundToInt(configuration.baseDemonHealth / 1.1f);
    }

    // Connect each player to the wave recorder.
    private void AttachPlayerBridges()
    {
        PlayerHP[] players = FindObjectsByType<PlayerHP>(FindObjectsSortMode.None);
        foreach (PlayerHP player in players)
        {
            if (player == null)
                continue;

            WavePlayerRecorderBridge bridge = player.GetComponent<WavePlayerRecorderBridge>();
            if (bridge == null)
                bridge = player.gameObject.AddComponent<WavePlayerRecorderBridge>();

            bridge.Initialize();
        }
    }

    private void FindReferences()
    {
        if (gameManager == null)
            gameManager = FindFirstObjectByType<GameManager>();

        if (roundSystem == null)
            roundSystem = FindFirstObjectByType<RoundSystem>();

        if (waveDirector == null)
            waveDirector = FindFirstObjectByType<WaveDirector>();

        if (waveSpawner == null)
            waveSpawner = FindFirstObjectByType<WaveSpawner>();

        if (recorder == null)
            recorder = FindFirstObjectByType<WavePerformanceRecorder>();

        if (tempoDirector == null)
            tempoDirector = FindFirstObjectByType<TempoDirector>();
    }
}
