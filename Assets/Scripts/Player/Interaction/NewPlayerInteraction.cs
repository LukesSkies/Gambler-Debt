/// Finds the target under the crosshair and handles both taps and held interactions.
/// PlayerInputHandler supplies tap and hold state. Each IInteractable decides what prompt to show.

using System;
using TMPro;
using UnityEngine;

public class NewPlayerInteraction : MonoBehaviour
{
    [Header("Interaction Settings")]
    [SerializeField, Min(0.5f)] private float _raycastDistance = 3f;
    [SerializeField, Min(1f)] private float _maximumDoorInteractionScanDistance = 8f;
    [SerializeField] private LayerMask _interactionLayers = Physics.DefaultRaycastLayers;

    [Header("Debug")]
    [SerializeField] private bool _showRaycast = true;
    [SerializeField] private bool _showHitPoint = true;
    [SerializeField] private bool _logFullHitBufferWarning;

    [Header("UI")]
    public TextMeshProUGUI InteractText;

    private Transform _raycast;
    private IHoldInteractable _activeHoldInteractable;
    private readonly RaycastHit[] _interactionHitBuffer = new RaycastHit[64];

    public bool CanInteract;
    public bool InteractQueued;
    public bool InteractHeld;

    public Collider CurrentHitCollider { get; private set; }

    public float CurrentHitDistance { get; private set; }

    public Vector3 CurrentHitPoint { get; private set; }

    public bool HasCurrentRaycastHit => CurrentHitCollider != null;

    private void Start()
    {
        Transform hud = GameObject.Find("HUD")?.transform;
        if (hud != null)
        {
            Transform interactionText = hud.Find("InteractionText");
            if (interactionText != null)
                InteractText = interactionText.GetComponentInChildren<TextMeshProUGUI>();
        }

        if (InteractText == null)
            Debug.LogWarning("NewPlayerInteraction could not find HUD/InteractionText.", this);

        _raycast = transform.Find("CameraHolder");
        if (_raycast == null)
            Debug.LogError("NewPlayerInteraction could not find CameraHolder.", this);
    }

    private void OnValidate()
    {
        _raycastDistance = Mathf.Max(0.5f, _raycastDistance);
        _maximumDoorInteractionScanDistance = Mathf.Max(_raycastDistance, _maximumDoorInteractionScanDistance);
    }

    // Send held input to continuous targets and consume queued taps for ordinary targets.
    private void Update()
    {
        if (InteractionTest(out IInteractable interactable))
        {
            bool canUse = interactable.CanInteract(InteractText, this);
            CanInteract = canUse;

            if (InteractText != null)
            {
                InteractText.richText = true;
                InteractText.gameObject.SetActive(canUse);
            }

            if (interactable is IHoldInteractable holdInteractable)
            {
                if (canUse && InteractHeld)
                {
                    if (_activeHoldInteractable != null &&
                        _activeHoldInteractable != holdInteractable)
                    {
                        StopActiveHoldInteractable();
                    }

                    _activeHoldInteractable = holdInteractable;
                    holdInteractable.HoldInteract(this, Time.deltaTime);
                }
                else
                {
                    StopActiveHoldInteractable();
                }

                InteractQueued = false;
            }
            else
            {
                StopActiveHoldInteractable();

                if (canUse && InteractQueued)
                {
                    InteractQueued = false;
                    interactable.Interact(this);
                }
                else if (!canUse)
                {
                    InteractQueued = false;
                }
            }
        }
        else
        {
            StopActiveHoldInteractable();
            CanInteract = false;
            InteractQueued = false;

            if (InteractText != null)
                InteractText.gameObject.SetActive(false);
        }
    }

    // Tell the previous target when a held action ends.
    private void StopActiveHoldInteractable()
    {
        if (_activeHoldInteractable != null)
        {
            _activeHoldInteractable.StopHoldInteract(this);
            _activeHoldInteractable = null;
        }
    }

    // Use the current binding in the interaction prompt.
    public string GetInteractButtonDisplayName()
    {
        PlayerInputHandler inputHandler = GetComponent<PlayerInputHandler>();
        return inputHandler != null
            ? inputHandler.GetInteractButtonDisplayName()
            : "F";
    }

    // TARGET SELECTION
    // Check hits from nearest to farthest, skipping the player and transparent gateway colliders.
    public bool InteractionTest(out IInteractable interactable)
    {
        interactable = null;
        ClearCurrentHit();

        if (_raycast == null)
            return false;

        float scanDistance = Mathf.Max(_raycastDistance, _maximumDoorInteractionScanDistance);
        Ray ray = new Ray(_raycast.position, _raycast.forward);
        if (_showRaycast)
            Debug.DrawRay(ray.origin, ray.direction * scanDistance, Color.red);

        int hitCount = Physics.RaycastNonAlloc(
            ray,
            _interactionHitBuffer,
            scanDistance,
            _interactionLayers,
            QueryTriggerInteraction.Collide);

        if (hitCount <= 0)
            return false;

        if (hitCount == _interactionHitBuffer.Length && _logFullHitBufferWarning)
        {
            Debug.LogWarning(
                "NewPlayerInteraction filled its 64-hit raycast buffer. Increase the buffer size if your interaction ray passes through many colliders.",
                this);
        }

        SortHitsByDistance(hitCount);

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _interactionHitBuffer[i];
            Collider hitCollider = hit.collider;
            if (hitCollider == null || IsOwnCollider(hitCollider))
                continue;

            EnemySpawner gateway = hitCollider.GetComponentInParent<EnemySpawner>();
            IInteractable hitInteractable = null;

            if (gateway != null)
            {
                if (gateway.IsBarrierInteractionCollider(hitCollider))
                {
                    hitInteractable = gateway;
                }
                else if (gateway.IsNonBlockingGatewayInteractionCollider(hitCollider) || hitCollider.isTrigger)
                {
                    continue;
                }
                else
                {
                    return false;
                }
            }
            else
            {
                hitInteractable = ResolveInteractable(hitCollider);
            }

            if (hitInteractable == null)
            {
                if (hitCollider.isTrigger)
                    continue;

                return false;
            }

            float allowedDistance = GetAllowedDistance(hitInteractable);
            if (hit.distance > allowedDistance)
            {
                return false;
            }

            CurrentHitCollider = hitCollider;
            CurrentHitDistance = hit.distance;
            CurrentHitPoint = hit.point;
            interactable = hitInteractable;

            if (_showHitPoint)
                Debug.DrawLine(ray.origin, hit.point, Color.green);

            return true;
        }

        return false;
    }

    // Use the reach allowed for this type of target.
    private float GetAllowedDistance(IInteractable interactable)
    {
        DoorTest door = interactable as DoorTest;
        if (door != null)
            return door.InteractionDistance;

        EnemySpawner gateway = interactable as EnemySpawner;
        if (gateway != null)
            return gateway.RepairInteractionDistance;

        return _raycastDistance;
    }

    // Find the interaction component associated with the hit collider.
    private IInteractable ResolveInteractable(Collider hitCollider)
    {
        if (hitCollider == null)
            return null;

        IInteractable interactable = hitCollider.GetComponent<IInteractable>();
        if (interactable != null)
            return interactable;

        return hitCollider.GetComponentInParent<IInteractable>();
    }

    // Ignore colliders on the player and its children when tracing from the camera.
    private bool IsOwnCollider(Collider candidate)
    {
        if (candidate == null)
            return false;

        Transform candidateTransform = candidate.transform;
        return candidateTransform == transform || candidateTransform.IsChildOf(transform);
    }

    // Check nearer hits before objects behind them.
    private void SortHitsByDistance(int count)
    {
        for (int i = 1; i < count; i++)
        {
            RaycastHit key = _interactionHitBuffer[i];
            int j = i - 1;

            while (j >= 0 && _interactionHitBuffer[j].distance > key.distance)
            {
                _interactionHitBuffer[j + 1] = _interactionHitBuffer[j];
                j--;
            }

            _interactionHitBuffer[j + 1] = key;
        }
    }

    // Clear the previous target when the ray no longer finds it.
    private void ClearCurrentHit()
    {
        CurrentHitCollider = null;
        CurrentHitDistance = float.MaxValue;
        CurrentHitPoint = Vector3.zero;
    }

    // End any active hold so a repair cannot continue after input shuts down.
    private void OnDisable()
    {
        StopActiveHoldInteractable();
        CanInteract = false;
        InteractQueued = false;
        InteractHeld = false;
        ClearCurrentHit();

        if (InteractText != null)
            InteractText.gameObject.SetActive(false);
    }
}
