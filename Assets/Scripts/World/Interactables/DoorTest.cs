/// Opens purchased doors and enables the spawn points assigned to them.
/// Assign each panel's pivot and rotation here. Each door also owns its list of ZombieSpawnPoints.

using System.Collections;
using TMPro;
using UnityEngine;

[System.Serializable]
public class DoorPart
{
    [Header("Door Part")]
    public Transform Pivot;

    public Vector3 OpenRotation;

    [HideInInspector] public Quaternion ClosedRotation;
    [HideInInspector] public Quaternion TargetRotation;
}

public class DoorTest : MonoBehaviour, IInteractable
{
    [Header("Door Settings")]
    [SerializeField, Min(0)] private int _pointCost = 1000;

    [Header("Interaction Distance")]
    [SerializeField, Min(0.25f)] private float _interactDistance = 2.5f;

    [Header("Door Parts")]
    [SerializeField] private DoorPart[] _doorParts;

    [Header("Linked Doors")]
    [SerializeField] private DoorTest[] _linkedDoors;

    [Header("Spawn Points Enabled By This Door")]
    [SerializeField] private ZombieSpawnPoint[] _spawnPointsToUnlock;

    [Header("Animation")]
    [SerializeField, Min(0.01f)] private float _openTime = 1.5f;
    [SerializeField] private AnimationCurve _openCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);

    private bool _purchased;
    private bool _opened;
    private bool _isOpening;
    private int _lastSpawnPointToggleCount;

    public bool IsPurchased => _purchased || _opened;

    public bool IsOpened => _opened;

    public int PointCost => _pointCost;
    public float InteractionDistance => _interactDistance;
    public bool IsOpening => _isOpening;
    public int ControlledSpawnPointCount => _spawnPointsToUnlock != null ? _spawnPointsToUnlock.Length : 0;
    public int LastSpawnPointToggleCount => _lastSpawnPointToggleCount;

    private void Awake()
    {
        CacheDoorRotations();
        ValidateDoorPartColliders();
        SetControlledSpawnPointsEnabled(false);
    }

    private void OnValidate()
    {
        _pointCost = Mathf.Max(0, _pointCost);
        _interactDistance = Mathf.Max(0.25f, _interactDistance);
        _openTime = Mathf.Max(0.01f, _openTime);

        if (_openCurve == null || _openCurve.length == 0)
            _openCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
    }

    // DOOR SETUP
    // Warn about door parts that have no collider for the interaction ray.
    private void ValidateDoorPartColliders()
    {
        if (_doorParts == null || _doorParts.Length == 0)
        {
            Debug.LogWarning($"{name}: No Door Parts are assigned. The door can be purchased, but no pivots will animate.", this);
            return;
        }

        for (int i = 0; i < _doorParts.Length; i++)
        {
            DoorPart part = _doorParts[i];
            if (part == null || part.Pivot == null)
            {
                Debug.LogWarning($"{name}: Door Part element {i} has no Pivot assigned.", this);
                continue;
            }

            Collider[] childColliders = part.Pivot.GetComponentsInChildren<Collider>(true);
            if (childColliders.Length == 0)
            {
                Debug.LogWarning(
                    $"{name}: Pivot '{part.Pivot.name}' has no Collider on it or its children. Put the leaf's BoxCollider on its mesh child (or on the pivot) so the interaction ray can hit this door leaf.",
                    part.Pivot);
            }
        }
    }

    // Only change the spawn points linked to this door.
    private void SetControlledSpawnPointsEnabled(bool enabled)
    {
        _lastSpawnPointToggleCount = 0;
        if (_spawnPointsToUnlock == null)
            return;

        System.Collections.Generic.HashSet<ZombieSpawnPoint> uniquePoints =
            new System.Collections.Generic.HashSet<ZombieSpawnPoint>();

        for (int i = 0; i < _spawnPointsToUnlock.Length; i++)
        {
            ZombieSpawnPoint spawnPoint = _spawnPointsToUnlock[i];
            if (spawnPoint == null || !uniquePoints.Add(spawnPoint))
                continue;

            spawnPoint.SetSpawnEnabled(enabled);
            _lastSpawnPointToggleCount++;
        }

        if (enabled)
        {
            if (_lastSpawnPointToggleCount == 0)
            {
                Debug.LogWarning(
                    $"{name}: Door was purchased, but its 'Spawn Points Enabled By This Door' list is empty. Add the ZombieSpawnPoint components that this door unlocks.",
                    this);
            }
            else
            {
                Debug.Log(
                    $"{name}: Door opened its spawn access. Enabled {_lastSpawnPointToggleCount} assigned spawn point(s).",
                    this);
            }
        }
    }

    #region Interaction

    // PURCHASE
    // Hide the prompt once a purchase or opening animation has started.
    public bool CanInteract(TextMeshProUGUI interactText, NewPlayerInteraction playerInteraction)
    {
        if (_opened || _isOpening || _purchased)
        {
            if (interactText != null)
                interactText.gameObject.SetActive(false);

            return false;
        }

        if (playerInteraction != null &&
            playerInteraction.HasCurrentRaycastHit &&
            playerInteraction.CurrentHitDistance > _interactDistance)
        {
            if (interactText != null)
                interactText.gameObject.SetActive(false);

            return false;
        }

        if (interactText != null)
        {
            string interactButton = playerInteraction != null
                ? playerInteraction.GetInteractButtonDisplayName()
                : "F";

            if (string.IsNullOrWhiteSpace(interactButton))
                interactButton = "F";

            interactText.richText = true;
            interactText.text =
                $"Press <color=#FFD84D>{interactButton}</color> to open door [Cost: {_pointCost:N0}]";
            interactText.gameObject.SetActive(true);
        }

        return true;
    }

    // Check range and funds before charging once for this door and its linked doors.
    public bool Interact(NewPlayerInteraction playerInteraction)
    {
        if (_opened || _isOpening || _purchased)
            return false;

        if (playerInteraction == null)
            return false;

        if (playerInteraction.HasCurrentRaycastHit &&
            playerInteraction.CurrentHitDistance > _interactDistance)
        {
            return false;
        }

        Points points = playerInteraction.GetComponent<Points>();
        if (points == null)
            points = playerInteraction.GetComponentInParent<Points>();

        if (points == null || points.Money < _pointCost)
            return false;

        points.Money -= _pointCost;
        _purchased = true;

        OpenLinkedDoors();
        StartCoroutine(OpenDoor());
        return true;
    }

    #endregion

    #region Door Logic

    // Keep the starting angles so each panel can swing from its own hinge.
    private void CacheDoorRotations()
    {
        if (_doorParts == null)
            return;

        foreach (DoorPart part in _doorParts)
        {
            if (part == null || part.Pivot == null)
                continue;

            part.ClosedRotation = part.Pivot.localRotation;
            part.TargetRotation = part.ClosedRotation * Quaternion.Euler(part.OpenRotation);
        }
    }

    // DOOR MOVEMENT
    // Enable spawns as soon as opening starts, then rotate every panel along the opening curve.
    private IEnumerator OpenDoor()
    {
        if (_opened || _isOpening)
            yield break;

        _purchased = true;
        _isOpening = true;
        SetControlledSpawnPointsEnabled(true);

        float elapsed = 0f;
        while (elapsed < _openTime)
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(elapsed / _openTime);
            float easedProgress = _openCurve != null ? _openCurve.Evaluate(progress) : progress;

            ApplyDoorPartRotations(easedProgress);
            yield return null;
        }

        ApplyDoorPartRotations(1f);
        _opened = true;
        _isOpening = false;
    }

    private void ApplyDoorPartRotations(float progress)
    {
        if (_doorParts == null)
            return;

        foreach (DoorPart part in _doorParts)
        {
            if (part == null || part.Pivot == null)
                continue;

            part.Pivot.localRotation = Quaternion.Slerp(
                part.ClosedRotation,
                part.TargetRotation,
                progress);
        }
    }

    // Start the linked door's movement without charging the player a second time.
    public void OpenLinkedDoor()
    {
        if (_opened || _isOpening)
            return;

        _purchased = true;
        StartCoroutine(OpenDoor());
    }

    // Open the other doors included in this purchase.
    private void OpenLinkedDoors()
    {
        if (_linkedDoors == null)
            return;

        foreach (DoorTest door in _linkedDoors)
        {
            if (door != null && door != this)
                door.OpenLinkedDoor();
        }
    }

    #endregion
}