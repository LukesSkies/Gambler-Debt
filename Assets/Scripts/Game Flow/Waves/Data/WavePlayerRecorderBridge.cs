/// Reports changes in player health, points and movement to the wave recorder.
/// Each player needs a separate bridge. The recorder receives changes since the last sample and a player
/// ID.

using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class WavePlayerRecorderBridge : MonoBehaviour
{
    [Header("Player identity")]
    [Tooltip("Leave at -1 to use PlayerInput.playerIndex, then the NewPlayerN name, then 0.")]
    [SerializeField] private int playerId = -1;

    [Header("Movement sampling")]
    [Tooltip("Horizontal velocity above this value counts as actual movement.")]
    [SerializeField, Min(0f)] private float movementSpeedThreshold = 0.1f;

    private PlayerMove playerMove;
    private PlayerHP playerHealth;
    private Points points;
    private Rigidbody body;
    private WavePerformanceRecorder recorder;

    private float previousHealth;
    private int previousPoints;
    private bool initialized;
    private int resolvedPlayerId;

    public int PlayerId => resolvedPlayerId;

    private void Awake()
    {
        CacheReferences();
    }

    private void Start()
    {
        Initialize();
    }

    // Use current health and points as the starting values.
    public void Initialize()
    {
        CacheReferences();

        if (playerHealth != null)
            previousHealth = playerHealth.Health;

        if (points != null)
            previousPoints = points.Money;

        recorder = WavePerformanceRecorder.Instance;
        resolvedPlayerId = ResolvePlayerId();
        initialized = true;
    }

    // Count health lost and points gained since the previous frame.
    private void Update()
    {
        if (!initialized)
            Initialize();

        if (recorder == null)
            recorder = WavePerformanceRecorder.Instance;

        if (playerHealth != null)
        {
            float currentHealth = playerHealth.Health;
            float healthLost = previousHealth - currentHealth;

            if (healthLost > 0f && recorder != null)
                recorder.RecordDamageTaken(healthLost);

            previousHealth = currentHealth;
        }

        if (points != null)
        {
            int currentPoints = points.Money;
            int pointsGained = currentPoints - previousPoints;

            if (pointsGained > 0 && recorder != null)
                recorder.RecordPointsEarned(pointsGained);

            previousPoints = currentPoints;
        }

        if (recorder != null && playerMove != null)
        {
            bool isMoving = IsActuallyMoving();
            // Include stationary frames so the movement percentage covers the whole wave.
            recorder.RecordMovement(isMoving, Time.deltaTime);
        }
    }

    // Locate the health, points and movement components used for this player's samples.
    private void CacheReferences()
    {
        if (playerMove == null)
            playerMove = GetComponent<PlayerMove>();

        if (playerHealth == null)
            playerHealth = GetComponent<PlayerHP>();

        if (points == null)
            points = GetComponent<Points>();

        if (body == null)
            body = GetComponent<Rigidbody>();
    }

    // Use horizontal speed so jumping in place does not count as travel.
    private bool IsActuallyMoving()
    {
        if (body == null)
            return false;

        Vector3 horizontalVelocity = body.linearVelocity;
        horizontalVelocity.y = 0f;
        return horizontalVelocity.magnitude > movementSpeedThreshold;
    }

    // Find a consistent player number for the recorded events.
    private int ResolvePlayerId()
    {
        if (playerId >= 0)
            return playerId;

        PlayerInput input = GetComponent<PlayerInput>();
        if (input != null && input.playerIndex >= 0)
            return input.playerIndex;

        const string playerPrefix = "NewPlayer";
        if (gameObject.name.StartsWith(playerPrefix) &&
            int.TryParse(gameObject.name.Substring(playerPrefix.Length), out int parsedId))
        {
            return parsedId;
        }

        return 0;
    }
}
