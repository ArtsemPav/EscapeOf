using UnityEngine;
using System;
using System.Collections;

[RequireComponent(typeof(CharacterController))]
public class FPSController : MonoBehaviour, ISaveable
{
    [Header("Speed")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float runSpeed = 8f;
    [SerializeField] private float crouchSpeed = 2f;

    [Header("Movement Feel")]
    [SerializeField] private float accelerationTime = 0.12f;
    [SerializeField] private float decelerationTime = 0.07f;

    [Header("Jump and Fall")]
    [SerializeField] private float jumpForce = 7f;
    [SerializeField] private float gravity = -12f;
    [SerializeField] private float initialFallVelocity = -2f;
    [Tooltip("Minimal airborne time (seconds) for a landing to register. Filters out " +
             "micro-leave-ground events (stairs, slopes, small bumps) and the " +
             "isGrounded flicker while sliding along walls.")]
    [SerializeField] private float minAirTimeForLanding = 0.15f;
    [Tooltip("Max surface slope (degrees from horizontal) the player can jump from. " +
             "Blocks jumping while standing on or pressed against angled props " +
             "(leaning wardrobes, tilted panels), which CharacterController still reports as grounded.")]
    [SerializeField] private float maxJumpableSlopeAngle = 45f;

    [Header("Slope Slide (NoStandSurface)")]
    [Tooltip("Acceleration pulling the player down a NoStandSurface slope, m/s^2.")]
    [SerializeField] private float slideAcceleration = 18f;
    [Tooltip("Max speed while sliding off a NoStandSurface, m/s.")]
    [SerializeField] private float maxSlideSpeed = 6f;

    [Header("Crouching")]
    [SerializeField] private float standingHeight = 2f;
    /// <summary>Capsule height while standing. Exposed for scripted sequences that position the player body.</summary>
    public float StandingHeight => standingHeight;
    [SerializeField] private float crouchingHeight = 1f;
    [SerializeField] private float cameraOffset = 0.4f;
    [SerializeField] private float crouchSpeedUp = 6f;

    [Header("Look")]
    [SerializeField] private Transform cameraTransform;

    /// <summary>
    /// Camera transform driven by the look input. Exposed for scripted
    /// cinematics that need to take the camera over (e.g. EndGameSequence).
    /// </summary>
    public Transform CameraTransform => cameraTransform;
    [SerializeField] private float mouseSensitivity = 0.2f;
    [SerializeField] private float pitchSmoothTime = 0.03f;
    [SerializeField] private float strafeTiltAngle = 2f;
    [SerializeField] private float tiltSmoothTime = 0.12f;
    [Tooltip("Camera sensitivity multiplier applied while the player is dragging a drawer/door. " +
             "Lower values let the mouse drive the object without spinning the view.")]
    [SerializeField] [Range(0f, 1f)] private float _dragCameraSensitivityMultiplier = 0.25f;

    [Header("Head Bob")]
    [SerializeField] private float bobFrequency = 6f;
    [SerializeField] private float bobAmplitudeY = 0.05f;
    [SerializeField] private float bobAmplitudeX = 0.025f;
    [SerializeField] private float bobReturnSpeed = 10f;

    [Header("Interaction")]
    public float interactDistance = 2.5f;
    public LayerMask interactableLayer;

    private CharacterController _characterController;
    private IInteractable _currentInteractable;
    private IDraggable _currentDraggable;
    private string _lastHintText;
    private CrosshairMode _lastCrosshairMode;
    private Camera _playerCamera;

    private bool _isGrounded;
    private bool _isCrouching;
    private bool _isRunning;
    private float _verticalVelocity;
    private float _targetHeight;

    // Прыжок: true с момента нажатия пробела до реального приземления.
    // Предотвращает повторный прыжок пока CharacterController.isGrounded
    // ошибочно возвращает true при скольжении по стене.
    private bool _isJumping;

    // Tracks how long the character has been airborne, so the landing
    // event fires only after a real fall — not on isGrounded flicker.
    private float _airTime;

    // Movement inertia
    private Vector3 _horizontalVelocity;
    private Vector3 _velocitySmoothRef;
    private float _speedMultiplier = 1f;

    // True while the spider web slow effect owns the speed multiplier.
    private bool _webSlowActive;

    // Position lock (used to prevent animated objects from pushing the player)
    private bool _positionLocked = false;
    private Vector3 _lockedPosition;
    private bool _inElevator;

    // Active drag states — used to scale camera sensitivity while interacting
    private bool _isPhysicsGrabbing;

    // NoStandSurface slide: the player cannot stand on marked slopes — they are
    // force-ungrounded and pulled down the surface toward the floor.
    private bool _isSliding;
    private Vector3 _slideVelocity;
    private Vector3 _noStandNormal = Vector3.up;

    // Camera look
    private float _targetPitch;
    private float _smoothedPitch;
    private float _pitchSmoothRef;
    private float _currentTilt;
    private float _tiltSmoothRef;

    /// <summary>
    /// When true, HandleLook does nothing — a cinematic owns the camera
    /// rotation (body yaw + camera pitch) and drives it directly.
    /// </summary>
    private bool _cinematicControl;

    /// <summary>
    /// Hands the camera over to a scripted cinematic (rotation fully owned by
    /// the caller) or returns it to normal input-driven control.
    /// </summary>
    public void SetCinematicControl(bool enabled)
    {
        _cinematicControl = enabled;
        if (enabled)
        {
            // Sync internal smoothing state with the current camera rotation
            // so restoring control later does not snap the view.
            Vector3 euler = cameraTransform.localRotation.eulerAngles;
            _smoothedPitch = euler.x > 180f ? euler.x - 360f : euler.x;
            _targetPitch = _smoothedPitch;
            _pitchSmoothRef = 0f;
            _currentTilt = 0f;
            _tiltSmoothRef = 0f;
        }
    }

    // Head bob
    private float _bobTimer;
    private Vector3 _bobOffset;
    private Vector3 _bobOffsetSmoothRef;
    private float _baseCameraLocalY;

    // ── Public state for FootstepController ───────────────────────────────────
    /// <summary>Running value of the head-bob timer (grows with movement).</summary>
    public float BobTimer        => _bobTimer;
    /// <summary>Whether the character is currently touching the ground.</summary>
    public bool  IsGrounded      => _isGrounded;
    /// <summary>Horizontal movement speed this frame.</summary>
    public float HorizontalSpeed => _horizontalVelocity.magnitude;
    /// <summary>Whether the player is in a crouched state.</summary>
    public bool  IsCrouching     => _isCrouching;

    /// <summary>
    /// Fired the frame the player transitions from airborne to grounded.
    /// fallSpeed is the downward speed at impact (positive, m/s) —
    /// usable for scaling landing volume. Only fires after a real fall
    /// (airborne longer than minAirTimeForLanding).
    /// </summary>
    public event Action<float> OnLanded;

    //Croach
    private bool _wantsToStand;

    // ── ISaveable ─────────────────────────────────────────────────────────────

    public string SaveId => "player";

    private Vector3? _pendingPosition;
    private float    _pendingYaw;
    private bool?    _pendingCrouch;

    /// <summary>Serializes player world position, horizontal rotation and crouch state.</summary>
    public string GetSaveData() => JsonUtility.ToJson(new PlayerSaveData
    {
        x           = transform.position.x,
        y           = transform.position.y,
        z           = transform.position.z,
        yaw         = transform.eulerAngles.y,
        isCrouching = _isCrouching,
    });

    /// <summary>Stores pending position. Applied in Start() after CharacterController is ready.</summary>
    public void LoadSaveData(string json)
    {
        var data = JsonUtility.FromJson<PlayerSaveData>(json);
        _pendingPosition = new Vector3(data.x, data.y, data.z);
        _pendingYaw      = data.yaw;
        _pendingCrouch   = data.isCrouching;
    }

    /// <summary>Instantly moves the player to the given position and yaw without physics interaction.</summary>
    public void Teleport(Vector3 position, float yaw)
    {
        // Lazy cache: Teleport can be called before Awake ran (editor-script
        // races, scene-load timing) — the cached reference must exist here.
        if (_characterController == null)
            _characterController = GetComponent<CharacterController>();

        _characterController.enabled = false;
        transform.position = position;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        _targetPitch  = 0f;
        _smoothedPitch = 0f;
        _characterController.enabled = true;
    }

    [Serializable]
    private struct PlayerSaveData
    {
        public float x, y, z, yaw;
        public bool  isCrouching;
    }

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    private void Awake()
    {
        _characterController = GetComponent<CharacterController>();
        _targetHeight = standingHeight;
        // Normalize the camera into the neutral standing pose. The scene file
        // can carry a stale pose if it was saved while a cinematic held the
        // camera in world space (e.g. mid intro) — trusting it desyncs the
        // camera from the capsule (visible as looking through walls).
        _baseCameraLocalY = standingHeight - cameraOffset;
        cameraTransform.localPosition = new Vector3(0f, _baseCameraLocalY, 0f);
        cameraTransform.localRotation = Quaternion.identity;
        _playerCamera = Camera.main;
        SaveManager.Instance?.Register(this);
    }

    private void Start()
    {
        if (_pendingPosition.HasValue)
        {
            Teleport(_pendingPosition.Value, _pendingYaw);
            _pendingPosition = null;

            // Rebuild room visibility from the restored spawn point. Unity does not fire
            // OnTriggerEnter when the player is placed directly inside a trigger volume,
            // so without this the respawn room stays culled (geometry disabled).
            RoomVisibilityManager.Instance?.ReconcileAfterSpawn(transform.position);
        }

        // Restore crouch state BEFORE the first movement frame. Applied instantly
        // (no smooth transition) so a capsule restored standing up inside a
        // low tunnel cannot poke through the ceiling or get the player stuck.
        if (_pendingCrouch.HasValue)
        {
            bool crouch = _pendingCrouch.Value;
            _pendingCrouch = null;
            if (crouch)
            {
                _isCrouching   = true;
                _targetHeight  = crouchingHeight;
                _wantsToStand  = false;
                _characterController.height  = crouchingHeight;
                _characterController.center  = new Vector3(0f, crouchingHeight * 0.5f, 0f);
                _baseCameraLocalY            = crouchingHeight - cameraOffset;
            }
            // Standing is the default state — nothing to restore.
        }
    }

    private void OnEnable()
    {
        if (InputManager.Instance != null)
        {
            InputManager.Instance.OnInteractPerformed += OnInteract;
            InputManager.Instance.OnJumpPerformed += OnJump;
            InputManager.Instance.OnSprintToggled += OnSprint;
            InputManager.Instance.OnMenuPerformed += OnMenuPressed;
        }
    }

    private void OnDisable()
    {
        if (InputManager.Instance != null)
        {
            InputManager.Instance.OnInteractPerformed -= OnInteract;
            InputManager.Instance.OnJumpPerformed -= OnJump;
            InputManager.Instance.OnSprintToggled -= OnSprint;
            InputManager.Instance.OnMenuPerformed -= OnMenuPressed;
        }
        SaveManager.Instance?.Unregister(this);
    }

    private void OnMenuPressed()
    {
     //   UIManager.Instance?.TogglePanel(Escape.UI.PanelType.PauseMenu);
    }

    private void Update()
    {
        // NoStandSurface override: a marked slope (leaning wardrobe etc.) is never
        // a floor. Force-unground BEFORE any grounded-dependent logic runs, so the
        // jump, landing and crouch logic all treat it as thin air.
        _isSliding = ProbeNoStandSurface(out _noStandNormal);
        _isGrounded = _characterController.isGrounded && !_isSliding;

        if (!_inElevator)
        {
            HandleGravity();
            HandleMovement();
            HandleCrouchInput();
            HandleCrouchTransition();
        }
        HandleLook();
        HandleHeadBob();
        HandleInteractionDetection();
        HandleDragInteraction();
        ApplyCameraTransform();
    }

    /// <summary>Enables or disables all player input. Called by InventoryUI when opening/closing inventory.</summary>
    public void SetPlayerInputEnabled(bool enabled) {
        InputManager.Instance?.SetPlayerInputEnabled(enabled);
    }

    /// <summary>
    /// True while a scripted cinematic owns the camera in WORLD space —
    /// ApplyCameraTransform must not overwrite its position/rotation.
    /// </summary>
    private bool _worldSpaceCameraOverride;

    /// <summary>
    /// Gives a cinematic full world-space control of the camera: HandleLook
    /// and ApplyCameraTransform stop touching it until
    /// <see cref="ReturnCameraToWorldToRig"/> is called. While active the
    /// cinematic sets camera.position/rotation (world space) every frame.
    /// </summary>
    public void TakeCameraWorldOverride()
    {
        _worldSpaceCameraOverride = true;
        _cinematicControl = true;
    }

    /// <summary>
    /// Ends the world-space override: the camera snaps back into the rig
    /// (local standing pose) — used when the cinematic hands control back.
    /// </summary>
    public void ReturnCameraWorldToRig()
    {
        _worldSpaceCameraOverride = false;
        cameraTransform.localPosition = new Vector3(0f, _baseCameraLocalY, 0f);
        cameraTransform.localRotation = Quaternion.identity;
    }

    /// <summary>Reads whether the world-space camera override is active.</summary>
    public bool CameraWorldOverrideActive => _worldSpaceCameraOverride;

    private void HandleLook()
    {
        // Cinematics (e.g. EndGameSequence) take the camera over completely —
        // do not fight their scripted rotation with input-driven values.
        if (_cinematicControl)
            return;
        Vector2 lookInput = InputManager.Instance != null ? InputManager.Instance.LookInput : Vector2.zero;
        // Player-facing sensitivity multiplier from the settings menu sits on top
        // of the tuned per-controller base value and the situational multipliers.
        float sensitivity = mouseSensitivity
            * SystemSettings.MouseSensitivity
            * ((_currentDraggable != null || _isPhysicsGrabbing) ? _dragCameraSensitivityMultiplier : 1f)
            * (CameraZoom.Instance != null ? CameraZoom.Instance.SensitivityMultiplier : 1f);
        float mouseX = lookInput.x * sensitivity;
        float mouseY = lookInput.y * sensitivity;

        // Horizontal rotation is instant — standard FPS feel, preserves aim precision
        transform.Rotate(Vector3.up * mouseX);

        // Vertical pitch — slightly smoothed to simulate head mass
        _targetPitch -= mouseY;
        _targetPitch = Mathf.Clamp(_targetPitch, -89f, 89f);
        _smoothedPitch = Mathf.SmoothDamp(_smoothedPitch, _targetPitch, ref _pitchSmoothRef, pitchSmoothTime);

        // Subtle camera roll when strafing — body leans into sideways movement
        Vector2 moveInput = InputManager.Instance != null ? InputManager.Instance.MoveInput : Vector2.zero;
        float targetTilt = -moveInput.x * strafeTiltAngle;
        _currentTilt = Mathf.SmoothDamp(_currentTilt, targetTilt, ref _tiltSmoothRef, tiltSmoothTime);

        cameraTransform.localRotation = Quaternion.Euler(_smoothedPitch, 0f, _currentTilt);
    }

    private void HandleMovement()
    {
        Vector2 moveInput = InputManager.Instance != null ? InputManager.Instance.MoveInput : Vector2.zero;
        float currentSpeed = (_isCrouching ? crouchSpeed : _isRunning ? runSpeed : walkSpeed) * _speedMultiplier;
        Vector3 targetVelocity = (transform.right * moveInput.x + transform.forward * moveInput.y) * currentSpeed;

        // Separate smooth times: quicker deceleration for snappy stops, gradual acceleration for weight
        float smoothTime = moveInput.magnitude > 0.01f ? accelerationTime : decelerationTime;
        _horizontalVelocity = Vector3.SmoothDamp(_horizontalVelocity, targetVelocity, ref _velocitySmoothRef, smoothTime);

        Vector3 finalMove = _horizontalVelocity;
        finalMove.y = _inElevator ? 0f : _verticalVelocity;

        if (_isSliding)
        {
            // Stay pressed to the surface without accumulating fall speed —
            // the slide carries the player down, gravity would just pile up.
            _verticalVelocity = initialFallVelocity;

            // Steepest-descent direction on the marked slope: world-down
            // projected onto the surface plane of the probed normal.
            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, _noStandNormal).normalized;
            _slideVelocity += downhill * (slideAcceleration * Time.deltaTime);
            if (_slideVelocity.magnitude > maxSlideSpeed)
                _slideVelocity = _slideVelocity.normalized * maxSlideSpeed;

            // Added AFTER finalMove.y is set above so the downhill Y component
            // survives: the player is carried down the slope to its bottom
            // edge and then falls the rest of the way to the floor.
            finalMove += _slideVelocity;
        }
        else if (_slideVelocity.sqrMagnitude > 0f)
        {
            // Off the marked surface — bleed the slide speed quickly so the
            // player keeps a bit of momentum leaving the slope, then stops.
            finalMove += _slideVelocity;
            _slideVelocity = Vector3.MoveTowards(
                _slideVelocity, Vector3.zero, slideAcceleration * Time.deltaTime);
        }

        var collisions = _characterController.Move(finalMove * Time.deltaTime);
        if ((collisions & CollisionFlags.Above) != 0)
            _verticalVelocity = initialFallVelocity;

        // Restore XZ position if locked — prevents animated colliders from pushing the player
        if (_positionLocked)
        {
            Vector3 pos = transform.position;
            transform.position = new Vector3(_lockedPosition.x, pos.y, _lockedPosition.z);
        }
    }

    private void HandleHeadBob()
    {
        bool isMoving = _isGrounded && _horizontalVelocity.magnitude > 0.5f;

        if (isMoving)
        {
            // Crouch keeps the same cadence as walking (normalized by crouchSpeed),
            // running stays faster (normalized by walkSpeed, so the higher run
            // speed drives more steps per second). Volume differences per state
            // come from FootstepController (walk/run/crouch volume).
            float cadenceSpeed = _isCrouching ? crouchSpeed : walkSpeed;
            cadenceSpeed *= _speedMultiplier;
            float speedFactor = cadenceSpeed > 0.01f ? _horizontalVelocity.magnitude / cadenceSpeed : 0f;
            _bobTimer += Time.deltaTime * bobFrequency * speedFactor;

            // Y frequency is doubled so one full vertical bob matches one footstep (period = π).
            // X frequency keeps the classic 2:1 ratio (left-right sway per two steps).
            Vector3 targetBob = new Vector3(
                Mathf.Sin(_bobTimer)        * bobAmplitudeX,
                Mathf.Sin(_bobTimer * 2f)   * bobAmplitudeY,
                0f
            );
            _bobOffset = Vector3.SmoothDamp(_bobOffset, targetBob, ref _bobOffsetSmoothRef, 0.05f);
        }
        else
        {
            // Smoothly return camera to neutral when stopping
            _bobOffset = Vector3.SmoothDamp(_bobOffset, Vector3.zero, ref _bobOffsetSmoothRef, 1f / bobReturnSpeed);
        }
    }

    private void HandleCrouchTransition()
    {
        float currentHeight = _characterController.height;
        if (_wantsToStand && _isCrouching) {
            if (CanStandUp()) {
                _targetHeight = standingHeight;
                _wantsToStand = false;
                _isCrouching = false;
            } else {
                // Если не можем встать, остаемся в положении сидя
                _targetHeight = crouchingHeight;
            }
        }

        if (Mathf.Abs(currentHeight - _targetHeight) < 0.01f)
        {
            _characterController.height = _targetHeight;
        }
        else
        {
            float newHeight = Mathf.Lerp(currentHeight, _targetHeight, crouchSpeedUp * Time.deltaTime);
            _characterController.height = newHeight;
        }

        _characterController.center = new Vector3(0f, _characterController.height * 0.5f, 0f);
        _baseCameraLocalY = _characterController.height - cameraOffset;
    }

    // Combines crouch base position and head bob into final camera local position
    private void ApplyCameraTransform()
    {
        // A cinematic owning the camera in WORLD space writes position itself —
        // writing localPosition here would teleport it back to the rig.
        if (_worldSpaceCameraOverride)
            return;

        cameraTransform.localPosition = new Vector3(
            _bobOffset.x,
            _baseCameraLocalY + _bobOffset.y,
            cameraTransform.localPosition.z
        );
    }

    /// <summary>
    /// Two-pass raycast for interaction detection.
    ///
    /// Ray 1 (interactableLayer only): finds the nearest object the player can interact with.
    /// Ray 2 (all layers except interactableLayer and IgnoreRaycast): checks for solid
    ///        obstacles between the camera and the found object. Blocked = no interaction.
    ///
    /// Component resolution order on the hit object:
    ///   1. GetComponent&lt;IDraggable&gt;()             — drawers, doors (direct object only, NO GetComponentInParent
    ///                                                 to avoid claiming child items as part of the parent drawer)
    ///   2. TryGetComponent&lt;IInteractable&gt;()       — PickableItem, code locks, etc.
    ///   3. GetComponentInParent&lt;IInteractable&gt;()  — levers / gauges whose collider lives on a child
    ///
    /// Layer rules:
    ///   • Interactable objects (drawers, doors, pickables, levers) → Interactable Layer
    ///   • Furniture bodies, walls, shelves                         → Default
    ///   • Triggers / zones that must be ignored                    → Ignore Raycast
    ///
    /// WARNING: never put a furniture body (e.g. desk mesh) on Interactable Layer — Ray 2
    /// skips that layer entirely, so the body won't block interaction through closed panels.
    /// </summary>
    private void HandleInteractionDetection()
    {
        if (UIManager.Instance != null && UIManager.Instance.IsAnyPanelOpen)
            return;

        Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);

        // Ray 1 — find the nearest object on the Interactable Layer.
        if (!Physics.Raycast(ray, out RaycastHit interactHit, interactDistance, interactableLayer, QueryTriggerInteraction.Ignore))
        {
            ClearCurrentInteractable();
            return;
        }

        // Ray 2 — obstacle check: any solid non-interactable geometry between the camera
        // and the hit point blocks interaction (e.g. closed shelf, locked door body).
        int obstacleMask = ~interactableLayer.value & ~(1 << 2); // all except interactable layer and IgnoreRaycast
        if (Physics.Raycast(ray, out RaycastHit _, interactHit.distance - 0.001f, obstacleMask, QueryTriggerInteraction.Ignore))
        {
            ClearCurrentInteractable();
            return;
        }

        // Path is clear — resolve the IInteractable / IDraggable component.
        // IDraggable is checked only on the directly hit object so that DrawerDrag on a
        // parent drawer is NOT wrongly claimed when the ray hits a child (e.g. FlashLight).
        // IInteractable uses GetComponentInParent so levers/gauges whose collider is a
        // child still resolve to the script on the parent.
        IInteractable interactable = null;
        IDraggable draggable = interactHit.collider.GetComponent<IDraggable>();
        if (draggable is IInteractable draggableInteractable)
            interactable = draggableInteractable;
        else if (!interactHit.collider.TryGetComponent(out interactable))
            interactable = interactHit.collider.GetComponentInParent<IInteractable>();

        if (interactable != null)
        {
            // If the object signals it cannot currently be interacted with, treat it as
            // non-interactable — clear hint and skip setting _currentInteractable.
            if (!interactable.CanInteract())
            {
                ClearCurrentInteractable();
                return;
            }

            string newText      = interactable.GetInteractText();
            CrosshairMode newMode = interactable.GetCrosshairMode();

            if (_currentInteractable != interactable || newText != _lastHintText || newMode != _lastCrosshairMode)
            {
                _currentInteractable = interactable;
                _lastHintText        = newText;
                _lastCrosshairMode   = newMode;
                InteractionUI.Instance?.SetHint(true, newText, interactable.IsPickable(), newMode);
            }
            return;
        }

        ClearCurrentInteractable();
    }

    private void ClearCurrentInteractable()
    {
        if (_currentInteractable != null)
        {
            _currentInteractable = null;
            _lastHintText        = null;
            _lastCrosshairMode   = CrosshairMode.Default;
            InteractionUI.Instance?.SetHint(false);
        }
    }

    private void HandleGravity()
    {
        if (_inElevator)
        {
            _verticalVelocity = 0f;
            return;
        }

        if (_isGrounded && _verticalVelocity < 0)
        {
            // Fire landing event if the character was airborne long enough
            // (a real fall/jump, not a flicker while sliding on a wall).
            if (_airTime >= minAirTimeForLanding)
                OnLanded?.Invoke(-_verticalVelocity);

            _airTime = 0f;
            _verticalVelocity = initialFallVelocity;
            _isJumping = false; // персонаж реально приземлился — разрешаем следующий прыжок
        }
        else if (!_isGrounded)
        {
            _airTime += Time.deltaTime;
        }

        _verticalVelocity += gravity * Time.deltaTime;
    }

    private void OnJump()
    {
        if (_isGrounded && !_isJumping && IsOnJumpableSurface())
        {
            _verticalVelocity = jumpForce;
            _isJumping = true;
        }
    }

    /// <summary>
    /// True when the surface under the capsule is flat enough to jump from.
    /// CharacterController reports isGrounded = true on any slope within
    /// slopeLimit (including angled furniture), which allowed chaining jumps
    /// to climb tilted props. A downward cast checks the real ground normal.
    /// </summary>
    private bool IsOnJumpableSurface()
    {
        float radius = _characterController.radius * 0.95f;
        // Cast from the capsule mid-body so shallow ledges above the feet don't
        // block the check; distance covers the lower half plus skin width.
        Vector3 origin = transform.position + Vector3.up * (_characterController.height * 0.5f);
        float castDistance = _characterController.height * 0.5f + _characterController.skinWidth + 0.05f;

        // All solid layers: standing on flat interactable geometry (a chest lid,
        // a drawer) is physically valid, so it must not block the jump.
        if (Physics.SphereCast(origin, radius, Vector3.down, out RaycastHit hit,
                castDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return Vector3.Dot(hit.normal, Vector3.up) >= Mathf.Cos(maxJumpableSlopeAngle * Mathf.Deg2Rad);

        return false;
    }

    /// <summary>
    /// Probes straight down for a <see cref="NoStandSurface"/> marker collider.
    /// While the probe hits one, the surface is not treated as a floor: the
    /// player is force-ungrounded and slides off it down to the floor.
    /// Returns true while standing over a marked surface; surfaceNormal is
    /// valid only on true.
    /// </summary>
    private bool ProbeNoStandSurface(out Vector3 surfaceNormal)
    {
        const float noStandProbeDepth = 0.35f;
        Vector3 origin = transform.position + Vector3.up * 0.1f;

        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit,
                0.1f + noStandProbeDepth, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)
            && hit.collider.GetComponentInParent<NoStandSurface>() != null)
        {
            surfaceNormal = hit.normal;
            return true;
        }

        surfaceNormal = Vector3.up;
        return false;
    }

    private void OnSprint(bool performed) => _isRunning = performed;

    /// <summary>
    /// Crouch is polled (not event-driven) so the crouch state survives input
    /// being disabled by a panel/puzzle: disabling the Player action map fires a
    /// spurious Crouch.canceled even while the key is still held, which used to
    /// force the player to stand up. While input is disabled (UI open, puzzle,
    /// cinematic) the crouch state is frozen; when input returns, the player
    /// stands up only if the button is really released.
    /// </summary>
    private void HandleCrouchInput()
    {
        if (!InputManager.Instance.IsPlayerInputEnabled)
            return; // UI/puzzle owns input — keep the current crouch state

        if (InputManager.Instance.CrouchIsHeld)
        {
            if (!_isCrouching)
            {
                _isCrouching = true;
                _targetHeight = crouchingHeight;
                _wantsToStand = false;
            }
        }
        else if (_isCrouching)
        {
            // Button released (or was released while a panel was open) — try to stand
            if (CanStandUp())
            {
                _isCrouching = false;
                _targetHeight = standingHeight;
                _wantsToStand = false;
            }
            else
            {
                // Stay crouched until there is room to stand up
                _wantsToStand = true;
            }
        }
    }

    bool CanStandUp() {
        float checkDistance = standingHeight - crouchingHeight; // Дистанция проверки вверх
        Vector3 checkOrigin = transform.position + Vector3.up * crouchingHeight;
        // QueryTriggerInteraction.Ignore: room visibility / sound zones are triggers spanning the
        // whole room, so without it the ray always hits a trigger and the player stays crouched.
        return !Physics.Raycast(checkOrigin, Vector3.up, checkDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    /// <summary>
    /// Locks the player's XZ position for the given duration so animated objects
    /// (drawers, doors) cannot push the character during their animation.
    /// Gravity and vertical movement are unaffected.
    /// </summary>
    public void LockPositionFor(float duration)
    {
        StartCoroutine(LockPositionCoroutine(duration));
    }

    private IEnumerator LockPositionCoroutine(float duration)
    {
        _lockedPosition = transform.position;
        _positionLocked = true;
        yield return new WaitForSeconds(duration);
        _positionLocked = false;
    }

    /// <summary>Returns true while the player is holding the Sprint key.</summary>
    public bool IsRunning => _isRunning;

    /// <summary>
    /// Temporarily disables gravity and vertical velocity so an ElevatorController
    /// can carry the player via CharacterController.Move without fighting gravity.
    /// </summary>
    public void SetElevatorMode(bool enabled)
    {
        _inElevator = enabled;
        if (enabled) _verticalVelocity = 0f;
    }

    /// <summary>
    /// Scales all movement speeds by the given multiplier (0..1).
    /// Pass 1 to restore normal speed. Used by PhysicsGrabber to slow the player
    /// while dragging heavy objects.
    /// </summary>
    public void SetSpeedMultiplier(float multiplier)
    {
        // Spider web slow owns the multiplier while active — other systems
        // (e.g. PhysicsGrabber) must not overwrite it.
        if (_webSlowActive) return;
        _speedMultiplier = Mathf.Clamp01(multiplier);
    }

    /// <summary>
    /// Applies the spider web slow effect: stores the multiplier and slows
    /// the player until RemoveWebSlow is called. Idempotent while active.
    /// </summary>
    public void ApplyWebSlow(float multiplier)
    {
        _webSlowActive = true;
        _speedMultiplier = Mathf.Clamp01(multiplier);
    }

    /// <summary>
    /// Removes the spider web slow effect and restores normal speed.
    /// Does nothing if the effect is not active.
    /// </summary>
    public void RemoveWebSlow()
    {
        if (!_webSlowActive) return;
        _webSlowActive = false;
        _speedMultiplier = 1f;
    }

    /// <summary>
    /// Called by PhysicsGrabber when a physics object is grabbed or released.
    /// Reduces camera sensitivity while dragging for better control feel.
    /// </summary>
    public void SetPhysicsGrabActive(bool active)
    {
        _isPhysicsGrabbing = active;
    }

    /// <summary>
    /// Сбрасывает кеш обнаружения интерактивных объектов.
    /// Следующий кадр Update() заново определит на что смотрит игрок и обновит подсказку.
    /// </summary>
    public void ResetInteractionCache()
    {
        _currentInteractable = null;
        _lastHintText = null;
        _lastCrosshairMode = CrosshairMode.Default;
    }

    /// <summary>
    /// Handles LMB interactions: drag for IDraggable, single click Interact() for UseLMBClick objects.
    /// </summary>
    private void HandleDragInteraction()
    {
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse == null) return;

        // Do not start new interactions while any UI panel is open.
        // Active drags are still allowed to finish so release events are not lost.
        bool panelOpen = UIManager.Instance != null && UIManager.Instance.IsAnyPanelOpen;

        if (mouse.leftButton.wasPressedThisFrame && _currentDraggable == null && !panelOpen)
        {
            if (_currentInteractable is IDraggable draggable)
            {
                // Start drag (drawer, door, etc.) — pass world hit point so the object
                // can determine the correct drag direction from any camera angle.
                Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
                Vector3 hitPoint = Physics.Raycast(ray, out RaycastHit hit, interactDistance, interactableLayer)
                    ? hit.point
                    : cameraTransform.position + cameraTransform.forward * interactDistance;

                _currentDraggable = draggable;
                _currentDraggable.OnDragStart(hitPoint, _playerCamera);
            }
            else if (_currentInteractable != null && _currentInteractable.UseLMBClick)
            {
                // Single click: notes, pickups, etc.
                _currentInteractable.Interact();
                (_currentInteractable as MonoBehaviour)
                    ?.GetComponent<ButtonPressAnimation>()?.Play();
                _currentInteractable = null;
                _lastHintText = null;
                _lastCrosshairMode = CrosshairMode.Default;
                InteractionUI.Instance?.SetHint(false);
            }
        }

        // While dragging: feed mouse delta to the drawer
        if (_currentDraggable != null)
        {
            if (mouse.leftButton.isPressed)
            {
                _currentDraggable.OnDrag(mouse.delta.ReadValue());
            }
            else
            {
                // LMB released — end drag and snap
                _currentDraggable.OnDragEnd();
                _currentDraggable = null;
            }
        }
    }

    private void OnInteract()
    {
        if (_currentInteractable != null && !_currentInteractable.UseLMBClick)
        {
            _currentInteractable.Interact();
            (_currentInteractable as MonoBehaviour)
                ?.GetComponent<ButtonPressAnimation>()?.Play();
            _currentInteractable = null;
            _lastHintText = null;
            _lastCrosshairMode = CrosshairMode.Default;

            InteractionUI.Instance?.SetHint(false);
        }
    }
}

