/// Applies wave settings to an enemy and reports health loss and death to the recorder.
/// This bridge reads EnemyHealth after initialisation. It checks once more on destruction to catch a
/// final hit.

using System.Reflection;
using UnityEngine;

[DefaultExecutionOrder(10000)]
[DisallowMultipleComponent]
public sealed class WaveEnemyRecorderBridge : MonoBehaviour
{
    private static readonly FieldInfo EnemyHealthField = typeof(EnemyHealth).GetField(
        "_health",
        BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo SwipeDamageField = typeof(ZombieAttackCollider).GetField(
        "_zombieDamage",
        BindingFlags.Instance | BindingFlags.NonPublic);

    [Header("Kill attribution")]
    [Tooltip("The existing damage calls do not pass an attacker ID. For the current solo game this should remain 0.")]
    [SerializeField] private int killingPlayerId;

    private EnemyHealth enemyHealth;
    private WavePerformanceRecorder recorder;
    private float lastObservedHealth;
    private float configuredDemonHealth;
    private float configuredSwipeDamage = 50f;
    private bool hasConfiguration;
    private bool hasHealthBaseline;
    private bool killRecorded;
    private bool warnedAboutHealthField;

    private void Awake()
    {
        enemyHealth = GetComponent<EnemyHealth>();
        recorder = WavePerformanceRecorder.Instance;
    }

    private void Start()
    {
        ApplyConfiguredHealth();
        EstablishHealthBaseline();
        ApplySwipeDamage();
    }

    // Store the settings for this enemy's wave.
    public void Configure(float demonHealth, float swipeDamage, int creditedPlayerId = 0)
    {
        configuredDemonHealth = Mathf.Max(1f, demonHealth);
        configuredSwipeDamage = Mathf.Max(0f, swipeDamage);
        killingPlayerId = creditedPlayerId;
        hasConfiguration = true;

        if (enemyHealth == null)
            enemyHealth = GetComponent<EnemyHealth>();

        if (recorder == null)
            recorder = WavePerformanceRecorder.Instance;

        ApplySwipeDamage();
    }

    // Measure health after combat scripts have applied damage for the frame.
    private void LateUpdate()
    {
        if (!hasHealthBaseline)
            EstablishHealthBaseline();

        ObserveHealth();
    }

    // Record a lethal hit missed by the last frame without counting a previously reported kill twice.
    private void OnDestroy()
    {
        ObserveHealth();

        float currentHealth = ReadStoredHealth();
        if (hasHealthBaseline && currentHealth <= 0f && !killRecorded)
        {
            if (recorder == null)
                recorder = WavePerformanceRecorder.Instance;

            if (recorder != null)
                recorder.RecordKill(killingPlayerId);

            killRecorded = true;
        }
    }

    // Apply the planned wave health after EnemyHealth has assigned its starting value.
    private void ApplyConfiguredHealth()
    {
        if (!hasConfiguration || enemyHealth == null || EnemyHealthField == null)
            return;

        EnemyHealthField.SetValue(enemyHealth, configuredDemonHealth);
        enemyHealth.Health = configuredDemonHealth;
    }

    // Record starting health after the enemy has finished initialising.
    private void EstablishHealthBaseline()
    {
        if (enemyHealth == null)
            enemyHealth = GetComponent<EnemyHealth>();

        if (enemyHealth == null)
            return;

        float health = ReadStoredHealth();
        if (health < 0f)
            return;

        lastObservedHealth = health;
        hasHealthBaseline = true;
    }

    // Compare health readings to measure damage since the last check.
    private void ObserveHealth()
    {
        if (!hasHealthBaseline || enemyHealth == null)
            return;

        float currentHealth = ReadStoredHealth();
        if (currentHealth < 0f)
            return;

        float actualHealthRemoved = lastObservedHealth - currentHealth;
        if (actualHealthRemoved > 0f)
        {
            if (recorder == null)
                recorder = WavePerformanceRecorder.Instance;

            if (recorder != null)
                recorder.RecordDamageDealt(killingPlayerId, actualHealthRemoved);
        }

        lastObservedHealth = currentHealth;

        if (currentHealth <= 0f && !killRecorded)
        {
            if (recorder == null)
                recorder = WavePerformanceRecorder.Instance;

            if (recorder != null)
                recorder.RecordKill(killingPlayerId);

            killRecorded = true;
        }
    }

    // Read the private health field by name. Update this lookup if EnemyHealth renames it.
    private float ReadStoredHealth()
    {
        if (enemyHealth == null || EnemyHealthField == null)
        {
            if (!warnedAboutHealthField)
            {
                Debug.LogWarning(
                    "WaveEnemyRecorderBridge could not read EnemyHealth._health. " +
                    "Damage Dealt and kill recording will not work until the field is available.",
                    this);
                warnedAboutHealthField = true;
            }

            return -1f;
        }

        return (float)EnemyHealthField.GetValue(enemyHealth);
    }

    // Set the enemy's attack damage for this wave.
    private void ApplySwipeDamage()
    {
        if (SwipeDamageField == null)
            return;

        ZombieAttackCollider[] attackColliders = GetComponentsInChildren<ZombieAttackCollider>(true);
        foreach (ZombieAttackCollider attackCollider in attackColliders)
        {
            SwipeDamageField.SetValue(attackCollider, configuredSwipeDamage);
        }
    }
}
