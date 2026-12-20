/// Tracks the player's points and limits free melee spins each round.
/// Purchases check Money before spending. AddPoints and RemovePoints also create the coloured HUD
/// messages.

using UnityEngine;
using TMPro;

public class Points : MonoBehaviour
{
    public int Money = 500;

    private TextMeshProUGUI _pointText;
    private int _playerID;

    private Transform _pointTextParent;

    private Transform _pointParent;

    private int _meleeSlotMachineFreeSpinsUsedThisRound;
    private int _meleeSlotMachineFreeSpinTrackedRound = int.MinValue;

    // Share the player's allowance across all slot machines.
    public bool TryConsumeMeleeSlotMachineFreeSpin(int maximumUsesPerRound)
    {
        if (maximumUsesPerRound <= 0)
            return false;

        int currentRound = GetCurrentRoundNumber();

        if (_meleeSlotMachineFreeSpinTrackedRound != currentRound)
        {
            _meleeSlotMachineFreeSpinTrackedRound = currentRound;
            _meleeSlotMachineFreeSpinsUsedThisRound = 0;
        }

        if (_meleeSlotMachineFreeSpinsUsedThisRound >= maximumUsesPerRound)
            return false;

        _meleeSlotMachineFreeSpinsUsedThisRound++;
        return true;
    }

    // Prefer the active WaveManager round and fall back to GameManager for older scenes.
    private static int GetCurrentRoundNumber()
    {
        if (WaveManager.Instance != null && WaveManager.Instance.CurrentRound > 0)
            return WaveManager.Instance.CurrentRound;

        GameManager gameManager = GameManager.Instance;
        return gameManager != null ? Mathf.Max(1, gameManager.Round) : 1;
    }

    void Awake()
    {
        _pointParent = GameObject.Find("HUD").transform.Find("Points");

        _playerID = int.Parse(transform.name.Substring(9));

        _pointText = _pointParent.Find("Player" + _playerID.ToString()).transform.Find("PointText").GetComponent<TextMeshProUGUI>();

        _pointTextParent = GameObject.Find("HUD").transform.Find("Points").transform.Find("Player0").transform.Find("PointAdditionParent");
    }

    void Update()
    {
        if (_pointText.text != Money.ToString())
        {
            _pointText.text = Money.ToString();
        }
    }

    // POINT BALANCE
    // Credit the balance and create a yellow gain message.
    public void AddPoints(int pointAmmount)
    {
        Money += pointAmmount;
        GameObject pointText = Instantiate(GameManager.Instance.PointsAdditionText, _pointTextParent);

        TextMeshProUGUI pointTextUI = pointText.GetComponent<TextMeshProUGUI>();
        TextMeshProUGUI pointGlowTextUI = pointText.transform.GetChild(0).GetComponent<TextMeshProUGUI>();

        pointTextUI.color = Color.yellow;
        pointGlowTextUI.color = Color.yellow;

        pointTextUI.text = "+" + pointAmmount.ToString();
        pointGlowTextUI.text = "+" + pointAmmount.ToString();
    }

    // Deduct the supplied amount and show it in red. The caller must check affordability first.
    public void RemovePoints(int pointAmmount)
    {
        Money -= pointAmmount;
        GameObject pointText = Instantiate(GameManager.Instance.PointsAdditionText, _pointTextParent);

        TextMeshProUGUI pointTextUI = pointText.GetComponent<TextMeshProUGUI>();
        TextMeshProUGUI pointGlowTextUI = pointText.transform.GetChild(0).GetComponent<TextMeshProUGUI>();

        pointTextUI.color = Color.red;
        pointGlowTextUI.color = Color.red;

        pointTextUI.text = "-" + pointAmmount.ToString();
        pointGlowTextUI.text = "-" + pointAmmount.ToString();
    }
}