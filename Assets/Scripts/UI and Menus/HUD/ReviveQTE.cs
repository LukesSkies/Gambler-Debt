/// Runs the revive timing challenge and returns the player to play on success.
/// The player presses revive as the marker enters the safe zone. Bottom Shelf can alter the timing or
/// skip the challenge.

using TMPro;
using UnityEngine;

public class ReviveQTE : MonoBehaviour
{
    [SerializeField] private float _moveSpeed;

    private bool _checkingInput;

    private Transform _point;
    private Transform _pointStart;
    private Transform _pointEnd;
    private RectTransform _safeZone;

    private Vector3 targetPos;

    public bool InputQueued;
    public bool InReviveQTE;

    [SerializeField] private int _startingAttempts;
    [SerializeField] private int _currentAttempts;

    private GameplayMenus _gameplayMenus;
    private TextMeshProUGUI _attemptsText;
    private PlayerHP _playerHP;
    private bool _bottomShelfT1PopupShownThisQTE;

    private void Awake()
    {
        EnsureReferences();
    }

    // Find the marker, safe zone and player components used by the challenge.
    private void EnsureReferences()
    {
        if (_point == null) _point = transform.Find("Point");
        if (_pointStart == null) _pointStart = transform.Find("PointStart");
        if (_pointEnd == null) _pointEnd = transform.Find("PointEnd");

        if (_safeZone == null)
        {
            Transform bar = transform.Find("Bar");
            if (bar != null && bar.childCount > 0)
                _safeZone = bar.GetChild(0).GetComponent<RectTransform>();
        }

        if (_gameplayMenus == null)
            _gameplayMenus = transform.root.GetComponent<GameplayMenus>();

        if (_attemptsText == null)
        {
            Transform attempts = transform.Find("AttemptsText");
            if (attempts != null)
                _attemptsText = attempts.GetComponent<TextMeshProUGUI>();
        }

        if (_playerHP == null)
        {
            GameObject playerObject = GameObject.Find("NewPlayer0");
            if (playerObject != null)
                _playerHP = playerObject.GetComponent<PlayerHP>();

            if (_playerHP == null)
                _playerHP = FindFirstObjectByType<PlayerHP>();
        }
    }

    // Move the marker between the endpoints and check queued input against its current position.
    private void Update()
    {
        if (_attemptsText != null)
        {
            string attemptsLabel = "Attempts: " + _currentAttempts;
            if (_attemptsText.text != attemptsLabel)
                _attemptsText.text = attemptsLabel;
        }

        if (!_checkingInput && _point != null && _pointStart != null && _pointEnd != null)
        {
            float speedMultiplier = GetBottomShelfRevivePointSpeedMultiplier();
            _point.localPosition = Vector3.MoveTowards(
                _point.localPosition,
                targetPos,
                _moveSpeed * 10f * speedMultiplier * Time.deltaTime
            );

            if (Vector3.Distance(_point.localPosition, _pointStart.localPosition) < 0.1f)
                targetPos = _pointEnd.localPosition;
            else if (Vector3.Distance(_point.localPosition, _pointEnd.localPosition) < 0.1f)
                targetPos = _pointStart.localPosition;
        }

        if (InputQueued)
        {
            InputQueued = false;
            CheckInput();
        }
    }

    // Prepare the challenge for a new attempt.
    public void ResetMinigame()
    {
        EnsureReferences();

        if (_point == null || _pointStart == null || _pointEnd == null)
        {
            Debug.LogError("ReviveQTE is missing Point, PointStart or PointEnd in its hierarchy.", this);
            return;
        }

        if (!InReviveQTE)
        {
            InReviveQTE = true;
            _bottomShelfT1PopupShownThisQTE = false;

            if (_playerHP != null && _playerHP.AmountOfDowns <= 4)
                _currentAttempts = _startingAttempts - _playerHP.AmountOfDowns + 1;
            else
                _currentAttempts = 1;

            if (_playerHP != null && _playerHP.AmountOfDowns > 1)
                _moveSpeed += 5f * _playerHP.AmountOfDowns;
        }

        int random = Random.Range(0, 2);
        targetPos = random == 0 ? _pointStart.localPosition : _pointEnd.localPosition;

        _point.localPosition = new Vector3(
            Random.Range(_pointStart.localPosition.x, _pointEnd.localPosition.x),
            _point.localPosition.y,
            _point.localPosition.z
        );

        _checkingInput = false;
    }

    // Slow the marker for Bottom Shelf and show the perk notification once per challenge.
    private float GetBottomShelfRevivePointSpeedMultiplier()
    {
        PerkSystemManager manager = PerkSystemManager.Instance;
        if (manager == null || _point == null || _safeZone == null ||
            manager.GetOwnedTier(PerkEffectType.BottomShelf) < 1)
        {
            return 1f;
        }

        Vector3 pointInSafeZoneSpace = _safeZone.InverseTransformPoint(_point.position);
        Vector2 pointLocalPosition = new Vector2(
            pointInSafeZoneSpace.x,
            pointInSafeZoneSpace.y
        );

        Rect safeRect = _safeZone.rect;
        float distanceX = Mathf.Max(
            safeRect.xMin - pointLocalPosition.x,
            0f,
            pointLocalPosition.x - safeRect.xMax
        );
        float distanceY = Mathf.Max(
            safeRect.yMin - pointLocalPosition.y,
            0f,
            pointLocalPosition.y - safeRect.yMax
        );
        float distanceOutsideSafeZone = new Vector2(distanceX, distanceY).magnitude;

        float speedMultiplier = manager.GetBottomShelfRevivePointSpeedMultiplier(
            distanceOutsideSafeZone
        );

        if (speedMultiplier < 0.999f && !_bottomShelfT1PopupShownThisQTE)
        {
            _bottomShelfT1PopupShownThisQTE = true;
            manager.ShowPerkTriggerPopup(PerkEffectType.BottomShelf);
        }

        return speedMultiplier;
    }

    // Respawn on a hit or use an attempt on a miss. Running out of attempts opens the game over menu.
    private void CheckInput()
    {
        EnsureReferences();
        _checkingInput = true;

        bool insideSafeZone = _safeZone != null &&
            _point != null &&
            RectTransformUtility.RectangleContainsScreenPoint(
                _safeZone,
                _point.position,
                null
            );

        if (insideSafeZone)
        {
            Debug.Log("Hit In Safe Zone");
            CompleteRespawn();
            return;
        }

        Debug.Log("Hit Not In Safe Zone");
        _currentAttempts--;

        if (_currentAttempts <= 0)
        {
            Cursor.lockState = CursorLockMode.Confined;
            Cursor.visible = true;

            if (_gameplayMenus != null && _gameplayMenus.GameOverMenu != null)
                _gameplayMenus.GameOverMenu.SetActive(true);

            gameObject.SetActive(false);
            return;
        }

        ResetMinigame();
    }

    // Use the same respawn steps for a successful attempt and a Bottom Shelf revive.
    public void CompleteRespawn()
    {
        EnsureReferences();

        if (_playerHP == null)
        {
            Debug.LogError("ReviveQTE cannot respawn because it could not find PlayerHP.", this);
            return;
        }

        if (GameManager.Instance != null)
            GameManager.Instance.PlayerDead = false;

        if (_gameplayMenus != null &&
            _gameplayMenus.PlayerCurrentGun != null &&
            _gameplayMenus.PlayerCurrentGun.CurrentGun != null)
        {
            _gameplayMenus.PlayerCurrentGun.CurrentGun.SetActive(true);
        }

        _playerHP.RestoreHealthAfterRevive();
        InReviveQTE = false;
        InputQueued = false;
        gameObject.SetActive(false);
    }
}