/// Routes player input to movement, weapons, interactions and menus.
/// Start with OnReloadInteract for controllers or OnReload for keyboards. Both can pass a hold to
/// RaycastGun.

using UnityEngine;
using UnityEngine.InputSystem;
using static UnityEngine.InputSystem.InputAction;

public class PlayerInputHandler : MonoBehaviour
{
    private GameplayMenus _gameplayMenus;
    private PlayerMove _playerMove;
    private PlayerCamera _playerCamera;
    private PlayerCurrentGun _playerCurrentGun;
    private NewPlayerInteraction _newPlayerInteraction;

    [SerializeField] private PlayerInput _playerInput;

    private InputAction _menuNavigationAction;

    public Vector2 NavigationInput;

    [Header("Controller Interaction")]
    [SerializeField, Min(0f)]
    private float _controllerTimeToInteract = 0.35f;

    [Header("Debug")]
    [SerializeField] private float _controllerTimerToInteract;

    [Header("Blood Reload Input")]
    [Tooltip("Hold reload for this long to start Blood Reload. Releasing sooner performs the normal reserve-ammo reload.")]
    [SerializeField, Min(0.05f)] private float _bloodReloadHoldThreshold = 0.35f;

    private bool _keyboardReloadHeld;
    private float _keyboardReloadHeldTime;
    private bool _keyboardBloodReloadAttempted;
    private bool _keyboardBloodReloadStarted;
    private RaycastGun _keyboardReloadGun;

    private bool _controllerBloodReloadStarted;
    private bool _controllerInteractionChecked;
    private RaycastGun _controllerReloadGun;

    private bool _startControllerInteractTimer;
    private bool _startReload;
    private bool _shootInputHandled;
    private bool _isShootHeld;
    private bool _isAimHeld;
    private bool _isSprinting;
    private bool _interactFired;

    private bool _toggleCrouchController;
    private bool _toggleCrouchKeyboard;

    // Connect the input callbacks to this player's components and the shared menu object.
    private void Awake()
    {
        GameObject menusObject = GameObject.Find("Menus&QTE");

        if (menusObject != null)
            _gameplayMenus = menusObject.GetComponent<GameplayMenus>();

        _playerMove = GetComponent<PlayerMove>();

        Transform cameraHolder = transform.Find("CameraHolder");

        if (cameraHolder != null)
            _playerCamera = cameraHolder.GetComponent<PlayerCamera>();

        _playerCurrentGun = GetComponent<PlayerCurrentGun>();

        _newPlayerInteraction = GetComponent<NewPlayerInteraction>();

        if (_playerInput == null)
            _playerInput = GetComponent<PlayerInput>();

        if (_playerInput != null)
        {
            _menuNavigationAction =
                _playerInput.actions.FindAction("Navigate", false);
        }
    }

    private void Start()
    {
        if (_playerInput != null)
        {
            _menuNavigationAction =
                _playerInput.actions.FindAction("Navigate", false);
        }
    }

    // Track held buttons between input events so a long press can trigger before release.
    private void Update()
    {
        UpdateTabCursorMode();

        if (_menuNavigationAction != null)
        {
            NavigationInput =
                _menuNavigationAction.ReadValue<Vector2>();
        }

        if (_playerInput != null && GameManager.Instance != null)
        {
            GameManager.Instance.Player0IsUsingKeyboardOrMouse =
                _playerInput.currentControlScheme == "Keyboard&Mouse";
        }

        RaycastGun gun = GetCurrentGun();

        bool cursorMode =
            GameManager.Instance != null &&
            GameManager.Instance.RoundMenuOpen;

        UpdateKeyboardReloadHold(cursorMode);

        if (cursorMode)
        {
            if (_playerCamera != null)
            {
                _playerCamera.PlayerLookVector = Vector2.zero;
            }

            _isShootHeld = false;
            _isAimHeld = false;

            _startControllerInteractTimer = false;
            _startReload = false;
            CancelControllerReloadInput();

            if (_newPlayerInteraction != null)
            {
                _newPlayerInteraction.InteractQueued = false;
                _newPlayerInteraction.InteractHeld = false;
            }

            if (gun != null)
            {
                gun.InputShooting = false;
                gun.Aiming = false;
            }
        }
        else if (gun != null)
        {
            if (gun.GunSettings.AllowButtonHold && _isShootHeld)
            {
                gun.InputShooting = true;
            }

            gun.Aiming = _isAimHeld;
        }

        if (_playerMove != null)
        {
            if (_playerMove.PlayerDir.sqrMagnitude > 0.01f && _playerCurrentGun != null)
                _playerCurrentGun.TryPrepareForPriorityAction();

            if (_playerMove.PlayerDir == Vector2.zero ||
                _playerMove.PlayerDir.y < 0)
            {
                _isSprinting = false;
            }

            bool canSprintNow = !_isSprinting || _playerCurrentGun == null ||
                                _playerCurrentGun.TryPrepareForPriorityAction();
            _playerMove.SprintQueued = _isSprinting && canSprintNow;
        }

        if (_controllerReloadGun != null &&
            _playerCurrentGun != null &&
            _playerCurrentGun.CurrentGun != _controllerReloadGun.gameObject)
        {
            CancelControllerReloadInput();
        }

        if (!cursorMode && _startControllerInteractTimer)
        {
            _controllerTimerToInteract += Time.deltaTime;

            if (!_controllerInteractionChecked &&
                _controllerTimerToInteract >= _controllerTimeToInteract)
            {
                _controllerInteractionChecked = true;

                if (_newPlayerInteraction != null &&
                    _newPlayerInteraction.InteractionTest(
                        out IInteractable interactable) &&
                    interactable.CanInteract(
                        _newPlayerInteraction.InteractText,
                        _newPlayerInteraction))
                {
                    _interactFired = true;
                    _startControllerInteractTimer = false;

                    if (!(interactable is IHoldInteractable))
                        _newPlayerInteraction.InteractQueued = true;
                }
            }

            if (_startControllerInteractTimer &&
                !_interactFired &&
                _controllerTimerToInteract >= Mathf.Max(0.05f, _bloodReloadHoldThreshold))
            {
                _startControllerInteractTimer = false;

                if (_controllerReloadGun != null)
                {
                    _controllerBloodReloadStarted =
                        _controllerReloadGun.TryStartBloodReload();
                    _interactFired = _controllerBloodReloadStarted;
                }
            }
        }

        if (_startReload)
        {
            _startReload = false;

            if (!_interactFired && !cursorMode && gun != null &&
                _playerCurrentGun != null && !_playerCurrentGun.KnifeActive &&
                !_playerCurrentGun.GrenadeActive)
            {
                gun.ReloadQueued = true;
            }
        }

        if (_toggleCrouchController &&
            !_toggleCrouchKeyboard &&
            GameManager.Instance != null &&
            GameManager.Instance.Player0IsUsingKeyboardOrMouse &&
            _playerMove != null)
        {
            _toggleCrouchController = false;

            _playerMove.UnCrouch();
        }
    }

    // CURSOR CONTROL
    // Tell GameManager when Tab is held so it can release the cursor for the round menu.
    private void UpdateTabCursorMode()
    {
        bool tabHeld =
            Keyboard.current != null &&
            Keyboard.current.tabKey.isPressed;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetRoundMenuOpen(tabHeld);
        }
    }

    private RaycastGun GetCurrentGun()
    {
        if (_playerCurrentGun == null || _playerCurrentGun.CurrentGun == null)
        {
            return null;
        }

        return _playerCurrentGun.CurrentGun.GetComponent<RaycastGun>();
    }

    // Find the prompt for the active control scheme.
    public string GetInteractButtonDisplayName()
    {
        if (_playerInput == null || _playerInput.actions == null)
            return "F";

        string scheme = _playerInput.currentControlScheme ?? string.Empty;
        bool keyboardAndMouse = string.IsNullOrEmpty(scheme) ||
                                scheme.IndexOf("Keyboard", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                scheme.IndexOf("Mouse", System.StringComparison.OrdinalIgnoreCase) >= 0;
        bool gamepad = scheme.IndexOf("Gamepad", System.StringComparison.OrdinalIgnoreCase) >= 0;

        string actionName = keyboardAndMouse ? "Interact" : "Reload/Interact";
        InputAction action = _playerInput.actions.FindAction(actionName, false);

        if (action == null)
            action = _playerInput.actions.FindAction("Interact", false);

        if (action == null)
            return "F";

        for (int i = 0; i < action.bindings.Count; i++)
        {
            InputBinding binding = action.bindings[i];
            if (binding.isComposite || binding.isPartOfComposite)
                continue;

            string path = binding.effectivePath;
            if (string.IsNullOrEmpty(path))
                continue;

            bool matchesDevice =
                (keyboardAndMouse &&
                 (path.StartsWith("<Keyboard>", System.StringComparison.OrdinalIgnoreCase) ||
                  path.StartsWith("<Mouse>", System.StringComparison.OrdinalIgnoreCase))) ||
                (gamepad && path.StartsWith("<Gamepad>", System.StringComparison.OrdinalIgnoreCase));

            if (!matchesDevice)
                continue;

            string display = action.GetBindingDisplayString(i);
            if (!string.IsNullOrWhiteSpace(display))
                return display;
        }

        string unfilteredDisplay = action.GetBindingDisplayString();
        if (!string.IsNullOrWhiteSpace(unfilteredDisplay))
            return unfilteredDisplay;

        return keyboardAndMouse || string.IsNullOrEmpty(scheme) ? "F" : "Interact";
    }

    // Check whether the equipped gun can release control for another action.
    private bool TryPrepareForPriorityAction()
    {
        return _playerCurrentGun == null || _playerCurrentGun.TryPrepareForPriorityAction();
    }

    // PAUSE AND MOVEMENT INPUT
    // Pass the pause request to the gameplay menu.
    public void OnPause(CallbackContext ctx)
    {
        if (ctx.started &&
            GameManager.Instance != null &&
            !GameManager.Instance.PlayerDead)
        {
            if (_playerInput != null)
            {
                GameManager.Instance.Player0IsUsingKeyboardOrMouse =
                    _playerInput.currentControlScheme == "Keyboard&Mouse";
            }

            if (_gameplayMenus != null)
                _gameplayMenus.Pause();
        }
    }

    public void OnCrouchController(CallbackContext ctx)
    {
        if (ctx.started && _playerMove != null && TryPrepareForPriorityAction())
        {
            _toggleCrouchController = !_toggleCrouchController;

            if (_toggleCrouchController)
                _playerMove.Crouch(false);
            else
                _playerMove.UnCrouch();
        }
    }

    public void OnCrouchKeyboard(CallbackContext ctx)
    {
        if (_playerMove == null ||
            (GameManager.Instance != null &&
             GameManager.Instance.RoundMenuOpen))
        {
            return;
        }

        if (ctx.started && TryPrepareForPriorityAction())
        {
            _playerMove.Crouch(false);
            _toggleCrouchKeyboard = true;
        }

        if (ctx.canceled)
        {
            _playerMove.UnCrouch();
            _toggleCrouchKeyboard = false;
        }
    }

    // Queue a jump only when the menu is closed and the current weapon action allows it.
    public void OnJump(CallbackContext ctx)
    {
        if (_playerMove != null &&
            !(GameManager.Instance != null &&
              GameManager.Instance.RoundMenuOpen) &&
            (ctx.started || ctx.performed) &&
            _playerMove.CanJump &&
            TryPrepareForPriorityAction())
        {
            _playerMove.JumpQueued = true;
        }
    }

    // Handle the controller button shared by reload and interaction.
    public void OnReloadInteract(CallbackContext ctx)
    {
        if (GameManager.Instance != null &&
            GameManager.Instance.RoundMenuOpen)
        {
            if (ctx.canceled)
            {
                if (_newPlayerInteraction != null)
                    _newPlayerInteraction.InteractHeld = false;

                CancelControllerReloadInput();
            }
            return;
        }

        if (ctx.started)
        {
            _controllerTimerToInteract = 0f;
            _startControllerInteractTimer = true;
            _interactFired = false;
            _controllerBloodReloadStarted = false;
            _controllerInteractionChecked = false;
            //  GetCurrentGun=Remember which gun received the initial press.
            _controllerReloadGun = GetCurrentGun();

            if (_controllerReloadGun != null)
                _controllerReloadGun.SetReloadButtonHeld(true);

            if (_newPlayerInteraction != null)
                _newPlayerInteraction.InteractHeld = true;
        }

        if (ctx.canceled)
        {
            _startControllerInteractTimer = false;

            if (_newPlayerInteraction != null)
            {
                _newPlayerInteraction.InteractHeld = false;
                _newPlayerInteraction.InteractQueued = false;
            }

            if (_controllerReloadGun != null)
            {
                _controllerReloadGun.SetReloadButtonHeld(false);

                if (_controllerBloodReloadStarted)
                    _controllerReloadGun.StopBloodReload();
            }

            _startReload = !_interactFired && !_controllerBloodReloadStarted;
            _controllerReloadGun = null;
            _controllerBloodReloadStarted = false;
            _controllerInteractionChecked = false;
        }
    }

    // KEYBOARD RELOAD
    // Track the keyboard press and release so a tap can reload normally and a hold can spend health.
    public void OnReload(CallbackContext ctx)
    {
        bool cursorMode =
            GameManager.Instance != null &&
            GameManager.Instance.RoundMenuOpen;

        if (ctx.started)
        {
            if (cursorMode ||
                (_playerCurrentGun != null &&
                 (_playerCurrentGun.KnifeActive || _playerCurrentGun.GrenadeActive)))
            {
                return;
            }

            _keyboardReloadGun = GetCurrentGun();
            if (_keyboardReloadGun == null)
                return;

            _keyboardReloadHeld = true;
            _keyboardReloadHeldTime = 0f;
            _keyboardBloodReloadAttempted = false;
            _keyboardBloodReloadStarted = false;
            _keyboardReloadGun.SetReloadButtonHeld(true);
            return;
        }

        if (ctx.canceled)
            FinishKeyboardReloadInput(!cursorMode);
    }

    // Check when a held reload becomes a Blood Reload request.
    private void UpdateKeyboardReloadHold(bool cursorMode)
    {
        if (!_keyboardReloadHeld)
            return;

        if (cursorMode || _keyboardReloadGun == null ||
            _playerCurrentGun == null ||
            _playerCurrentGun.CurrentGun != _keyboardReloadGun.gameObject)
        {
            FinishKeyboardReloadInput(false);
            return;
        }

        _keyboardReloadHeldTime += Time.deltaTime;

        if (!_keyboardBloodReloadAttempted &&
            _keyboardReloadHeldTime >= Mathf.Max(0.05f, _bloodReloadHoldThreshold))
        {
            _keyboardBloodReloadAttempted = true;
            _keyboardBloodReloadStarted = _keyboardReloadGun.TryStartBloodReload();
        }
    }

    // Resolve a short tap and end any active hold.
    private void FinishKeyboardReloadInput(bool allowNormalReload)
    {
        if (!_keyboardReloadHeld)
            return;

        if (_keyboardReloadGun != null)
        {
            _keyboardReloadGun.SetReloadButtonHeld(false);

            if (_keyboardBloodReloadStarted)
                _keyboardReloadGun.StopBloodReload();
            else if (allowNormalReload)
                _keyboardReloadGun.ReloadQueued = true;
        }

        _keyboardReloadHeld = false;
        _keyboardReloadHeldTime = 0f;
        _keyboardBloodReloadAttempted = false;
        _keyboardBloodReloadStarted = false;
        _keyboardReloadGun = null;
    }

    // Clear the pending controller hold when the shared button can no longer trigger a reload.
    private void CancelControllerReloadInput()
    {
        _startControllerInteractTimer = false;
        _startReload = false;

        if (_controllerReloadGun != null)
        {
            _controllerReloadGun.SetReloadButtonHeld(false);

            if (_controllerBloodReloadStarted)
                _controllerReloadGun.StopBloodReload();
        }

        _controllerReloadGun = null;
        _controllerBloodReloadStarted = false;
        _controllerInteractionChecked = false;
        _interactFired = true;
    }

    // INTERACTION
    // Expose a single press for purchases and a held state for ongoing repairs.
    public void OnInteract(CallbackContext ctx)
    {
        if (_newPlayerInteraction == null)
            return;

        if (ctx.canceled)
        {
            _newPlayerInteraction.InteractHeld = false;
            _newPlayerInteraction.InteractQueued = false;
            return;
        }

        if (!ctx.started)
            return;

        if (GameManager.Instance != null &&
            GameManager.Instance.RoundMenuOpen)
        {
            return;
        }

        _newPlayerInteraction.InteractHeld = true;

        if (_newPlayerInteraction.InteractionTest(
            out IInteractable interactable))
        {
            if (interactable.CanInteract(
                _newPlayerInteraction.InteractText,
                _newPlayerInteraction) &&
                !(interactable is IHoldInteractable))
            {
                _newPlayerInteraction.InteractQueued = true;
            }
        }
    }

    // MOVEMENT AND COMBAT INPUT
    // Store the movement vector for PlayerMove to use during physics updates.
    public void OnMove(CallbackContext ctx)
    {
        if (_playerMove == null)
            return;

        _playerMove.PlayerDir = ctx.ReadValue<Vector2>();
    }

    public void OnLook(CallbackContext ctx)
    {
        if (_playerCamera == null)
            return;

        bool cursorMode =
            GameManager.Instance != null &&
            GameManager.Instance.RoundMenuOpen;

        _playerCamera.PlayerLookVector = cursorMode
            ? Vector2.zero
            : ctx.ReadValue<Vector2>();
    }

    // Forward fire input to the current weapon when gameplay input is allowed.
    public void OnShoot(CallbackContext ctx)
    {
        if (GameManager.Instance != null &&
            GameManager.Instance.RoundMenuOpen)
        {
            _isShootHeld = false;

            RaycastGun blockedGun = GetCurrentGun();

            if (blockedGun != null)
                blockedGun.InputShooting = false;

            return;
        }

        RaycastGun gun = GetCurrentGun();

        if (gun == null)
            return;

        if (gun.GunSettings.AllowButtonHold)
        {
            if (ctx.started || ctx.performed)
            {
                _isShootHeld = true;
            }
            else if (ctx.canceled)
            {
                _isShootHeld = false;
                gun.InputShooting = false;
            }
        }
        else
        {
            if (ctx.started && !_shootInputHandled)
            {
                gun.InputShooting = true;
                _shootInputHandled = true;
            }
            else if (ctx.canceled)
            {
                _shootInputHandled = false;
            }
        }
    }

    public void OnSlide(CallbackContext ctx)
    {
        if (ctx.started &&
            _playerMove != null &&
            !(GameManager.Instance != null &&
              GameManager.Instance.RoundMenuOpen) &&
            TryPrepareForPriorityAction())
        {
            _playerMove.TrySlide();
        }
    }

    public void OnAim(CallbackContext ctx)
    {
        bool aimRequested =
            !(GameManager.Instance != null &&
              GameManager.Instance.RoundMenuOpen) &&
            ctx.ReadValueAsButton();

        if (!aimRequested)
        {
            _isAimHeld = false;
            return;
        }

        _isAimHeld = TryPrepareForPriorityAction();
    }

    public void OnSprint(CallbackContext ctx)
    {
        if (ctx.started)
        {
            _isSprinting = TryPrepareForPriorityAction();
        }
        else if (ctx.canceled)
        {
            _isSprinting = false;
        }
    }

    public void OnSprintToggle(CallbackContext ctx)
    {
        if (ctx.started)
        {
            _isSprinting = TryPrepareForPriorityAction();
        }
    }

    // WEAPON SELECTION
    // Queue a direct weapon choice instead of cycling through both slots.
    public void OnSwitchToPrimaryGun(CallbackContext ctx)
    {
        if (ctx.started &&
            _playerCurrentGun != null &&
            _playerCurrentGun.CurrentGunIsSecondary())
        {
            _playerCurrentGun.SwitchToPrimaryGun = true;
        }
    }

    public void OnSwitchToSecondaryGun(CallbackContext ctx)
    {
        if (ctx.started &&
            _playerCurrentGun != null &&
            !_playerCurrentGun.CurrentGunIsSecondary())
        {
            _playerCurrentGun.SwitchToPrimaryGun = false;
        }
    }

    public void OnSwitchAnyGunController(CallbackContext ctx)
    {
        if (ctx.started &&
            _playerCurrentGun != null &&
            !_playerCurrentGun.GunSwitching)
        {
            _playerCurrentGun.SwitchToAnyGunController = true;
        }
    }

    public void OnSwitchAnyGunMouse(CallbackContext ctx)
    {
        if (_playerCurrentGun == null)
            return;

        _playerCurrentGun.SwitchToAnyGunMouse =
            ctx.ReadValue<float>() != 0f;
    }

    // REVIVE AND EQUIPMENT
    // Queue a timing check for the revive challenge.
    public void OnReviveActivate(CallbackContext ctx)
    {
        if (ctx.started &&
            GameManager.Instance != null &&
            GameManager.Instance.PlayerDead &&
            _gameplayMenus != null &&
            _gameplayMenus.ReviveQTE != null)
        {
            ReviveQTE reviveQTE =
                _gameplayMenus.ReviveQTE.GetComponent<ReviveQTE>();

            if (reviveQTE != null && !reviveQTE.InputQueued)
                reviveQTE.InputQueued = true;
        }
    }

    // Use the press to prepare the grenade and the release to request a throw.
    public void OnGrenade(CallbackContext ctx)
    {
        if (_playerCurrentGun == null ||
            (GameManager.Instance != null &&
             GameManager.Instance.RoundMenuOpen))
        {
            return;
        }

        if (ctx.started &&
            !_playerCurrentGun.GrenadeActive &&
            !_playerCurrentGun.KnifeActive)
        {
            _playerCurrentGun.GrenadePull();
        }
        else if (ctx.canceled &&
                 _playerCurrentGun.GrenadeActive)
        {
            if (_playerCurrentGun.GrenadeScript != null)
                _playerCurrentGun.GrenadeScript.RequestThrow();
        }
    }

    // Request a melee swing when the current weapon can give up control.
    public void OnKnife(CallbackContext ctx)
    {
        if (ctx.started &&
            _playerCurrentGun != null &&
            !_playerCurrentGun.GrenadeActive &&
            !_playerCurrentGun.KnifeActive &&
            !(GameManager.Instance != null &&
              GameManager.Instance.RoundMenuOpen))
        {
            _playerCurrentGun.KnifeAttack();
        }
    }
}