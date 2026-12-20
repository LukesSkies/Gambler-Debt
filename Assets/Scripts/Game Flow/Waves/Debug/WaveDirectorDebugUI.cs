/// Shows the wave director's configuration and a preview of the next wave.
/// The display listens for configuration changes so a preview can be compared with the current plan.

using TMPro;
using UnityEngine;

public sealed class WaveDirectorDebugUI : MonoBehaviour
{
    [Header("Reference")]
    [Tooltip("The WaveDirector being displayed. Assign the scene's WaveDirector here, or leave empty to use its singleton/scene lookup.")]
    [SerializeField] private WaveDirector waveDirector;

    [Header("Wave Population")]
    [Tooltip("The total number of demons planned for the entire wave. This is not the current number alive.")]
    [SerializeField] private TMP_Text totalDemonsText;
    [Tooltip("The maximum number of demons the WaveSpawner should allow to be active at the same time.")]
    [SerializeField] private TMP_Text maximumActiveDemonsText;
    [Tooltip("The base health that the real spawner/health component must assign to each standard demon created for this wave.")]
    [SerializeField] private TMP_Text demonHealthText;
    [Tooltip("The damage that the real demon attack component must apply for one standard swipe. The debug UI does not apply this damage.")]
    [SerializeField] private TMP_Text demonSwipeDamageText;

    [Header("Population Scaling")]
    [Tooltip("The growth multiplier used by WaveDirector when calculating round population growth. 1.00x means normal growth.")]
    [SerializeField] private TMP_Text populationGrowthMultiplierText;
    [Tooltip("The difference between the adapted total demon count and the non-adapted baseline count.")]
    [SerializeField] private TMP_Text populationGrowthBonusDemonsText;

    [Header("Spawn Timing")]
    [Tooltip("The delay between spawn batches. The production WaveSpawner must read and use this value.")]
    [SerializeField] private TMP_Text spawnIntervalText;
    [Tooltip("The maximum number of demons the production WaveSpawner should attempt to create in one batch.")]
    [SerializeField] private TMP_Text spawnBatchLimitText;
    [Tooltip("The delay the production WaveSpawner should use before retrying a failed/blocked spawn attempt.")]
    [SerializeField] private TMP_Text spawnRetryIntervalText;

    [Header("Demon Composition")]
    [Tooltip("The percentage of this wave intended to use Walker movement behaviour. The production spawner must choose/configure the correct demon prefab or AI mode.")]
    [SerializeField] private TMP_Text walkersText;
    [Tooltip("The percentage of this wave intended to use Jogger movement behaviour. The production spawner must respect the unlock round in WaveDirector.")]
    [SerializeField] private TMP_Text joggersText;
    [Tooltip("The percentage of this wave intended to use Runner movement behaviour. The production spawner must respect the unlock round in WaveDirector.")]
    [SerializeField] private TMP_Text runnersText;

    private void OnEnable()
    {
        SubscribeToWaveDirector();
    }

    private void Start()
    {
        SubscribeToWaveDirector();
        RefreshDisplay();
    }

    // Unsubscribe when the display closes to avoid duplicate callbacks after reopening.
    private void OnDisable()
    {
        if (waveDirector != null)
            waveDirector.ConfigurationChanged -= OnConfigurationChanged;
    }

    // WAVE DISPLAY
    // Copy the director's current settings into the debug fields.
    public void RefreshDisplay()
    {
        if (!FindWaveDirector())
            return;

        WaveConfiguration config = waveDirector.CurrentConfiguration;
        if (config == null)
            return;

        if (totalDemonsText != null)
            totalDemonsText.text = config.totalDemonCount.ToString();

        if (maximumActiveDemonsText != null)
            maximumActiveDemonsText.text = config.maximumActiveDemons.ToString();

        if (demonHealthText != null)
            demonHealthText.text = config.baseDemonHealth.ToString("F0");

        if (demonSwipeDamageText != null)
            demonSwipeDamageText.text = config.baseDemonSwipeDamage.ToString("F0");

        if (populationGrowthMultiplierText != null)
            populationGrowthMultiplierText.text = $"{config.populationGrowthMultiplier:F2}x";

        if (populationGrowthBonusDemonsText != null)
        {
            populationGrowthBonusDemonsText.text =
                config.populationGrowthBonusDemons >= 0
                    ? $"+{config.populationGrowthBonusDemons}"
                    : config.populationGrowthBonusDemons.ToString();
        }

        if (spawnIntervalText != null)
            spawnIntervalText.text = config.spawnInterval.ToString("F2");

        if (spawnBatchLimitText != null)
            spawnBatchLimitText.text = config.spawnBatchLimit.ToString();

        if (spawnRetryIntervalText != null)
            spawnRetryIntervalText.text = config.spawnRetryInterval.ToString("F2");

        if (walkersText != null)
            walkersText.text = $"{config.walkerPercentage}%";

        if (joggersText != null)
            joggersText.text = $"{config.joggerPercentage}%";

        if (runnersText != null)
            runnersText.text = $"{config.runnerPercentage}%";
    }

    // Read the next plan without starting the wave.
    public void PreviewNextWave()
    {
        if (!FindWaveDirector())
            return;

        waveDirector.PreviewNextWave();
        RefreshDisplay();
    }

    // Refresh the panel when the director publishes a new wave plan.
    private void OnConfigurationChanged(WaveConfiguration configuration)
    {
        RefreshDisplay();
    }

    // Refresh the display whenever the director changes its plan.
    private void SubscribeToWaveDirector()
    {
        if (!FindWaveDirector())
            return;

        waveDirector.ConfigurationChanged -= OnConfigurationChanged;
        waveDirector.ConfigurationChanged += OnConfigurationChanged;
    }

    private bool FindWaveDirector()
    {
        if (waveDirector == null)
        {
            waveDirector = WaveDirector.Instance != null
                ? WaveDirector.Instance
                : FindFirstObjectByType<WaveDirector>();
        }

        return waveDirector != null;
    }
}