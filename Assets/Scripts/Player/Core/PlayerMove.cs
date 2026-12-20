/// Moves the player and handles sprinting, jumps, slopes, crouching and slides.
/// StateHandler chooses speed and stance. FixedUpdate applies movement to the Rigidbody and checks steps.

using System.Collections;
using UnityEngine;
public class PlayerMove : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float _walkSpeed;
    [SerializeField] private float _sprintSpeed;
    [SerializeField] private float _groundDrag;
    [SerializeField] private float _walkSpeedSmoothness = 12;
    [SerializeField] private float _sprintSpeedSmoothness = 6;
    public float MaxSprintStamina = 4;
    [SerializeField] private float _timePlayerSprintEnabled = 1.5f;

    [Header("Player Step Height")]
    [SerializeField] private float _stepHeight = 0.4f;
    [SerializeField] private float _stepLerpSpeed = 12f;
    [SerializeField] private float _stepCheckMargin = 0.05f;
    [SerializeField] private float _minStepHeight = 0.02f;
    [SerializeField] private CapsuleCollider _playerCollider;

    private bool _isStepping;
    private float _stepTargetY;
    private Vector3 _stepEntryFlatVel;

    private Vector3 _debugLowerOrigin;
    private Vector3 _debugUpperOrigin;
    private Vector3 _debugDownOrigin;
    private Vector3 _debugDirection;

    [Header("Jumping")]
    [SerializeField] private float _jumpForce;
    [SerializeField] private float _jumpCooldown;
    [SerializeField] private float _airMultiplier;

    [Header("Crouching")]
    [SerializeField] private float _crouchSpeed;
    [SerializeField] private float _crouchHeight;
    [SerializeField] private float _crouchYScale;
    [SerializeField] private float _crouchLerpDuration;
    [SerializeField] private float _crouchScaleSmoothness = 8f;

    [Header("Sliding")]
    [SerializeField] private float _maxSlideTime;
    [SerializeField] private float _slideJumpForce;
    [SerializeField] private float _lerpGunTime;
    [SerializeField] private float _slideDirSmoothness = 5f;
    [SerializeField] private float _slideJumpDelay = 0.2f;

    private float _slideTimer;
    private float _startYScale;
    private bool _readyToJump;
    private float _moveSpeed;
    private float _slideJumpTimer;

    [Header("Ground Check")]
    [SerializeField] private float _playerHeight;
    [SerializeField] private LayerMask _groundMask;

    [Header("Slope Handling")]
    [SerializeField] private float _maxSlopeAngle;
    private RaycastHit _slopeHit;
    private bool _exitingSlope;

    [Header("PlayerStates")]
    public MovementState State;
    public bool CanMove;
    public bool CanJump;
    public bool CanSprint;
    public bool SprintQueued;
    public bool SlidingQueued;
    public bool JumpQueued;

    [Header("PlayerInput")]
    public Vector2 PlayerDir;

    [Header("Player Live Values")]
    public float CurrentSprintStamina = 4;

    [Header("Perk Runtime")]
    [SerializeField, Range(1f, 2f)] private float fastLaneMovementMultiplier = 1.07f;
    [SerializeField, Range(1f, 2f)] private float fastLaneSlideSpeedMultiplier = 1.15f;
    private float _baseMaxSprintStamina;
    private int _fastLaneTier;

    public int FastLaneTier => _fastLaneTier;
    public bool IsFallDamageImmune => _fastLaneTier >= 3;

    private Vector3 _moveDir;
    private Vector3 _smoothMoveDir;

    private Rigidbody _rb;

    private bool _isCrouching;
    [HideInInspector] public bool IsSliding;
    [HideInInspector] public bool JumpSlide;
    private bool _slideJump;
    private bool _slideJumpToggle;

    private Transform _playerMesh;

    private Vector2 _slideDir;
    private Vector2 _smoothSlideDir;

    private Transform _weaponHolder;

    private Coroutine _gunRotationCoroutine;
    private Coroutine _scaleCoroutine;

    [HideInInspector]
    public enum MovementState
    {
        walking,
        sprinting,
        crouching,
        sliding,
        outSliding,
        air,
        idle
    }

    private void Awake()
    {
        _weaponHolder = transform.Find("CameraHolder").transform.Find("CameraRecoil").
            transform.Find("GunCamera").transform.Find("WeaponHolder");

        _playerMesh = transform.Find("PlayerMesh");
    }

    void Start()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.freezeRotation = true;
        _readyToJump = true;
        CanJump = false;
        CanSprint = false;
        CanMove = false;
        _startYScale = _playerMesh.localScale.y;

        if (_baseMaxSprintStamina <= 0f)
            _baseMaxSprintStamina = Mathf.Max(0.01f, MaxSprintStamina);
        CurrentSprintStamina = Mathf.Clamp(
            CurrentSprintStamina,
            0f,
            MaxSprintStamina
        );
    }

    // PHYSICS UPDATES
    // Apply movement and slide forces on the physics clock.
    void FixedUpdate()
    {
        if (CanMove)
        {
            if (IsSliding)
            {
                SlidingMovement();
            }
            else if (JumpSlide)
            {
                OutSide();
                MovePlayer();

                if (_slideJumpToggle)
                {
                    _slideJumpToggle = false;
                    StartCoroutine(DelayJumping());
                }
            }
            else
            {
                MovePlayer();
            }
            StepClimb();
        }
    }

    // Read jump and stance changes and update movement limits before the next physics step.
    void Update()
    {
        if (GameManager.Instance.PlayerDead)
        {
            CanMove = false;
            CanSprint = false;
            CanJump = false;
        }
        else
        {
            CanMove = true;
            CanJump = true;
        }

        JumpInput();
        SpeedControl();
        StateHandler();
        StaminaHandler();

        if (State == MovementState.sprinting &&
            !GameManager.Instance.PlayerDead &&
            PerkSystemManager.Instance != null)
        {
            PerkSystemManager.Instance.TryActivateDraftDodger(transform.position);
        }

        if (IsSliding)
        {
            _slideJumpTimer += Time.deltaTime;
        }
        else
        {
            _slideJumpTimer = 0f;
        }

        if (GroundCheck())
        {
            _rb.linearDamping = _groundDrag;
        }
        else
        {
            _rb.linearDamping = 0;
        }

        DebugRays();
    }

    // Check whether the player can start another jump.
    private void JumpInput()
    {
        if (JumpQueued)
        {
            JumpQueued = false;
            if (CanJump && GroundCheck() && _readyToJump && !_isCrouching)
            {
                if (IsSliding && _slideJumpTimer < _slideJumpDelay) return;

                _readyToJump = false;

                bool wasSliding = IsSliding;

                if (wasSliding)
                {
                    IsSliding = false;
                    _slideJump = true;
                    JumpSlide = true;
                    _slideJumpToggle = true;

                    if (_scaleCoroutine != null)
                    {
                        StopCoroutine(_scaleCoroutine);
                        _scaleCoroutine = null;
                    }

                    UnCrouch();
                }

                Jump(wasSliding);
                Invoke(nameof(ResetJump), _jumpCooldown);
            }
        }
    }

    // Choose a movement state before applying its speed limits.
    private void StateHandler()
    {
        float movementMultiplier = _fastLaneTier >= 1
            ? fastLaneMovementMultiplier
            : 1f;

        float slideSpeedMultiplier = _fastLaneTier >= 2
            ? fastLaneSlideSpeedMultiplier
            : movementMultiplier;

        if (IsSliding)
        {
            State = MovementState.sliding;
            _moveSpeed = _sprintSpeed * slideSpeedMultiplier;
        }
        else if (JumpSlide)
        {
            State = MovementState.outSliding;
            _moveSpeed = _sprintSpeed * movementMultiplier;
        }
        else if (_isCrouching)
        {
            State = MovementState.crouching;
            _moveSpeed = _crouchSpeed * movementMultiplier;
        }
        else if (GroundCheck() && SprintQueued && PlayerDir.y > 0 && CanSprint)
        {
            State = MovementState.sprinting;
            _moveSpeed = _sprintSpeed * movementMultiplier;
        }
        else if (GroundCheck() && PlayerDir != Vector2.zero)
        {
            State = MovementState.walking;
            _moveSpeed = _walkSpeed * movementMultiplier;
        }
        else if (GroundCheck())
        {
            State = MovementState.idle;
        }
        else
        {
            State = MovementState.air;
        }
    }

    // Apply Fast Lane bonuses using the original sprint capacity.
    public void SetFastLaneTier(int tier)
    {
        SetFastLaneTier(tier, 1.07f, 1.15f);
    }

    // Rebuild sprint capacity from the original value so repeated upgrades cannot stack.
    public void SetFastLaneTier(
        int tier,
        float movementMultiplier,
        float slideSpeedMultiplier)
    {
        tier = Mathf.Clamp(tier, 0, 3);

        fastLaneMovementMultiplier = Mathf.Max(1f, movementMultiplier);
        fastLaneSlideSpeedMultiplier = Mathf.Max(1f, slideSpeedMultiplier);

        if (_baseMaxSprintStamina <= 0f)
            _baseMaxSprintStamina = Mathf.Max(0.01f, MaxSprintStamina);

        _fastLaneTier = tier;
        MaxSprintStamina = _baseMaxSprintStamina;

        if (tier >= 1)
        {
            CurrentSprintStamina = MaxSprintStamina;
            CanSprint = GameManager.Instance == null || !GameManager.Instance.PlayerDead;
        }
        else
        {
            CurrentSprintStamina = Mathf.Clamp(CurrentSprintStamina, 0f, MaxSprintStamina);
        }
    }

    public void SetFastLaneTier(
        int tier,
        float movementMultiplier,
        float ignoredSprintDurationMultiplier,
        float slideSpeedMultiplier)
    {
        SetFastLaneTier(tier, movementMultiplier, slideSpeedMultiplier);
    }

    // SPRINT STAMINA
    // Spend stamina while sprinting and recover it according to the current perk settings.
    private void StaminaHandler()
    {
        if (_fastLaneTier >= 1)
        {
            CurrentSprintStamina = MaxSprintStamina;
            CanSprint = GameManager.Instance == null || !GameManager.Instance.PlayerDead;
            return;
        }

        if (CurrentSprintStamina >= _timePlayerSprintEnabled && GameManager.Instance.PlayerDead != true)
        {
            CanSprint = true;
        }
        else if (CurrentSprintStamina <= 0f)
        {
            CurrentSprintStamina = 0f;
            CanSprint = false;
        }
        else if (CurrentSprintStamina > MaxSprintStamina)
        {
            CurrentSprintStamina = MaxSprintStamina;
        }

        if (State == MovementState.sprinting && CurrentSprintStamina > 0f)
        {
            CurrentSprintStamina = Mathf.Max(0f, CurrentSprintStamina - Time.deltaTime);
        }
        else if (State != MovementState.sprinting && CurrentSprintStamina < MaxSprintStamina)
        {
            CurrentSprintStamina = Mathf.Min(MaxSprintStamina, CurrentSprintStamina + Time.deltaTime);
        }
    }

    // MOVEMENT FORCES
    // Turn directional input into forces and account for the surface under the player.
    private void MovePlayer()
    {
        float horizontalScale = (State == MovementState.sprinting) ? 0.5f : 1f;
        _moveDir = transform.forward * PlayerDir.y + transform.right * (PlayerDir.x * horizontalScale);

        float lerpSpeed;
        if (State == MovementState.idle && OnSlope())
            lerpSpeed = _walkSpeedSmoothness * 2f;
        else
            lerpSpeed = (State == MovementState.sprinting) ? _sprintSpeedSmoothness : _walkSpeedSmoothness;

        _smoothMoveDir = Vector3.Lerp(_smoothMoveDir, _moveDir, Time.fixedDeltaTime * lerpSpeed);
        Vector3 clampedDir = Vector3.ClampMagnitude(_smoothMoveDir, 1f);

        if (OnSlope())
        {
            _rb.AddForce(GetSlopeMoveDir(clampedDir) * _moveSpeed * 20f, ForceMode.Force);

            if (_rb.linearVelocity.y > 0 && State == MovementState.outSliding)
            {
                _rb.AddForce(Vector3.down * 40f, ForceMode.Force);
            }

            Vector3 gravityCounterForce = -Physics.gravity * (1f - Vector3.Dot(Vector3.up, _slopeHit.normal));
            _rb.AddForce(gravityCounterForce, ForceMode.Force);
        }
        else if (GroundCheck())
        {
            _rb.AddForce(clampedDir * _moveSpeed * 10f, ForceMode.Force);
        }
        else
        {
            _rb.AddForce(clampedDir * _moveSpeed * 10f * _airMultiplier, ForceMode.Force);
        }

        _rb.useGravity = true;
    }

    // STEP CLIMBING
    // Probe ahead for a walkable step before raising the player.
    private void StepClimb()
    {
        if (_exitingSlope)
        {
            _isStepping = false;
            return;
        }

        bool hasInput = PlayerDir != Vector2.zero || IsSliding;
        if (!hasInput)
        {
            _isStepping = false;
            return;
        }

        DetectStep();

        if (_isStepping)
        {
            LerpToStep();
        }
    }

    // Check for a low obstacle with enough space above it.
    private void DetectStep()
    {
        if (!GroundCheck()) return;

        Vector3 dir;
        if (IsSliding)
        {
            dir = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
        }
        else
        {
            dir = transform.forward * PlayerDir.y + transform.right * PlayerDir.x;
        }
        dir.Normalize();
        _debugDirection = dir;

        Vector3 flatVel = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
        float checkDist = GetStepRadius() + _stepCheckMargin + flatVel.magnitude * Time.fixedDeltaTime;

        float feetY = _playerCollider.bounds.min.y;
        Vector3 feet = new Vector3(transform.position.x, feetY, transform.position.z);
        float feetToRoot = transform.position.y - feetY;

        Vector3 lowerOrigin = feet + Vector3.up * 0.05f;
        _debugLowerOrigin = lowerOrigin;
        if (!Physics.Raycast(lowerOrigin, dir, out RaycastHit lowerHit, checkDist, _groundMask))
        {
            return;
        }

        if (lowerHit.normal.y > 0.3f)
        {
            return;
        }

        Vector3 upperOrigin = feet + Vector3.up * _stepHeight;
        _debugUpperOrigin = upperOrigin;
        if (Physics.Raycast(upperOrigin, dir, checkDist, _groundMask))
            return;

        Vector3 downOrigin = feet + dir * lowerHit.distance + Vector3.up * _stepHeight;
        _debugDownOrigin = downOrigin;
        if (!Physics.Raycast(downOrigin, Vector3.down, out RaycastHit topHit, _stepHeight, _groundMask,
                QueryTriggerInteraction.Ignore))
            return;

        float rise = topHit.point.y - feet.y;
        if (rise < _minStepHeight || rise > _stepHeight)
        {
            return;
        }

        float targetY = topHit.point.y + feetToRoot;
        if (!_isStepping || targetY > _stepTargetY)
        {
            if (!_isStepping) _stepEntryFlatVel = flatVel;

            _stepTargetY = targetY;
            _isStepping = true;
        }
    }

    private float GetStepRadius()
    {
        return _playerCollider.radius * Mathf.Max(Mathf.Abs(_playerCollider.transform.localScale.x), Mathf.Abs(_playerCollider.transform.localScale.z));
    }

    // Smooth the height change as the player climbs the step.
    private void LerpToStep()
    {
        float newY = Mathf.Lerp(_rb.position.y, _stepTargetY, _stepLerpSpeed * Time.fixedDeltaTime);

        if (Mathf.Abs(_stepTargetY - newY) < 0.005f)
        {
            newY = _stepTargetY;
            _isStepping = false;
        }

        _rb.position = new Vector3(_rb.position.x, newY, _rb.position.z);

        Vector3 vel = _rb.linearVelocity;
        if (vel.y < 0f)
        {
            vel.y = 0f;
        }

        if (IsSliding)
        {
            Vector3 flat = new Vector3(vel.x, 0f, vel.z);
            if (flat.magnitude < _stepEntryFlatVel.magnitude)
            {
                vel.x = _stepEntryFlatVel.x;
                vel.z = _stepEntryFlatVel.z;
            }
        }

        _rb.linearVelocity = vel;
    }

    private void OutSide()
    {
        _rb.useGravity = true;

        if (GroundCheck() && !_slideJump)
        {
            JumpSlide = false;
            if (SlidingQueued && PlayerDir.y > 0)
            {
                SlidingQueued = false;
                _slideDir = PlayerDir;
                Crouch(true);
            }
        }
    }

    // Limit movement speed for the current state.
    private void SpeedControl()
    {
        if (OnSlope() && !_exitingSlope)
        {
            if (_rb.linearVelocity.magnitude > _moveSpeed)
            {
                _rb.linearVelocity = _rb.linearVelocity.normalized * _moveSpeed;
            }
        }
        else
        {
            Vector3 flatVel = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);

            if (flatVel.magnitude > _moveSpeed)
            {
                Vector3 limitedVel = flatVel.normalized * _moveSpeed;
                _rb.linearVelocity = new Vector3(limitedVel.x, _rb.linearVelocity.y, limitedVel.z);
            }
        }
    }

    // JUMPING
    // Apply the upward impulse and start the delay before another jump is allowed.
    private void Jump(bool wasSliding = false)
    {
        _exitingSlope = true;

        _rb.linearVelocity = new Vector3(_rb.linearVelocity.x, 0, _rb.linearVelocity.z);

        bool reducedJump = GoingDownSlope() && OnSlope() && GroundCheck();

        _rb.AddForce(transform.up * (reducedJump ? _jumpForce : (wasSliding ? _slideJumpForce : _jumpForce)), ForceMode.Impulse);
    }

    private void ResetJump()
    {
        _readyToJump = true;

        _exitingSlope = false;
    }

    // GROUND AND SLOPE CHECKS
    // Cast below the player using the ground mask to check for a supporting surface.
    public bool GroundCheck()
    {
        return Physics.Raycast(transform.position, Vector3.down, _playerHeight * 0.5f + 0.2f, _groundMask);
    }

    // Keep the surface normal for movement and reject slopes beyond the maximum angle.
    public bool OnSlope()
    {
        if (Physics.Raycast(transform.position, Vector3.down, out _slopeHit, _playerHeight * 0.5f + 0.3f))
        {
            float angle = Vector3.Angle(Vector3.up, _slopeHit.normal);
            return angle < _maxSlopeAngle && angle != 0;
        }
        return false;
    }

    public bool GoingDownSlope()
    {
        if (!OnSlope()) return false;

        Vector3 flatVel = new Vector3(_rb.linearVelocity.x, 0, _rb.linearVelocity.z);
        if (flatVel.magnitude < 0.1f) return false;

        return GetSlopeMoveDir(flatVel.normalized).y < -0.05f;
    }

    // Project the movement direction onto the slope.
    public Vector3 GetSlopeMoveDir(Vector3 dir)
    {
        return Vector3.ProjectOnPlane(dir, _slopeHit.normal).normalized;
    }

    // SLIDING AND CROUCHING
    // End the slide when time runs out or the player loses too much speed.
    private void SlidingMovement()
    {
        _smoothSlideDir = Vector2.Lerp(_smoothSlideDir, _slideDir, Time.fixedDeltaTime * _slideDirSmoothness);

        Vector3 inputDir = transform.forward * _smoothSlideDir.y + transform.right * _smoothSlideDir.x;

        if (OnSlope() || _rb.linearVelocity.y > -0.1f)
        {
            _rb.AddForce(inputDir.normalized * _moveSpeed * 10f, ForceMode.Force);
        }
        else
        {
            _rb.AddForce(GetSlopeMoveDir(inputDir) * _moveSpeed * 10f, ForceMode.Force);
        }

        if (_slideTimer <= 0 || _rb.linearVelocity.magnitude < 1.5f)
        {
            UnCrouch();
        }

        _slideTimer -= Time.deltaTime;
    }

    // Lower the player and adjust the weapon pose for a crouch or slide.
    public void Crouch(bool sliding)
    {
        if (sliding)
        {
            IsSliding = true;
            _slideTimer = _maxSlideTime;

            SetGunRotation(new Vector3(0, 0, 30));

            _slideDir = PlayerDir;

            Vector3 flatVel = new Vector3(_rb.linearVelocity.x, 0, _rb.linearVelocity.z).normalized;
            Vector3 localVel = transform.InverseTransformDirection(flatVel);
            _smoothSlideDir = new Vector2(localVel.x, localVel.z);
        }
        else
        {
            _isCrouching = true;
        }
        if (_scaleCoroutine != null) StopCoroutine(_scaleCoroutine);
        _scaleCoroutine = StartCoroutine(LerpPlayerScale(_crouchYScale));
        _rb.AddForce(Vector3.down * 5f, ForceMode.Impulse);
    }

    // Return the player and weapon towards their standing pose.
    public void UnCrouch()
    {
        IsSliding = false;
        _isCrouching = false;
        if (_scaleCoroutine != null) StopCoroutine(_scaleCoroutine);
        _scaleCoroutine = StartCoroutine(LerpPlayerScale(_startYScale));
        SetGunRotation(Vector3.zero);
    }

    // Check the slide conditions before changing stance.
    public void TrySlide()
    {
        if (_isCrouching) return;

        if (State == MovementState.outSliding)
        {
            SlidingQueued = true;
        }
        else if (GroundCheck() && State == MovementState.sprinting && PlayerDir.y > 0)
        {
            _slideDir = PlayerDir;
            Crouch(true);
        }
    }

    IEnumerator DelayJumping()
    {
        yield return new WaitForSeconds(0.3f);
        _slideJump = false;
    }

    // STANCE TRANSITIONS
    // Start the weapon rotation change that accompanies a stance transition.
    private void SetGunRotation(Vector3 gunRot)
    {
        if (_gunRotationCoroutine != null)
            StopCoroutine(_gunRotationCoroutine);
        _gunRotationCoroutine = StartCoroutine(LerpGunRotation(gunRot));
    }

    IEnumerator LerpPlayerScale(float targetYScale)
    {
        while (Mathf.Abs(_playerMesh.localScale.y - targetYScale) > 0.001f)
        {
            float newY = Mathf.Lerp(_playerMesh.localScale.y, targetYScale, Time.deltaTime * _crouchScaleSmoothness);
            _playerMesh.localScale = new Vector3(_playerMesh.localScale.x, newY, _playerMesh.localScale.z);
            yield return null;
        }
        _playerMesh.localScale = new Vector3(_playerMesh.localScale.x, targetYScale, _playerMesh.localScale.z);
    }

    IEnumerator LerpGunRotation(Vector3 gunRot)
    {
        float elapsedTime = 0;

        while (elapsedTime < _lerpGunTime)
        {
            _weaponHolder.localRotation = Quaternion.Lerp(_weaponHolder.localRotation, Quaternion.Euler(gunRot), elapsedTime / _lerpGunTime);
            elapsedTime += Time.deltaTime;
            yield return null;
        }

        _weaponHolder.localRotation = Quaternion.Euler(gunRot);
    }

    // DEBUG VIEW
    // Draw the movement probes to help tune ground and step detection in the scene.
    private void DebugRays()
    {
        Debug.DrawRay(_debugLowerOrigin, _debugDirection, Color.green);
        Debug.DrawRay(_debugUpperOrigin, _debugDirection, Color.green);
        Debug.DrawRay(_debugDownOrigin, Vector3.down, Color.green);
    }
}