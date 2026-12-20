/// Displays wave performance and colour codes the scores used by the tempo director.
/// WavePerformanceRecorder supplies measurements. TempoDirector provides the scores used to colour them.

using TMPro;
using UnityEngine;

public sealed class TempoDebugUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private WavePerformanceRecorder recorder;

    [SerializeField] private TempoDirector tempoDirector;

    [Header("Round")]
    [SerializeField] private TMP_Text roundText;

    [SerializeField] private TMP_Text roundTimerText;

    [Header("Kill Cadence")]
    [SerializeField] private TMP_Text averageKillTimeText;

    [Header("First Damage and Movement")]
    [SerializeField] private TMP_Text firstDamageTimerText;

    [SerializeField] private TMP_Text movementTimerText;

    [SerializeField] private TMP_Text movementPercentageText;

    [Header("Totals")]
    [SerializeField] private TMP_Text damageTakenText;

    [SerializeField] private TMP_Text damageDealtText;

    [SerializeField] private TMP_Text pointsText;

    [Header("Tempo Director")]
    [SerializeField] private TMP_Text tempoScoreText;

    [SerializeField] private TMP_Text nextIntermissionText;

    [Header("Performance Colours")]
    [SerializeField] private Color greatColour = new Color(0.05f, 0.85f, 0.15f);

    [SerializeField] private Color middleColour = new Color(1f, 0.82f, 0.05f);

    [SerializeField] private Color belowAverageColour = new Color(1f, 0.12f, 0.12f);

    [Tooltip("Yellow/orange used for metric scores below 20, representing really poor performance.")]
    [SerializeField] private Color reallyBadColour = new Color(1f, 0.62f, 0.05f);

    private void Start()
    {
        FindReferences();
        RefreshDisplay();
    }

    private void Update()
    {
        FindReferences();
        RefreshDisplay();
    }

    // Refresh the displayed measurements and scores together.
    public void RefreshDisplay()
    {
        FindReferences();

        WavePerformanceSnapshot snapshot = recorder != null
            ? recorder.GetCurrentSnapshot()
            : null;

        WaveMetricScores scores = tempoDirector != null
            ? tempoDirector.GetMetricScores(snapshot)
            : CreateNeutralScores();

        if (recorder != null)
        {
            if (roundText != null)
                roundText.text = recorder.CurrentRound.ToString();

            if (roundTimerText != null)
            {
                roundTimerText.text = FormatTime(recorder.ElapsedTime);
                roundTimerText.color = GetScoreColour(scores.roundTime);
            }

            if (averageKillTimeText != null)
            {
                averageKillTimeText.text = recorder.HasKillCadence
                    ? FormatTime(recorder.AverageTimeBetweenKills)
                    : "--";

                averageKillTimeText.color = recorder.HasKillCadence
                    ? GetScoreColour(scores.killCadence)
                    : middleColour;
            }

            if (firstDamageTimerText != null)
            {
                firstDamageTimerText.text = recorder.HasFirstDamage
                    ? FormatTime(recorder.FirstDamageTime)
                    : (recorder.HasStarted ? FormatTime(recorder.ElapsedTime) : "--");

                firstDamageTimerText.color = GetScoreColour(scores.timeToFirstDamage);
            }

            if (movementTimerText != null)
            {
                movementTimerText.text = FormatTime(recorder.MovementTime);
                movementTimerText.color = recorder.HasMovementSamples
                    ? GetScoreColour(scores.movement)
                    : middleColour;
            }

            if (movementPercentageText != null)
            {
                movementPercentageText.text = $"{recorder.MovementPercentage:F0}%";
                movementPercentageText.color = recorder.HasMovementSamples
                    ? GetScoreColour(scores.movementPercentage)
                    : middleColour;
            }

            if (damageTakenText != null)
            {
                damageTakenText.text = recorder.DamageTaken.ToString("F0");

                if (recorder.HasStarted && recorder.DamageTaken <= 0f)
                {
                    damageTakenText.color = greatColour;
                }
                else
                {
                    damageTakenText.color = scores.hasDamageTaken
                        ? GetScoreColour(scores.damageTaken)
                        : middleColour;
                }
            }

            if (damageDealtText != null)
            {
                damageDealtText.text = recorder.DamageDealt.ToString("F0");
                damageDealtText.color = scores.hasDamageDealt
                    ? GetScoreColour(scores.damageDealt)
                    : middleColour;
            }

            if (pointsText != null)
            {
                pointsText.text = recorder.PointsEarned.ToString();
                pointsText.color = scores.hasPoints
                    ? GetScoreColour(scores.points)
                    : middleColour;
            }
        }
        else
        {
            SetMetricColours(middleColour);
        }

        if (tempoDirector != null)
        {
            if (tempoScoreText != null)
            {
                tempoScoreText.text = tempoDirector.TempoScore.ToString("F1");
                tempoScoreText.color = GetScoreColour(tempoDirector.TempoScore);
            }

            if (nextIntermissionText != null)
                nextIntermissionText.text = tempoDirector.NextIntermissionSeconds.ToString("F1");
        }
    }

    // Find the wave systems that provide the values.
    private void FindReferences()
    {
        if (recorder == null)
        {
            recorder = WavePerformanceRecorder.Instance != null
                ? WavePerformanceRecorder.Instance
                : FindFirstObjectByType<WavePerformanceRecorder>();
        }

        if (tempoDirector == null)
        {
            tempoDirector = TempoDirector.Instance != null
                ? TempoDirector.Instance
                : FindFirstObjectByType<TempoDirector>();
        }
    }

    // SCORE COLOURS
    // Match each displayed measurement to its own performance score.
    private void SetMetricColours(Color colour)
    {
        if (roundTimerText != null) roundTimerText.color = colour;
        if (averageKillTimeText != null) averageKillTimeText.color = colour;
        if (firstDamageTimerText != null) firstDamageTimerText.color = colour;
        if (movementTimerText != null) movementTimerText.color = colour;
        if (movementPercentageText != null) movementPercentageText.color = colour;
        if (damageTakenText != null) damageTakenText.color = colour;
        if (damageDealtText != null) damageDealtText.color = colour;
        if (pointsText != null) pointsText.color = colour;
    }

    // Map a score to its display colour using the configured thresholds.
    private Color GetScoreColour(float score)
    {
        if (score >= 75f) return greatColour;
        if (score >= 50f) return middleColour;
        if (score >= 20f) return belowAverageColour;
        return reallyBadColour;
    }

    // Show neutral values until performance scores are available.
    private static WaveMetricScores CreateNeutralScores()
    {
        return new WaveMetricScores
        {
            roundTime = 60f,
            killCadence = 60f,
            timeToFirstDamage = 60f,
            movement = 60f,
            movementPercentage = 60f,
            damageTaken = 60f,
            damageDealt = 60f,
            points = 60f,
            hasRoundTime = true,
            hasKillCadence = true,
            hasFirstDamage = true,
            hasMovementSamples = true,
            hasDamageTaken = true,
            hasDamageDealt = true,
            hasPoints = true
        };
    }

    // Convert the recorded duration into a readable timer value.
    private static string FormatTime(float seconds)
    {
        seconds = Mathf.Max(0f, seconds);
        int minutes = Mathf.FloorToInt(seconds / 60f);
        float remainingSeconds = seconds - minutes * 60f;
        return $"{minutes:00}:{remainingSeconds:00.0}";
    }
}
