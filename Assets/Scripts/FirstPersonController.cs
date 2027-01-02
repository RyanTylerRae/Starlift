#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Steamworks;
using Unity.Cinemachine;
using Unity.Mathematics;
using Unity.VisualScripting;
using Unity.VisualScripting.FullSerializer;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public class FirstPersonController : MonoBehaviour
{
    [Header("Gravity-Based Movement")]
    public float moveForce;
    public float maxWalkSpeed;
    private bool isGrounded = false;
    private bool isJumping = false;
    // true from the moment a magnetized jump launches until HandleGrounded() confirms a real
    // landing while Magnetized - see the comment where it's set for why this can't just be isJumping
    private bool magnetizedJumpInProgress = false;
    // the gravity source we're currently stuck to while Magnetized - lets HandleGrounded() tell a
    // genuine new landing apart from a re-collision blip against the surface we're already attached
    // to (e.g. from the body reorienting toward the new "up" and briefly clipping the geometry),
    // which was re-triggering landing momentum/rotation-reset for no real landing
    private GravitySourceComponent? attachedMagnetizedSource = null;
    // true only while we're deliberately handing off to another magnetized source (see
    // SwapToGravitySource) - OnActiveGravitySourceChanged otherwise drops us out of Magnetized mode
    private bool isSwappingGravitySource = false;
    private Vector3 surfaceNormal = Vector3.up;
    public float groundedDistance;
    public float edgeRaycastMultiplier = 2f;
    public float jumpForce;
    public float jumpCooldown = 0.3f;
    private float lastJumpTime = -1f;
    public float airControlMultiplier = 0.1f;
    public float maxJumpSpeed;
    public float groundFriction = 10f;
    public float groundStoppingFriction = 25f;
    public bool IsMagnetizedWalking { get; private set; }
    public float footstepSpeed = 1.0f;
    public float footstepImpactPhaseOffset = 0.3f;
    private float gravityFootstepPhase = 0.0f;
    private float gravityFootstepPreviousPhase = 0.0f;
    private const float impactDoubleSoundDelay = 0.1f;
    private const float jumpLandingVelocityThreshold = 0.1f;

    [Header("Magnetized Movement")]
    public float maxMagnetizedWalkSpeed;
    public float magnetizedAcceleration = 6f;
    // rate used instead of magnetizedAcceleration whenever the target speed is lower than the
    // current speed (releasing input, or a corner/landing setting a lower desired speed) - see
    // HandleMovementSubStepped
    public float magnetizedDeceleration = 3f;
    // the boosted landing speed at (or above) maxFlightSpeed - incoming landing speed maps
    // linearly from 0 up to this ceiling, not a multiplier on the raw speed
    public float magnetizedLandingMaxSpeed = 6f;
    [Range(0f, 1f)]
    public float magnetizedLandingMomentumCameraAlignment = 0.6f;
    // surface-normal angle change (degrees) per FixedUpdate beyond which we treat it as a discrete
    // corner/edge rather than gradual curvature or a slowly spinning platform
    public float magnetizedCornerAngleThreshold = 15f;
    // consecutive FixedUpdate ticks a disagreeing surface normal must repeat before it's accepted
    // as a genuine corner crossing rather than single-ray noise from straddling a real edge - see
    // pendingCornerAxisCandidate/pendingCornerAxisTicks in HandleMovementSubStepped
    public int magnetizedCornerConfirmTicks = 3;
    private Vector3 pendingCornerAxisCandidate = Vector3.zero;
    private int pendingCornerAxisTicks = 0;
    public float magnetizeRadius = 0.5f;
    public float magnetizedSoundRange = 5f;
    private bool isMagnetizedSoundPlaying = false;
    public float gravityAlignmentSpeed = 5f;
    public float jumpTargetRaycastDistance = 200f;
    public float approachDuration = 0.5f;
    public float ignoredSourceCollisionGrace = 0.3f;
    private GravitySourceComponent? ignoredGravitySource;
    private Vector3 ignoredGravityDirection;
    private float approachTimer = 0f;
    private float ignoredSourceSetTime = 0f;
    private float distanceTraveled = 0.0f;
    private float previousBobPhase = 0.0f;
    public float headBobSpeed = 1.0f;
    public float headBobHeight = 0.2f;
    public float headBobImpactPhaseOffset = 0.3f;
    public float headBobDipDepth = 0.05f;
    public float headBobDipDuration = 0.08f;

    [Header("Jump Thrust")]
    public float jumpThrustForce = 0f;
    public float jumpForwardThrust = 0f;
    public float jumpThrustPhaseOneDuration = 0f;
    public float jumpThrustImpulseDuration = 0f;

    [Header("Mouse Look")]
    public float lookSensitivity = 2f;
    public float maxLookAngle = 90f;
    public float controllerLookMultiplier = 2.0f;
    public float rollSpeed = 45f;
    public float rollDamping = 0.5f;
    // brakes the roll once the roll input is released - higher stops it sooner
    public float rollReleaseDamping = 3.33f;
    private bool isStoppingRoll = false;
    public float autoRollRaycastDistance = 20f;
    public float autoRollSettleTime = 0.4f;
    public float autoRollAngleThreshold = 45f;
    public float autoRollMinSpeed = 0f;
    public float autoRollLookAngleThreshold = 90f;

    private float xRotation = 0f;

    // the actual rendered Camera lives on this child of cameraArm and chases cameraArm's world
    // pose every LateUpdate instead of being locked to it - see the comment where it's created
    // in Start() for why
    private Transform? cameraFollowTransform;
    public float cameraFollowPositionSpeed = 20f;
    public float cameraFollowRotationSpeed = 20f;

    // clean follow rotation, Slerp'd toward cameraArm every frame - wander is re-applied on top of
    // THIS each frame rather than accumulated into it, so noise can't leak into the persistent
    // follow-lag state and desync from cameraArm over time
    private Quaternion cameraFollowBaseRotation = Quaternion.identity;

    // clean follow position, Lerp'd toward cameraArm every frame
    private Vector3 cameraFollowBasePosition = Vector3.zero;

    // a fixed shot the rendered camera eases to and holds (e.g. a RestBench view), on top of the normal follow -
    // the follow keeps running underneath, so easing back lands exactly where first person would be
    private Transform? cameraOverride;
    private bool isCameraOverrideOn = false;
    private float cameraOverrideBlendSeconds = 0f;
    // 0 = first person, 1 = fully at the shot
    private float cameraOverrideBlend = 0f;

    // Cached look values for external use (e.g., HUD)
    public float LastLookX { get; private set; }
    public float LastLookY { get; private set; }

    [Header("Zero Gravity")]
    public float stabilizeMultiplier;

    public float flightForce;
    public float maxFlightSpeed;
    public float zeroGIdleDamping = 0.5f;
    // scales the player's inertia in zeroG so collisions push them around but barely spin them
    public float zeroGInertiaMultiplier = 1000.0f;
    // holding stabilize stops movement dead below the first (m/s) and spin dead below the second (radians/s)
    public float stabilizeStopSpeed = 0.5f;
    public float stabilizeStopAngularSpeed = 0.1f;
    private bool isStabilized = false;
    // true while stabilize is held and has brought the player to a dead stop
    public bool IsStabilized { get { return isStabilized; } }
    private bool isRotationThrustPlaying = false;
    private bool isThrustForwardPlaying = false;
    private bool isJumpThrustSoundPlaying = false;
    private float jumpThrustOxygenContribution = 0.0f;

    // camera angle tracking
    private float cameraAngleFromGravity = 0f;
    public float CameraAngleFromGravity { get { return cameraAngleFromGravity; } }

    [Header("Physics Sub-stepping")]
    public float substepDistance = 0.01f;

    [Header("Collision")]
    [Range(0f, 1f)]
    public float airCollisionDampening = 0.85f;
    public float maxDepenetrationVelocity = 2f;

    // Desired movement velocity from input (used in FixedUpdate)
    private Vector3 desiredMovementVelocity = Vector3.zero;
    private Vector3 _preCollisionVelocity = Vector3.zero;

    // Magnetized mode's own authoritative velocity (relative to the active gravity source),
    // seeded once on entering Magnetized mode and otherwise never read back from
    // _rigidbody.linearVelocity. The character's collider is in real contact with the surface, and
    // PhysX's own contact/friction response resets components of the rigidbody's velocity between
    // FixedUpdate calls - reading any part of it back as truth (tangential OR vertical) made that
    // part collapse to zero every frame, so gravity/acceleration could never accumulate.
    private Vector3 magnetizedVelocity = Vector3.zero;

    // the verticalAxis used the last time magnetizedVelocity was decomposed while grounded - lets us
    // detect the surface reorienting (a spinning platform, or just walking over curved/uneven
    // terrain) and rotate the stored velocity to match, instead of it bleeding into "into surface"
    // and getting dropped every frame the normal moves. Vector3.zero means "not yet tracked".
    private Vector3 lastMagnetizedVerticalAxis = Vector3.zero;

    // the gravity normal auto correction (body rotation snap + depenetration + camera lag, see
    // Update()) should only run once when something actually changes the surface we're on - a
    // genuine landing, or a corner crossing - not every single frame regardless of whether the
    // surface changed at all. Running it unconditionally every frame was still a no-op in the
    // common case (already aligned), but repeatedly re-deriving and reapplying the same
    // correction (including a real, if tiny, depenetration raycast + push every tick) is
    // needless work and a needless source of drift; this flag makes it fire only when needed.
    private bool pendingGravityAlignment = true;

    // Gravity mode: force direction and speed cap stored in Update, applied in FixedUpdate
    private Vector3 desiredGravityForce = Vector3.zero;
    private float gravityModeMaxSpeed = 0f;

    // ZeroG roll torque computed in Update, applied in FixedUpdate
    private Vector3 _pendingRollTorque = Vector3.zero;
    private Vector3 _pendingAutoRollAcceleration = Vector3.zero;

    [Header("Player")]
    private CharacterController? characterController;
    private PlayerInput? playerInput;
    private Rigidbody? _rigidbody;
    private GravityController? gravityController;
    private CapsuleCollider? bodyCollider;

    [Header("Camera")]
    public GameObject? cameraArm;
    private Vector3 cameraArmRestLocalPos = Vector3.zero;
    // the eye in this transform's local space - all ZeroG rotation (look input and physics torques,
    // via the rigidbody's center of mass) pivots here so the view turns in place instead of swinging
    private Vector3 eyePivotLocal = Vector3.zero;
    private float cameraArmBobOffset = 0.0f;
    private float cameraArmDipOffset = 0.0f;
    private Coroutine? headBobDipCoroutine = null;
    private Coroutine? jumpThrustCoroutine = null;
    public Camera? playerCamera;

    [Header("Zoom")]
    public float baseFieldOfView = 60f;
    public float zoomInSpeed = 8f;
    public float zoomOutSpeed = 8f;
    private const float zoomFieldOfViewShort = 45f;
    private const float zoomFieldOfViewMedium = 30f;
    private const float zoomFieldOfViewFar = 20f;

    // how far zoom reaches: Far normally, or a ZoomOverrideVolume's distance while the player is inside one
    public enum ZoomDistance
    {
        Short,
        Medium,
        Far,
    }

    // the volumes the player is inside, in the order they were entered - the last one wins
    private readonly List<ZoomOverrideVolume> zoomOverrideVolumes = new();
    private float currentFieldOfView = 60f;
    private float targetFieldOfView = 60f;
    private bool zoomHeld = false;
    private float zoomFraction = 0f;

    [Header("Camera Wander")]
    // max angular wander in degrees, reached at full zoom (scaled by zoomFraction). Applied as a
    // pure rotation about the eye, so it reads larger on screen at narrower zoom FOVs
    public float wanderAmplitudeDegrees = 1.25f;
    public float wanderFrequency = 0.15f;
    private float wanderPitchSeed = 0f;
    private float wanderYawSeed = 0f;

    // input actions
    private InputAction? moveAction;
    private InputAction? lookAction;
    private InputAction? jumpAction;
    private InputAction? stabilizeAction;
    private InputAction? forwardThrustAction;
    private InputAction? backwardThrustAction;
    private InputAction? leftThrustAction;
    private InputAction? rightThrustAction;
    private InputAction? upThrustAction;
    private InputAction? downThrustAction;
    private InputAction? rotateLeftAction;
    private InputAction? rotateRightAction;
    private InputAction? zoomAction;
    private InputAction? interactAction;
    private InteractSystem? interactSystem = null;

    private Modifiers? modifiers = null;
    private Entity? entity = null;

    private bool canLook = true;
    private bool canStabilize = true;
    private bool canThrust = true;
    private bool canZoom = true;
    private bool canMove = true;
    private bool canJump = true;

    private bool isLookConeActive = false;
    private float lookConeYawHalfAngle = 0f;
    private float lookConePitchHalfAngle = 0f;
    private float lookConeYaw = 0f;
    private float lookConePitchCenter = 0f;
    // ZeroG has no up axis to measure yaw and pitch from, so there the cone is a round one around this
    // world direction, lookConeYawHalfAngle wide
    private Vector3 lookConeDirection = Vector3.forward;

    private bool isTurningLook = false;
    private Vector3 lookTurnStartDirection = Vector3.forward;
    private Vector3 lookTurnEndDirection = Vector3.forward;
    private float lookTurnDuration = 0f;
    private float lookTurnElapsed = 0f;
    public bool IsTurningLook { get { return isTurningLook; } }

    private float cameraShakeTimeLeft = 0f;
    private float cameraShakeUpdateInterval = 0f;
    private float cameraShakeUpdateTimer = 0f;
    private Vector3 cameraShakePositionHalfExtents = Vector3.zero;
    private Vector3 cameraShakeRotationHalfExtents = Vector3.zero;
    private Vector3 cameraShakePositionOffset = Vector3.zero;
    private Vector3 cameraShakeRotationOffset = Vector3.zero;

    public void SetLookEnabled(bool enabled)
    {
        canLook = enabled;
    }

    public void SetStabilizeEnabled(bool enabled)
    {
        canStabilize = enabled;
    }

    public void SetThrustEnabled(bool enabled)
    {
        canThrust = enabled;
    }

    public void SetZoomEnabled(bool enabled)
    {
        canZoom = enabled;
    }

    public void AddZoomOverride(ZoomOverrideVolume volume)
    {
        if (!zoomOverrideVolumes.Contains(volume))
        {
            zoomOverrideVolumes.Add(volume);
        }
    }

    public void RemoveZoomOverride(ZoomOverrideVolume volume)
    {
        zoomOverrideVolumes.Remove(volume);
    }

    private float GetZoomFieldOfView()
    {
        for (int i = zoomOverrideVolumes.Count - 1; i >= 0; --i)
        {
            ZoomOverrideVolume volume = zoomOverrideVolumes[i];
            if (volume != null)
            {
                return GetZoomFieldOfView(volume.zoomDistance);
            }
        }

        return zoomFieldOfViewFar;
    }

    private static float GetZoomFieldOfView(ZoomDistance distance)
    {
        switch (distance)
        {
            case ZoomDistance.Short:
                return zoomFieldOfViewShort;
            case ZoomDistance.Medium:
                return zoomFieldOfViewMedium;
            default:
                return zoomFieldOfViewFar;
        }
    }

    public void SetMoveEnabled(bool enabled)
    {
        canMove = enabled;
    }

    public void SetJumpEnabled(bool enabled)
    {
        canJump = enabled;
    }

    public void SetLookCone(float yawHalfAngle, float pitchHalfAngle)
    {
        isLookConeActive = true;
        lookConeYawHalfAngle = Mathf.Max(0f, yawHalfAngle);
        lookConePitchHalfAngle = Mathf.Max(0f, pitchHalfAngle);
        RecenterLookCone();
    }

    public void ClearLookCone()
    {
        isLookConeActive = false;
        isTurningLook = false;
    }

    // eases the rendered camera to shot over blendSeconds and holds it there, following shot if it moves.
    // Pass null to ease back to first person. Look/move input isn't touched - lock those separately
    public void SetCameraOverride(Transform? shot, float blendSeconds)
    {
        if (shot != null)
        {
            cameraOverride = shot;
        }

        isCameraOverrideOn = shot != null;
        cameraOverrideBlendSeconds = Mathf.Max(0f, blendSeconds);
    }

    // true from SetCameraOverride(shot) until the camera has fully eased back to first person
    public bool IsCameraOverridden
    {
        get { return isCameraOverrideOn || cameraOverrideBlend > 0f; }
    }

    // reads the movement controls even while they're disabled, e.g. to get up from a RestBench
    public bool IsAnyMovementInputHeld()
    {
        Vector2 move = moveAction != null ? moveAction.ReadValue<Vector2>() : Vector2.zero;
        if (move.sqrMagnitude > 0.01f)
        {
            return true;
        }

        InputAction?[] buttons = { jumpAction, forwardThrustAction, backwardThrustAction, leftThrustAction, rightThrustAction, upThrustAction, downThrustAction };
        foreach (InputAction? button in buttons)
        {
            if (button != null && button.IsPressed())
            {
                return true;
            }
        }

        return false;
    }

    public bool WasInteractPressedThisFrame()
    {
        return interactAction != null && interactAction.WasPressedThisFrame();
    }

    private void RecenterLookCone()
    {
        lookConeYaw = 0f;
        lookConePitchCenter = xRotation;
        lookConeDirection = cameraArm != null ? cameraArm.transform.forward : transform.forward;
    }

    // turns the view to face targetPosition as seen from here, ignoring look input until it gets there.
    // The target isn't tracked after that - follow up with SetLookCone to keep the player looking near it
    public void TurnLookToward(Vector3 targetPosition, float duration)
    {
        if (cameraArm == null)
        {
            return;
        }

        Vector3 toTarget = targetPosition - cameraArm.transform.position;
        if (toTarget.sqrMagnitude < 0.0001f)
        {
            return;
        }

        isLookConeActive = false;
        isTurningLook = true;
        lookTurnStartDirection = cameraArm.transform.forward;
        lookTurnEndDirection = toTarget.normalized;
        lookTurnDuration = duration;
        lookTurnElapsed = 0f;
    }

    private void UpdateLookTurn()
    {
        lookTurnElapsed += Time.deltaTime;
        float progress = lookTurnDuration > 0f ? Mathf.Clamp01(lookTurnElapsed / lookTurnDuration) : 1f;
        FaceLookDirection(Vector3.Slerp(lookTurnStartDirection, lookTurnEndDirection, Mathf.SmoothStep(0f, 1f, progress)));

        if (progress >= 1f)
        {
            isTurningLook = false;
        }
    }

    // the body takes all of the rotation in ZeroG (keeping its roll); otherwise it only takes the heading
    // and the camera arm takes the pitch
    private void FaceLookDirection(Vector3 direction)
    {
        if (cameraArm == null)
        {
            return;
        }

        if (movementMode == ControllerMovementMode.ZeroG)
        {
            Quaternion.FromToRotation(cameraArm.transform.forward, direction).ToAngleAxis(out float angle, out Vector3 axis);
            transform.RotateAround(transform.TransformPoint(eyePivotLocal), axis, angle);
            return;
        }

        Vector3 up = transform.up;
        Vector3 heading = Vector3.ProjectOnPlane(direction, up);
        if (heading.sqrMagnitude > 0.0001f)
        {
            transform.Rotate(up, Vector3.SignedAngle(transform.forward, heading, up), Space.World);
        }

        xRotation = Mathf.Clamp(Vector3.SignedAngle(transform.forward, direction, transform.right), -maxLookAngle, maxLookAngle);
        cameraArm.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
    }

    // snaps the body to stand along upDirection and the view to face lookDirection: the body takes
    // the heading and the camera arm takes the pitch, except in ZeroG where the body takes all of it.
    // Clears any spin and re-centers the look cone and the smoothed camera follow
    public void SnapToView(Vector3 lookDirection, Vector3 upDirection)
    {
        Vector3 up = upDirection.normalized;
        Vector3 forward = Vector3.ProjectOnPlane(lookDirection, up);
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.ProjectOnPlane(transform.forward, up);
        }
        forward.Normalize();

        Quaternion bodyRotation;
        if (movementMode == ControllerMovementMode.ZeroG)
        {
            bodyRotation = Quaternion.LookRotation(lookDirection, up);
            xRotation = 0f;
        }
        else
        {
            bodyRotation = Quaternion.LookRotation(forward, up);
            Vector3 right = Vector3.Cross(up, forward);
            xRotation = Mathf.Clamp(Vector3.SignedAngle(forward, lookDirection, right), -maxLookAngle, maxLookAngle);
        }

        transform.rotation = bodyRotation;
        if (TryGetComponent(out Rigidbody body))
        {
            body.rotation = bodyRotation;
            body.angularVelocity = Vector3.zero;
        }

        if (cameraArm != null)
        {
            cameraArm.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
            RecenterLookCone();

            if (cameraFollowTransform != null)
            {
                cameraFollowBaseRotation = cameraArm.transform.rotation;
                cameraFollowBasePosition = cameraArm.transform.position;
                cameraFollowTransform.SetPositionAndRotation(cameraFollowBasePosition, cameraFollowBaseRotation);
            }
        }
    }

    // clears movement state carried over from before death. Update/FixedUpdate early-out while dead,
    // so anything mid-flight at the moment of death (a magnetized jump, its disabled source, our own
    // persistent magnetizedVelocity) would otherwise resume at the respawn point
    public void ResetForRespawn()
    {
        if (jumpThrustCoroutine != null)
        {
            StopCoroutine(jumpThrustCoroutine);
            jumpThrustCoroutine = null;
            StopJumpThrustSound();
        }
        jumpThrustOxygenContribution = 0.0f;

        // re-enables the source a magnetized jump switched off
        ClearIgnoredGravitySource();

        magnetizedVelocity = Vector3.zero;
        magnetizedJumpInProgress = false;
        attachedMagnetizedSource = null;
        lastMagnetizedVerticalAxis = Vector3.zero;
        pendingCornerAxisTicks = 0;
        pendingCornerAxisCandidate = Vector3.zero;
        pendingGravityAlignment = true;

        isGrounded = false;
        isJumping = false;
        desiredMovementVelocity = Vector3.zero;
        desiredGravityForce = Vector3.zero;
        _preCollisionVelocity = Vector3.zero;
        _previousZeroGVelocity = Vector3.zero;
        _pendingRollTorque = Vector3.zero;
        _pendingAutoRollAcceleration = Vector3.zero;
    }

    public bool IsUsingGamepad { get { return playerInput != null && playerInput.currentControlScheme == "Gamepad"; } }

    public bool IsGrounded { get { return isGrounded; } }

    public bool IsZoomHeld { get { return zoomHeld; } }

    [Header("Oxygen")]
    public float minOxygenBurnRate = 0.33f;
    public float jumpOxygenCost;
    public float magnetizedJumpOxygenCost;
    public float rotationOxygenBurnRate = 0.5f;
    private float oxygenBurnRate = 0.0f;
    public float OxygenBurnRate { get { return oxygenBurnRate; } }
    private float rotationOxygenContribution = 0.0f;
    private OxygenSystem? oxygenSystem = null;
    private Vector3 _previousZeroGVelocity = Vector3.zero;

    public enum ControllerMovementMode
    {
        Magnetized,
        ZeroG,
        Gravity
    }

    private ControllerMovementMode movementMode = ControllerMovementMode.Magnetized;
    public ControllerMovementMode MovementMode
    {
        get { return movementMode; }
    }

    void Start()
    {
        // @trae todo - remove this
        // music disabled for now
        // AkUnitySoundEngine.PostEvent("play_proto_worldonfire", gameObject);

        modifiers = GetComponent<Modifiers>();
        oxygenSystem = GetComponent<OxygenSystem>();
        entity = GetComponent<Entity>();

        playerInput = GetComponent<PlayerInput>();
        _rigidbody = GetComponent<Rigidbody>();
        if (_rigidbody != null)
        {
            _rigidbody.maxDepenetrationVelocity = maxDepenetrationVelocity;
        }

        characterController = GetComponent<CharacterController>();
        gravityController = GetComponent<GravityController>();
        bodyCollider = GetComponentInChildren<CapsuleCollider>();

        if (gravityController != null)
        {
            gravityController.ActiveSourceChanged += OnActiveGravitySourceChanged;
        }

        SetMovementMode(ControllerMovementMode.Gravity);

        interactSystem = GetComponent<InteractSystem>();

        var diageticUI = playerInput?.actions.FindActionMap("DiageticUI");
        diageticUI?.Enable();
        interactAction = diageticUI?.FindAction("Interact");
        if (interactAction != null)
        {
            interactAction.performed += OnInteractPerformed;
        }

        if (cameraArm != null)
        {
            cameraArmRestLocalPos = cameraArm.transform.localPosition;
            eyePivotLocal = transform.InverseTransformPoint(cameraArm.transform.position);

            // cameraArm is the authoritative pivot - all gameplay logic (movement direction,
            // thrust, aiming, ZeroG rotation control) reads from cameraArm.transform directly and
            // must stay perfectly instant with input. The actual rendered Camera instead lives on
            // this separate, deliberately UNPARENTED object, which chases cameraArm's world pose
            // every LateUpdate - that's what makes the capsule's instant rotation/position snaps
            // (landing, corners) smooth on screen without adding any lag to controls. It must not
            // be parented under cameraArm (or anything else that moves): a parented child's world
            // position/rotation is re-derived from its fixed local offset against the PARENT'S
            // current transform on every read, so it would still jump instantly the moment
            // cameraArm snaps, no matter what we Lerp/Slerp it towards here.
            GameObject cameraFollowObject = new GameObject("CameraFollow");

            // new objects land in the active scene, which is the current level - keep the camera with the
            // player so it isn't unloaded along with that level
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraFollowObject, gameObject.scene);
            cameraFollowObject.transform.SetPositionAndRotation(cameraArm.transform.position, cameraArm.transform.rotation);
            cameraFollowTransform = cameraFollowObject.transform;
            cameraFollowBaseRotation = cameraArm.transform.rotation;
            cameraFollowBasePosition = cameraArm.transform.position;
            wanderPitchSeed = UnityEngine.Random.Range(0f, 1000f);
            wanderYawSeed = UnityEngine.Random.Range(0f, 1000f) + 500f;

            Camera mainCamera = cameraFollowObject.AddComponent<Camera>();
            // LoadTest: heavy streaming test content that loads with a level but isn't drawn in game yet
            mainCamera.cullingMask &= ~LayerMask.GetMask("3D_HUD", "3D_HUD_World", "LoadTest");
            mainCamera.depth = -1.0f;

            var cameraData = cameraFollowObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;

            mainCamera.farClipPlane = 4000.0f;

            FogCamera fogCamera = mainCamera.AddComponent<FogCamera>();
            fogCamera.fogStartDistance = 75.0f;
            fogCamera.fogColor = Color.black;
            fogCamera.fogPower = 0.4f;

            PixelateCamera pxCamera = mainCamera.AddComponent<PixelateCamera>();
            pxCamera.pixelsPerScreenHeight = 256;

            cameraFollowObject.AddComponent<AkAudioListener>();
            playerCamera = mainCamera;
            currentFieldOfView = baseFieldOfView;
            mainCamera.fieldOfView = baseFieldOfView;
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        SaveGame.Load();
    }

    // composes the arm's rest pose with the current lag/bob offsets so the two effects can be driven independently
    private void ApplyCameraArmLocalPos()
    {
        if (cameraArm == null)
        {
            return;
        }

        Vector3 localPos = cameraArmRestLocalPos;
        localPos.y += cameraArmBobOffset + cameraArmDipOffset;
        cameraArm.transform.localPosition = localPos;
    }

    public void SetMovementMode(ControllerMovementMode newMovementMode)
    {
        if (playerInput == null)
        {
            return;
        }

        if (newMovementMode == ControllerMovementMode.Magnetized && movementMode != ControllerMovementMode.Magnetized)
        {
            TriggerMagnetizeSound();

            // seed our own authoritative velocity once, from whatever real momentum the rigidbody
            // currently has (e.g. carried in from ZeroG flight or a Gravity-mode jump) - after this,
            // FixedUpdate never reads _rigidbody.linearVelocity back as truth again (see field comment)
            magnetizedVelocity = _rigidbody != null ? _rigidbody.linearVelocity : Vector3.zero;
        }

        if (newMovementMode != ControllerMovementMode.ZeroG)
        {
            StopRotationThrustSound();
            StopThrustForwardSound();
            isStabilized = false;
            isStoppingRoll = false;
        }

        // entering a gravity zone from ZeroG means we're falling in from open space, so arm the
        // landing sound the same way a jump does; any other transition (e.g. leaving a magnetized
        // surface while already standing on it) shouldn't retrigger a landing
        isJumping = newMovementMode == ControllerMovementMode.Gravity && movementMode == ControllerMovementMode.ZeroG;
        movementMode = newMovementMode;

        if (MovementMode == ControllerMovementMode.Gravity)
        {
            playerInput.SwitchCurrentActionMap("MovementGravity");

            moveAction = playerInput.currentActionMap.FindAction("Move");
            lookAction = playerInput.currentActionMap.FindAction("Look");
            jumpAction = playerInput.currentActionMap.FindAction("Jump");
            zoomAction = playerInput.currentActionMap.FindAction("Zoom");

            stabilizeAction = null;
            forwardThrustAction = null;
            backwardThrustAction = null;
            leftThrustAction = null;
            rightThrustAction = null;
            upThrustAction = null;
            downThrustAction = null;
            rotateLeftAction = null;
            rotateRightAction = null;

            if (_rigidbody != null)
            {
                _rigidbody.freezeRotation = true;
                _rigidbody.ResetCenterOfMass();
            }
        }
        else if (movementMode == ControllerMovementMode.Magnetized)
        {
            playerInput.SwitchCurrentActionMap("MovementMagnetized");

            moveAction = playerInput.currentActionMap.FindAction("Move");
            lookAction = playerInput.currentActionMap.FindAction("Look");
            jumpAction = playerInput.currentActionMap.FindAction("Jump");
            zoomAction = playerInput.currentActionMap.FindAction("Zoom");

            // Subscribe to jump action events
            if (jumpAction != null)
            {
                jumpAction.performed -= OnMagnetizedJump;
                jumpAction.performed += OnMagnetizedJump;
            }

            stabilizeAction = null;
            forwardThrustAction = null;
            backwardThrustAction = null;
            leftThrustAction = null;
            rightThrustAction = null;
            upThrustAction = null;
            downThrustAction = null;
            rotateLeftAction = null;
            rotateRightAction = null;

            if (_rigidbody != null)
            {
                _rigidbody.freezeRotation = true;
                _rigidbody.ResetCenterOfMass();
            }
        }
        else if (movementMode == ControllerMovementMode.ZeroG)
        {
            // we are never grounded in zeroG, was causing a bug
            isGrounded = false;

            if (_rigidbody != null)
            {
                _previousZeroGVelocity = _rigidbody.linearVelocity;
            }

            playerInput.SwitchCurrentActionMap("MovementZeroG");

            lookAction = playerInput.currentActionMap.FindAction("Look");
            stabilizeAction = playerInput.currentActionMap.FindAction("Stabilize");
            forwardThrustAction = playerInput.currentActionMap.FindAction("ForwardThrust");
            backwardThrustAction = playerInput.currentActionMap.FindAction("BackwardThrust");
            leftThrustAction = playerInput.currentActionMap.FindAction("LeftThrust");
            rightThrustAction = playerInput.currentActionMap.FindAction("RightThrust");
            upThrustAction = playerInput.currentActionMap.FindAction("UpThrust");
            downThrustAction = playerInput.currentActionMap.FindAction("DownThrust");
            rotateLeftAction = playerInput.currentActionMap.FindAction("RotateLeft");
            rotateRightAction = playerInput.currentActionMap.FindAction("RotateRight");
            zoomAction = playerInput.currentActionMap.FindAction("Zoom");

            moveAction = null;
            jumpAction = null;

            if (_rigidbody != null)
            {
                _rigidbody.freezeRotation = false;
                _rigidbody.angularVelocity = Vector3.zero;

                // recompute from colliders first so repeated zeroG entries don't compound the multiplier
                _rigidbody.ResetCenterOfMass();
                _rigidbody.ResetInertiaTensor();
                Vector3 inertia = _rigidbody.inertiaTensor;
                _rigidbody.inertiaTensorRotation = Quaternion.identity;
                _rigidbody.inertiaTensor = inertia * zeroGInertiaMultiplier;

                // moved only after the tensor is set - the tensor is defined about the center of mass,
                // so the rotational response stays exactly the same and only the pivot moves to the eye
                _rigidbody.centerOfMass = eyePivotLocal;
            }

            if (cameraArm != null && playerCamera != null)
            {
                // fold the arm's pitch into the body, then shift the body so the eye stays put
                Vector3 eyeBefore = transform.TransformPoint(eyePivotLocal);
                transform.rotation = cameraArm.transform.rotation;
                cameraArm.transform.localRotation = Quaternion.identity;
                transform.position += eyeBefore - transform.TransformPoint(eyePivotLocal);
                xRotation = 0f;
            }
        }

        // yaw and pitch are measured differently in each mode, so carry the cone over from the current view
        if (isLookConeActive)
        {
            RecenterLookCone();
        }
    }

    void Update()
    {
        if (entity == null || !entity.IsAlive)
        {
            return;
        }

        if (gravityController == null)
        {
            Debug.LogWarning("FirstPersonController does not have a sibling GravityController!");
            return;
        }

        if (ignoredGravitySource != null)
        {
            if (!gravityController.GetGravitySources().Contains(ignoredGravitySource))
            {
                ClearIgnoredGravitySource();
            }
            // if we are approaching the gravity source we left, we want to re-enable it
            else if (Time.time > ignoredSourceSetTime + ignoredSourceCollisionGrace
                && _rigidbody != null && Vector3.Dot(_rigidbody.linearVelocity, ignoredGravityDirection) > 0.01f)
            {
                approachTimer += Time.deltaTime;
                if (approachTimer >= approachDuration)
                {
                    ClearIgnoredGravitySource();
                }
            }
            else
            {
                approachTimer = 0f;
            }
        }

        Vector3 gravity = gravityController.GetGravityVector();

        // Calculate camera angle from gravity direction
        if (gravity.sqrMagnitude > 0.01f && cameraArm != null)
        {
            cameraAngleFromGravity = Vector3.Angle(cameraArm.transform.forward, gravity);
        }

        bool isMagnetized = gravityController.GetActiveGravitySource()?.isMagnetized ?? false;

        if (MovementMode == ControllerMovementMode.ZeroG && gravity.sqrMagnitude > 0.0f)
        {
            if (isMagnetized)
            {
                SetMovementMode(ControllerMovementMode.Magnetized);
            }
            else
            {
                SetMovementMode(ControllerMovementMode.Gravity);
            }

            //TriggerCameraShake(0.05f, 0.1f, 8);
        }
        else if (MovementMode != ControllerMovementMode.ZeroG && gravity.sqrMagnitude < 0.01f)
        {
            SetMovementMode(ControllerMovementMode.ZeroG);
        }
        else if (MovementMode == ControllerMovementMode.Magnetized && !isMagnetized)
        {
            SetMovementMode(ControllerMovementMode.Gravity);
        }
        else if (MovementMode == ControllerMovementMode.Gravity && isMagnetized)
        {
            SetMovementMode(ControllerMovementMode.Magnetized);
        }

        if (MovementMode != ControllerMovementMode.ZeroG)
        {
            // we don't burn extra oxygen when walking on a surface, but a jump-thrust launched while
            // still magnetized should keep burning until the coroutine finishes
            oxygenBurnRate = jumpThrustOxygenContribution;
            rotationOxygenContribution = 0.0f;
            IsMagnetizedWalking = false;

            HandleMouseLook();
            HandleGrounded();

            if (MovementMode == ControllerMovementMode.Magnetized)
            {
                HandleMovementSubStepped();
            }
            else if (MovementMode == ControllerMovementMode.Gravity)
            {
                HandleMovement();
                HandleJump();
            }

            // gravity normal auto correction while attached. Two distinct cases share this block:
            // gradual curvature (a curved or slightly uneven surface) needs the capsule to keep
            // tracking the normal every frame, just eased in smoothly so it's never a big enough
            // single-frame jump to need depenetration or a camera-lag hide; a genuine landing or
            // corner crossing (see pendingGravityAlignment) is a large, discrete jump instead, so
            // it gets snapped instantly for physical correctness plus the depenetration/camera-lag
            // treatment. Previously the instant snap was the ONLY path, gated on
            // pendingGravityAlignment alone - which meant the capsule never re-aligned at all
            // between events, so walking any distance across a surface with gradual curvature left
            // the camera pointing further and further from the true normal ("stuck" at a stale angle).
            Vector3 upVector = -gravity.normalized;
            if (upVector.sqrMagnitude > 0.01f && !pendingGravityAlignment)
            {
                Quaternion targetRotation = Quaternion.FromToRotation(transform.up, upVector) * transform.rotation;
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * gravityAlignmentSpeed);
            }

            if (upVector.sqrMagnitude > 0.01f && pendingGravityAlignment)
            {
                pendingGravityAlignment = false;
                transform.rotation = Quaternion.FromToRotation(transform.up, upVector) * transform.rotation;

                // an instant rotation isn't swept, so a large single-frame angle change (e.g.
                // snapping onto a new face at a corner) can leave the capsule's lowest point
                // embedded past the surface it just rotated onto. Find the exact penetration
                // depth along the new normal (via a single raycast from the capsule's lowest
                // point) and push straight back out by that amount - a direct, exact correction
                // rather than letting PhysX's own depenetration resolve it, which can shove the
                // capsule out through the far side of thin geometry instead of back the way it came.
                if (bodyCollider != null)
                {
                    float scaledHeight = bodyCollider.height * bodyCollider.transform.lossyScale.y;
                    Vector3 worldCenter = transform.position + transform.TransformVector(bodyCollider.center);
                    Vector3 lowestPoint = worldCenter - upVector * (scaledHeight / 2f);

                    // cast from above the lowest point so we still find the surface even if the
                    // rotation already pushed that point below it
                    float castLift = groundedDistance;
                    int groundMask = LayerMask.GetMask("Default");
                    if (Physics.Raycast(lowestPoint + upVector * castLift, -upVector, out RaycastHit penetrationHit, castLift * 2f, groundMask))
                    {
                        float penetrationDepth = Vector3.Dot(penetrationHit.point - lowestPoint, upVector);
                        if (penetrationDepth > 0f)
                        {
                            // push out a bit further than the exact measured depth - landing
                            // exactly on the boundary leaves us one float-precision nudge away
                            // from re-penetrating next frame - and cancel the velocity that
                            // drove us in, otherwise the same speed just carries us straight
                            // back through on the very next tick
                            transform.position += upVector * (penetrationDepth * 1.1f);

                            float intoSurfaceSpeed = Vector3.Dot(magnetizedVelocity, upVector);
                            if (intoSurfaceSpeed < 0f)
                            {
                                magnetizedVelocity -= intoSurfaceSpeed * upVector;
                            }
                        }
                    }
                }
            }

            if (cameraArm != null)
            {
                cameraArm.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
                ApplyCameraArmLocalPos();
            }
        }
        else
        {
            HandleZeroGLook();
        }

        HandleZoomInput();
        HandleMagnetizedSound();
    }

    private void HandleZoomInput()
    {
        bool? zoomIsPressed = zoomAction?.IsPressed();
        zoomHeld = canZoom && (zoomIsPressed ?? false);
    }

    // runs after every Update() (and any FixedUpdate ticks) this frame, once cameraArm's pose is
    // fully finalized, so the rendered camera always chases the latest, correct target
    void LateUpdate()
    {
        if (cameraArm == null || cameraFollowTransform == null)
        {
            return;
        }

        cameraFollowBasePosition = Vector3.Lerp(cameraFollowBasePosition, cameraArm.transform.position, Time.deltaTime * cameraFollowPositionSpeed);
        cameraFollowTransform.position = cameraFollowBasePosition;

        cameraFollowBaseRotation = Quaternion.Slerp(cameraFollowBaseRotation, cameraArm.transform.rotation, Time.deltaTime * cameraFollowRotationSpeed);
        cameraFollowTransform.rotation = cameraFollowBaseRotation;

        ApplyCameraZoom();
        ApplyCameraWander();
        ApplyCameraShake();
        ApplyCameraOverride();
    }

    private void ApplyCameraOverride()
    {
        float target = isCameraOverrideOn ? 1f : 0f;
        float step = cameraOverrideBlendSeconds > 0f ? Time.deltaTime / cameraOverrideBlendSeconds : 1f;
        cameraOverrideBlend = Mathf.MoveTowards(cameraOverrideBlend, target, step);

        if (cameraOverrideBlend <= 0f)
        {
            cameraOverride = null;
            return;
        }

        if (cameraOverride == null || cameraFollowTransform == null)
        {
            return;
        }

        float t = Mathf.SmoothStep(0f, 1f, cameraOverrideBlend);
        Vector3 position = Vector3.Lerp(cameraFollowTransform.position, cameraOverride.position, t);
        Quaternion rotation = Quaternion.Slerp(cameraFollowTransform.rotation, cameraOverride.rotation, t);
        cameraFollowTransform.SetPositionAndRotation(position, rotation);
    }

    // smoothly lerps fieldOfView toward the zoom target; zoomFraction (0..1) tracks the lerped
    // value itself so wander amplitude follows the visible zoom progress, not raw input state
    private void ApplyCameraZoom()
    {
        if (playerCamera == null)
        {
            return;
        }

        float zoomFieldOfView = GetZoomFieldOfView();
        targetFieldOfView = zoomHeld ? zoomFieldOfView : baseFieldOfView;
        float lerpSpeed = zoomHeld ? zoomInSpeed : zoomOutSpeed;
        currentFieldOfView = Mathf.Lerp(currentFieldOfView, targetFieldOfView, Time.deltaTime * lerpSpeed);
        playerCamera.fieldOfView = currentFieldOfView;

        zoomFraction = Mathf.InverseLerp(baseFieldOfView, zoomFieldOfView, currentFieldOfView);
    }

    private void ApplyCameraWander()
    {
        if (playerCamera == null || cameraFollowTransform == null)
        {
            return;
        }

        float pitchNoise = Mathf.PerlinNoise(Time.time * wanderFrequency + wanderPitchSeed, 0f) * 2f - 1f;
        float yawNoise = Mathf.PerlinNoise(Time.time * wanderFrequency + wanderYawSeed, 0f) * 2f - 1f;
        float wanderPitchDeg = pitchNoise * wanderAmplitudeDegrees * zoomFraction;
        float wanderYawDeg = yawNoise * wanderAmplitudeDegrees * zoomFraction;
        Quaternion wanderOffset = Quaternion.Euler(wanderPitchDeg, wanderYawDeg, 0f);

        cameraFollowTransform.rotation = cameraFollowBaseRotation * wanderOffset;
    }

    public void FixedUpdate()
    {
        if (entity == null || !entity.IsAlive)
        {
            return;
        }

        if (_rigidbody == null)
        {
            return;
        }

        if (MovementMode == ControllerMovementMode.Gravity)
        {
            if (desiredGravityForce != Vector3.zero)
            {
                _rigidbody.AddForce(desiredGravityForce);
            }

            Vector3 gravity = gravityController?.GetGravityVector() ?? Vector3.zero;
            if (gravity.sqrMagnitude > 0.01f)
            {
                Vector3 linearVelocity = _rigidbody.linearVelocity;
                Vector3 gravityDir = gravity.normalized;
                Vector3 velocityInGravityDir = Vector3.Dot(linearVelocity, gravityDir) * gravityDir;
                Vector3 velocityTangent = linearVelocity - velocityInGravityDir;

                if (velocityTangent.sqrMagnitude > gravityModeMaxSpeed * gravityModeMaxSpeed)
                {
                    velocityTangent = velocityTangent.normalized * gravityModeMaxSpeed;
                }

                if (isGrounded)
                {
                    float friction = desiredGravityForce == Vector3.zero ? groundStoppingFriction : groundFriction;
                    float speed = velocityTangent.magnitude;
                    float decel = friction * Time.fixedDeltaTime;
                    velocityTangent = speed > decel ? velocityTangent.normalized * (speed - decel) : Vector3.zero;
                }

                _rigidbody.linearVelocity = velocityTangent + velocityInGravityDir;

                if (isGrounded)
                {
                    DoGravityFootsteps(velocityTangent.magnitude * Time.fixedDeltaTime);
                }
                else
                {
                    gravityFootstepPhase = 0.0f;
                    gravityFootstepPreviousPhase = 0.0f;
                }
            }
            _preCollisionVelocity = _rigidbody.linearVelocity;
            return;
        }

        if (MovementMode == ControllerMovementMode.ZeroG)
        {
            // before any forces are added, so none are left over to move the player again after the stop
            UpdateRollRelease();
            UpdateStabilizedStop();
            // scaled up with the inertia, so the multiplier doesn't change how fast the player can roll
            _rigidbody.AddTorque(_pendingRollTorque * zeroGInertiaMultiplier, ForceMode.Force);
            _rigidbody.AddTorque(_pendingAutoRollAcceleration, ForceMode.Acceleration);
            _rigidbody.AddTorque(-_rigidbody.angularVelocity * rollDamping, ForceMode.Acceleration);
            HandleZeroGMovement();
            return;
        }

        // if we are in magnetized mode, apply sub-stepping to move across surfaces smoothly
        // we will move in increments, and reproject to find the new surface normal at each step
        if (MovementMode != ControllerMovementMode.Magnetized)
        {
            return;
        }

        GravitySourceComponent? gravitySource = gravityController?.GetActiveGravitySource();
        if (gravitySource == null)
        {
            Debug.Log("FirstPersonController: FixedUpdate - no gravity source");
            return;
        }

        // calculate relative velocity to the gravity source and the distance it represents
        Vector3 gravitySourceVelocity = Vector3.zero;
        if (gravitySource.TryGetComponent(out Rigidbody rBody))
        {
            // might not be necessary, but this includes angular velocity as well
            gravitySourceVelocity = rBody.GetPointVelocity(_rigidbody.position);
        }

        // separate into vertical and horizontal components along gravity. Uses our own persistent
        // magnetizedVelocity, never _rigidbody.linearVelocity - see field comment.
        Vector3 position = _rigidbody.position;
        Vector3 gravityVector = gravitySource.GetGravityVector(position);
        Vector3 rawVerticalAxis = (isGrounded && surfaceNormal.sqrMagnitude > 0.01f) ? surfaceNormal : -gravityVector.normalized;

        // debounce the raw per-tick surface normal before treating it as a corner candidate. A
        // single center-foot raycast straddling a real 90-degree edge can alternate between both
        // faces' normals tick to tick with the player's actual position barely moving - each flip
        // reads as a fresh corner, and because lastMagnetizedVerticalAxis used to be overwritten
        // unconditionally every tick, a single noisy sample became the new baseline the very next
        // tick was compared against, guaranteeing another "corner" and repeating forever (visible
        // as the player juddering in place instead of crossing the corner once). Require a
        // disagreeing candidate to repeat for magnetizedCornerConfirmTicks consecutive ticks before
        // it's accepted; until then, hold the last confirmed axis instead of the raw, noisy one.
        Vector3 verticalAxis = rawVerticalAxis;
        if (isGrounded && lastMagnetizedVerticalAxis.sqrMagnitude > 0.01f
            && Vector3.Angle(lastMagnetizedVerticalAxis, rawVerticalAxis) > magnetizedCornerAngleThreshold)
        {
            const float sameCandidateTolerance = 10f;
            if (pendingCornerAxisTicks > 0 && Vector3.Angle(pendingCornerAxisCandidate, rawVerticalAxis) <= sameCandidateTolerance)
            {
                pendingCornerAxisTicks++;
            }
            else
            {
                pendingCornerAxisCandidate = rawVerticalAxis;
                pendingCornerAxisTicks = 1;
            }

            if (pendingCornerAxisTicks < magnetizedCornerConfirmTicks)
            {
                verticalAxis = lastMagnetizedVerticalAxis;
            }
            else
            {
                pendingCornerAxisTicks = 0;
            }
        }
        else
        {
            pendingCornerAxisTicks = 0;
        }

        // hoisted out of the block below so the substep/obstacle-sweep code further down can also
        // see it - a corner tick needs to skip the normal force-based movement application, see there
        bool isCorner = false;

        if (isGrounded && lastMagnetizedVerticalAxis.sqrMagnitude > 0.01f)
        {
            float normalAngleDelta = Vector3.Angle(lastMagnetizedVerticalAxis, verticalAxis);
            isCorner = normalAngleDelta > magnetizedCornerAngleThreshold;

            if (isCorner)
            {
                pendingGravityAlignment = true;
            }

            // "move the capsule to the other wall": at a discrete corner the position that was
            // flush against the old face isn't flush against the new one - rather than letting
            // that gap/overlap play out through normal collision response, snap position to rest
            // exactly against the new wall instantly (identical technique to the rotation
            // depenetration correction above: find the capsule's lowest point along the new
            // normal, raycast once to find the real surface, translate by the exact gap). The
            // camera has no independent position of its own - it's always just cameraArm's rest
            // offset plus bob/dip (see ApplyCameraArmLocalPos) - so it moves with the capsule
            // automatically here with no compensation or lag needed.
            if (isCorner && bodyCollider != null)
            {
                float scaledHeight = bodyCollider.height * bodyCollider.transform.lossyScale.y;
                Vector3 worldCenter = position + transform.TransformVector(bodyCollider.center);
                Vector3 lowestPoint = worldCenter - verticalAxis * (scaledHeight / 2f);

                float castLift = groundedDistance;
                int groundMask = LayerMask.GetMask("Default");
                if (Physics.Raycast(lowestPoint + verticalAxis * castLift, -verticalAxis, out RaycastHit wallHit, castLift * 2f, groundMask))
                {
                    Vector3 positionDelta = verticalAxis * Vector3.Dot(wallHit.point - lowestPoint, verticalAxis);
                    position += positionDelta;
                }
            }

            // otherwise - gradual curvature, a slowly spinning platform, or a sharp corner taken
            // at normal walking speed - rotate our persistent velocity to match the surface's new
            // local orientation, so momentum doesn't bleed away by getting misread as "into
            // surface" and dropped every time the normal moves
            Quaternion surfaceRotationDelta = Quaternion.FromToRotation(lastMagnetizedVerticalAxis, verticalAxis);
            magnetizedVelocity = surfaceRotationDelta * magnetizedVelocity;
        }
        lastMagnetizedVerticalAxis = verticalAxis;

        float verticalSpeed = Vector3.Dot(magnetizedVelocity, verticalAxis);
        Vector3 tangentialVelocity = magnetizedVelocity - verticalSpeed * verticalAxis;
        Vector3 verticalVelocity;

        if (isGrounded)
        {
            // ease our own tracked tangential velocity towards the input-driven target instead of
            // snapping to it instantly - this also naturally slows to a stop when
            // desiredMovementVelocity is zero. A real surface would exert a normal force that
            // exactly cancels gravity's pull into it, so the vertical component is dropped entirely
            // rather than left to accumulate unbounded every frame with nothing to counter it.
            // Speeding up and slowing down use separate rates so releasing input (or a corner/
            // landing lowering the target) doesn't have to feel as snappy as accelerating does.
            float easeRate = desiredMovementVelocity.magnitude > tangentialVelocity.magnitude ? magnetizedAcceleration : magnetizedDeceleration;
            tangentialVelocity = Vector3.MoveTowards(tangentialVelocity, desiredMovementVelocity, easeRate * Time.fixedDeltaTime);
            verticalVelocity = Vector3.zero;
        }
        else
        {
            // airborne (e.g. still approaching a magnetized surface after leaving ZeroG, or having
            // just jumped off one): pass real momentum through untouched instead of easing towards
            // input, only clamping away any drift away from the surface (matching a real object in
            // flight not being slowed by moving away from a surface it hasn't reached yet)
            verticalVelocity = Mathf.Min(verticalSpeed, 0f) * verticalAxis;
        }

        Vector3 velocity = tangentialVelocity + verticalVelocity;

        float totalDistance = velocity.magnitude * Time.fixedDeltaTime;

        int substeps = Mathf.Max(1, Mathf.CeilToInt(totalDistance / substepDistance));
        float subDeltaTime = Time.fixedDeltaTime / substeps;

        for (int i = 0; i < substeps; i++)
        {
            if (!isCorner)
            {
                // calculate the new velocity at this step
                Vector3 gravityAtPosition = gravitySource.GetGravityVector(position);

                // while grounded, keep only the into-surface part of gravity (it holds us against
                // curved surfaces). Gravity points at the source's closest point, which can disagree
                // with the raycast ground normal (near edges, props on the surface); the along-surface
                // remainder then accelerates us sideways every tick, and once it outweighs
                // magnetizedDeceleration (e.g. a G_multiplier 2 source) speed builds without input
                // and never stops (TYL-14)
                if (isGrounded)
                {
                    gravityAtPosition = Vector3.Project(gravityAtPosition, verticalAxis);
                }

                velocity += gravityAtPosition * subDeltaTime;
            }

            // integrate the substep
            position += velocity * subDeltaTime;
        }

        // a corner tick already resolved position discretely above (the wall-snap raycast) and
        // rotated/fixed up magnetizedVelocity for the new face - running the normal force-based
        // movement (gravity accumulation) and obstacle-sweep on top of that in the same tick is
        // what produced the compounding oscillation: the sweep's "surface we're walking on"
        // exclusion is keyed off the still-active OLD gravity source, so right after snapping
        // onto the new face the sweep sees that new face as a blocking obstacle and shoves us
        // back off it, re-triggering the corner next tick. On a moving platform this is worse -
        // the sweep has no notion of the platform's own velocity, so it can read as blocked even
        // when there's plenty of room. Skipping the sweep for this one tick lets the discrete
        // corner resolution stand uncontested; normal sweeping resumes as soon as the corner
        // condition clears.
        if (!isCorner)
        {
            // sweep from the starting position to the projected position; if we would hit static geometry
            // other than the surface we are walking on, clamp movement to just before the point of contact
            // and slide along the obstacle's surface with whatever movement remains, instead of stopping dead
            Vector3 startPosition = _rigidbody.position;
            Vector3 movementDelta = position - startPosition;
            if (TryGetObstacleHit(startPosition, movementDelta, gravitySource, out float obstacleDistance, out Vector3 obstacleNormal, out Collider? obstacleCollider))
            {
                const float skinWidth = 0.01f;
                float clampedDistance = Mathf.Max(0f, obstacleDistance - skinWidth);
                Vector3 blockedPosition = startPosition + movementDelta.normalized * clampedDistance;

                GravitySourceComponent? swapTarget = isGrounded && obstacleCollider != null
                    ? FindSwapTargetSource(obstacleCollider, gravitySource)
                    : null;

                if (swapTarget != null)
                {
                    // walked into another magnetized surface we're inside the field of (e.g. two
                    // intersecting planes) - stop at contact and hand off to it like an inside corner
                    position = blockedPosition;
                    velocity = SwapToGravitySource(swapTarget, verticalAxis, obstacleNormal, velocity);
                }
                else
                {
                    Vector3 remainingDelta = movementDelta - movementDelta.normalized * clampedDistance;
                    Vector3 tangentDelta = Vector3.ProjectOnPlane(remainingDelta, obstacleNormal);

                    position = blockedPosition + tangentDelta;
                    velocity = Vector3.ProjectOnPlane(velocity, obstacleNormal);
                }
            }
        }

        // persist our own authoritative velocity for next frame - never read back from
        // _rigidbody.linearVelocity (see field comment)
        magnetizedVelocity = velocity;

        // apply final state to rigidbody, included the new adjusted velocity
        _rigidbody.position = position;
        _rigidbody.linearVelocity = gravitySourceVelocity + velocity;
        _preCollisionVelocity = _rigidbody.linearVelocity;

        // footsteps are a walking-on-a-surface cue - drive them from grounded travel only, not
        // raw speed, otherwise falling/flying past a surface at high speed plays footstep thuds
        // the whole way down even though the player isn't touching anything
        if (isGrounded)
        {
            // track distance for head bobbing. because it is a function of sine, we can just repeat the period over and over again
            distanceTraveled += totalDistance * headBobSpeed;
            while (distanceTraveled > 2.0f * Math.PI)
            {
                distanceTraveled -= 2.0f * (float)Math.PI;
            }

            DoMagnetizedHeadBob(totalDistance);
        }
    }

    void HandleMouseLook()
    {
        if (playerCamera == null || cameraArm == null)
        {
            return;
        }

        if (isTurningLook)
        {
            UpdateLookTurn();
            return;
        }

        if (!canLook)
        {
            return;
        }

        Vector2? lookInput = lookAction?.ReadValue<Vector2>();
        if (lookInput == null)
        {
            return;
        }

        float lookX, lookY;

        if (IsUsingGamepad)
        {
            // Gamepad: use Time.deltaTime for smooth, frame-independent rotation
            lookX = lookInput.Value.x * lookSensitivity * controllerLookMultiplier * Time.deltaTime;
            lookY = lookInput.Value.y * lookSensitivity * controllerLookMultiplier * Time.deltaTime;
        }
        else
        {
            // Mouse: don't use Time.deltaTime (mouse delta is already frame-independent)
            lookX = lookInput.Value.x * lookSensitivity;
            lookY = lookInput.Value.y * lookSensitivity;
        }

        float pitch = Mathf.Clamp(xRotation - lookY, -maxLookAngle, maxLookAngle);

        if (isLookConeActive)
        {
            ClampToLookCone(ref lookX, ref pitch);
            lookY = xRotation - pitch;
        }

        xRotation = pitch;

        cameraArm.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
        ApplyCameraArmLocalPos();
        transform.Rotate(transform.up, lookX, Space.World);

        // Cache look values for external use
        LastLookX = lookX;
        LastLookY = lookY;
    }

    // elliptical limit in yaw/pitch space around where the player was looking when the cone was set;
    // an overshoot is scaled back toward the center so pushing into the edge slides along it
    private void ClampToLookCone(ref float yawDelta, ref float pitch)
    {
        float yaw = lookConeYawHalfAngle > 0f ? lookConeYaw + yawDelta : 0f;
        float pitchOffset = lookConePitchHalfAngle > 0f ? pitch - lookConePitchCenter : 0f;

        float yawRatio = lookConeYawHalfAngle > 0f ? yaw / lookConeYawHalfAngle : 0f;
        float pitchRatio = lookConePitchHalfAngle > 0f ? pitchOffset / lookConePitchHalfAngle : 0f;
        float extent = yawRatio * yawRatio + pitchRatio * pitchRatio;

        if (extent > 1f)
        {
            float scale = 1f / Mathf.Sqrt(extent);
            yaw *= scale;
            pitchOffset *= scale;
        }

        yawDelta = yaw - lookConeYaw;
        lookConeYaw = yaw;
        pitch = lookConePitchCenter + pitchOffset;
    }

    private void ClampZeroGLookToCone()
    {
        if (cameraArm == null)
        {
            return;
        }

        Vector3 lookDirection = cameraArm.transform.forward;
        float anglePastEdge = Vector3.Angle(lookDirection, lookConeDirection) - lookConeYawHalfAngle;
        if (anglePastEdge > 0f)
        {
            FaceLookDirection(Vector3.RotateTowards(lookDirection, lookConeDirection, anglePastEdge * Mathf.Deg2Rad, 0f));
        }
    }

    private void HandleGrounded()
    {
        bool wasGrounded = isGrounded;
        isGrounded = false;

        if (gravityController == null)
        {
            return;
        }

        // used below to tell a genuine new landing apart from a re-collision blip against a surface
        // we're already attached to
        GravitySourceComponent? activeMagnetizedSource = MovementMode == ControllerMovementMode.Magnetized
            ? gravityController.GetActiveGravitySource()
            : null;

        Vector3 gravity = gravityController.GetGravityVector();
        if (gravity.sqrMagnitude < 0.01)
        {
            return;
        }

        Vector3 gravityDir = gravity.normalized;

        // while jumping, ignore the generous ground-proximity raycast until velocity is confirmed
        // moving back down towards the surface. requiring a small positive threshold (rather than
        // just "not ascending") also covers the frame right after the jump impulse is applied but
        // before physics has integrated it yet, where velocity still reads as ~0
        if (isJumping)
        {
            float velocityAlongGravity = _rigidbody != null ? Vector3.Dot(_rigidbody.linearVelocity, gravityDir) : 0f;
            if (velocityAlongGravity <= jumpLandingVelocityThreshold)
            {
                return;
            }
        }

        int groundMask = LayerMask.GetMask("Default");

        float halfRadius = bodyCollider != null ? bodyCollider.radius * bodyCollider.transform.lossyScale.x : 0f;

        // cast from the base of the capsule rather than the object's own transform, since the
        // collider's center/height offset means transform.position isn't at the character's feet
        Vector3 footPosition = bodyCollider != null
            ? transform.TransformPoint(bodyCollider.center) - transform.up * (bodyCollider.height * bodyCollider.transform.lossyScale.y / 2f)
            : transform.position;

        // the feet rest exactly on (or, after gravity pushes them in, slightly inside) the surface, and
        // a ray that starts inside a collider never reports it - so start every ground ray a little
        // above the feet and extend it by the same amount, the same way the depenetration casts do
        const float castLift = 0.1f;

        // perform the middle raycast, this can give us a hint to determine if we are over an edge or not,
        // and also allows us to early-out walking on magnetized surfaces with a steep angle
        if (Physics.Raycast(new Ray(footPosition - gravityDir * castLift, gravityDir), out RaycastHit centerHit, groundedDistance + castLift, groundMask))
        {
            isGrounded = true;
            magnetizedJumpInProgress = false;
            surfaceNormal = centerHit.normal;

            // only a genuine new landing - not still attached to the same surface we already were -
            // should reset landing-tracking state or reapply landing momentum. Without this, the
            // body reorienting toward the new "up" can briefly clip the geometry it's already stuck
            // to, and that re-collision was being treated as a brand new landing.
            bool isGenuineLanding = !wasGrounded && activeMagnetizedSource != attachedMagnetizedSource;
            attachedMagnetizedSource = activeMagnetizedSource;

            if (isGenuineLanding)
            {
                // don't compare against whatever axis was tracked while airborne (an approximation
                // based on gravity direction, not the actual surface) - that mismatch alone can look
                // like a sharp corner on a steeply angled surface and wrongly trigger a corner crossing
                // right at the moment of landing
                lastMagnetizedVerticalAxis = Vector3.zero;
                pendingGravityAlignment = true;
                ApplyLandingMomentum();
            }

            if (isJumping)
            {
                TriggerLandingSound();
                isJumping = false;
            }

            return;
        }

        Vector3 ray = new();
        uint numHits = 0;

        // perform the other eight raycasts to help with ground detection on edges and corners
        // we also know our center is not grounded, so sum the grounded ray positions to create a ray we can use to search for the wall we are walking off of
        for (int i = 0; i <= 2; i++)
        {
            for (int j = 0; j <= 2; j++)
            {
                if (i == 1 && j == 1)
                {
                    continue;
                }

                Vector3 offset = transform.right * ((i - 1) * halfRadius) + transform.forward * ((j - 1) * halfRadius);
                if (Physics.Raycast(new Ray(footPosition + offset - gravityDir * castLift, gravityDir), groundedDistance + castLift, groundMask))
                {
                    ++numHits;
                    ray += offset;
                    isGrounded = true;
                }
            }
        }

        if (isGrounded)
        {
            magnetizedJumpInProgress = false;

            // see comment at the other landing branch above
            bool isGenuineLanding = !wasGrounded && activeMagnetizedSource != attachedMagnetizedSource;
            attachedMagnetizedSource = activeMagnetizedSource;

            if (isGenuineLanding)
            {
                lastMagnetizedVerticalAxis = Vector3.zero;
                pendingGravityAlignment = true;
            }

            if (isJumping)
            {
                TriggerLandingSound();
                isJumping = false;
            }

            // this ray is diagonal and should point back towards the wall we are walking off of from the center
            ray /= numHits;
            ray += gravityDir;
            ray.Normalize();

            // long enough to keep finding the wall across several physics ticks while walking over the
            // edge, so the corner debounce in FixedUpdate sees the same wall normal repeatedly
            const float edgeRayDistance = 1.0f;
            if (Physics.Raycast(new Ray(footPosition, ray), out RaycastHit edgeHit, edgeRayDistance, groundMask))
            {
                surfaceNormal = edgeHit.normal;
            }
            else
            {
                surfaceNormal = -gravityDir;
            }

            if (isGenuineLanding)
            {
                ApplyLandingMomentum();
            }
        }

        // Magnetized attachment isn't "resting on top of" a surface the way Gravity mode's ground
        // check assumes - the raycasts above can momentarily miss (seams, curvature, substep
        // integration noise) without the player having actually left the surface. The only
        // deliberate way to leave a magnetized surface is jumping, so treat every other case as
        // still grounded, keeping whatever surfaceNormal was last detected.
        // Requires wasGrounded: this only protects an EXISTING attachment from raycast noise. It
        // must not fabricate a first attachment out of nothing - MovementMode flips to Magnetized
        // as soon as the gravity field is entered, often well before the player physically reaches
        // the surface, and forcing isGrounded true during that approach fed a bogus/stale
        // surfaceNormal into the rest of the grounded logic (corner-detection included), which was
        // triggering spurious corner crossings before real contact and causing genuine PhysX bounces instead.
        if (!isGrounded && wasGrounded && MovementMode == ControllerMovementMode.Magnetized && !magnetizedJumpInProgress)
        {
            isGrounded = true;
        }
    }

    private void ApplyLandingMomentum()
    {
        // magnetizedVelocity is kept accurate through the airborne approach (see the Magnetized
        // FixedUpdate block), so it already holds the real incoming speed here - boost only the
        // tangential (along-surface) part so the landing reads well, leaving the into-surface part
        // alone (it gets dropped entirely next frame now that we're grounded, see FixedUpdate)
        if (MovementMode != ControllerMovementMode.Magnetized)
        {
            return;
        }

        Vector3 verticalAxis = surfaceNormal.sqrMagnitude > 0.01f ? surfaceNormal.normalized : magnetizedVelocity.normalized;
        Vector3 tangential = Vector3.ProjectOnPlane(magnetizedVelocity, verticalAxis);
        Vector3 vertical = magnetizedVelocity - tangential;

        // the literal incoming direction can feel arbitrary/wrong on landing (e.g. you were drifting
        // sideways while looking straight ahead) - bias it towards where the camera is actually
        // looking (projected onto the surface) so the boost reads as "launched where you're aiming"
        // rather than a strict physics carry-over. This is resolved before the speed curve below
        // and applied regardless of how much that curve ends up scaling the result, so even a
        // near-standstill landing still nudges towards camera-forward instead of being left in
        // whatever raw incoming direction it had (or skipped entirely once its magnitude is tiny).
        Vector3 tangentialDirection = tangential.sqrMagnitude > 0.0001f ? tangential.normalized : Vector3.zero;
        Vector3 boostedDirection = tangentialDirection;
        if (cameraArm != null)
        {
            Vector3 cameraForwardOnSurface = Vector3.ProjectOnPlane(cameraArm.transform.forward, verticalAxis);
            if (cameraForwardOnSurface.sqrMagnitude > 0.0001f)
            {
                Vector3 cameraDirection = cameraForwardOnSurface.normalized;
                boostedDirection = tangentialDirection.sqrMagnitude > 0.0001f
                    ? Vector3.Slerp(tangentialDirection, cameraDirection, magnetizedLandingMomentumCameraAlignment).normalized
                    : cameraDirection;
            }
        }

        // scale the boost linearly with landing speed - 0 at a standstill, 1 at/above
        // then remapped from that 0-1 range onto a separate, much smaller ceiling (magnetizedLandingMaxSpeed)
        // rather than the raw flight speed itself.
        float speedRatio = Mathf.Clamp01(tangential.magnitude / maxFlightSpeed);
        Vector3 boostedTangential = boostedDirection * (speedRatio * magnetizedLandingMaxSpeed);

        magnetizedVelocity = boostedTangential + vertical;
    }

    private void HandleJump()
    {
        if (!canJump || jumpAction == null || !jumpAction.WasPressedThisFrame())
        {
            return;
        }

        // Check cooldown to prevent jump spamming
        if (Time.time - lastJumpTime < jumpCooldown)
        {
            return;
        }

        if (!isGrounded)
        {
            return;
        }

        if (gravityController == null)
        {
            return;
        }

        Vector3 gravity = gravityController.GetGravityVector();
        if (gravity.sqrMagnitude < 0.01f)
        {
            return;
        }

        if (_rigidbody == null)
        {
            return;
        }

        // Jump in the opposite direction of gravity
        Vector3 jumpDirection = -gravity.normalized;
        _rigidbody.AddForce(jumpDirection * jumpForce, ForceMode.Impulse);
        oxygenSystem?.DepleteOxygen(jumpOxygenCost);

        // Record jump time for cooldown
        lastJumpTime = Time.time;
        isJumping = true;
    }

    private void OnActiveGravitySourceChanged(GravitySourceComponent? newSource)
    {
        if (isSwappingGravitySource)
        {
            return;
        }

        if (movementMode == ControllerMovementMode.Magnetized)
        {
            SetMovementMode(ControllerMovementMode.Gravity);
        }
    }

    private void OnInteractPerformed(InputAction.CallbackContext context)
    {
        interactSystem?.TryInteractFirst();
    }

    private void OnMagnetizedJump(InputAction.CallbackContext context)
    {
        if (!canJump)
        {
            return;
        }

        if (_rigidbody != null && gravityController != null && cameraArm != null)
        {
            Vector3 gravity = gravityController.GetGravityVector();
            GravitySourceComponent? activeSource = gravityController.GetActiveGravitySource();
            Vector3 launchPosition = transform.position;

            // Direction is captured entirely at press: raycast along the camera's forward; if
            // it hits any surface, aim at that point, otherwise use camera-forward directly.
            Vector3 launchDirection;
            Ray jumpRay = new Ray(cameraArm.transform.position, cameraArm.transform.forward);
            if (Physics.Raycast(jumpRay, out RaycastHit jumpHit, jumpTargetRaycastDistance, LayerMask.GetMask("Default")))
            {
                Vector3 toTarget = jumpHit.point - launchPosition;
                launchDirection = toTarget.AlmostZero() ? cameraArm.transform.forward : toTarget.normalized;
            }
            else
            {
                launchDirection = cameraArm.transform.forward;
            }

            Vector3 upDirection = -1.0f * gravity.normalized;

            if (launchDirection.AlmostZero() || upDirection.AlmostZero())
            {
                return;
            }

            gravityController.SetNextTransitionTorqueAxis(launchDirection);

            if (activeSource != null)
            {
                ignoredGravitySource = activeSource;
                ignoredGravityDirection = gravity.normalized;
                ignoredSourceSetTime = Time.time;
                activeSource.isGravityEnabled = false;
            }

            if (jumpThrustCoroutine != null)
            {
                StopCoroutine(jumpThrustCoroutine);
                StopJumpThrustSound();
                jumpThrustOxygenContribution = 0.0f;
            }

            // mark the jump so HandleGrounded() knows this is the one deliberate way to leave a
            // magnetized surface, rather than a ground-detection glitch. Deliberately a separate
            // flag from isJumping: SetMovementMode() unconditionally resets isJumping on every
            // transition (it only means "arm the Gravity-mode landing sound"), and a magnetized
            // jump typically bounces through ZeroG while its gravity source is briefly disabled -
            // isJumping would get wiped out mid-flight, well before the player actually lands.
            magnetizedJumpInProgress = true;
            // we're deliberately leaving - a later landing (even back on this same surface) should
            // be treated as genuinely new, not a re-collision against a surface we never left
            attachedMagnetizedSource = null;

            jumpThrustCoroutine = StartCoroutine(JumpThrust(upDirection, jumpThrustForce, launchDirection, jumpForwardThrust, magnetizedJumpOxygenCost));
        }
    }

    private void HandleMovementSubStepped()
    {
        Vector2? moveInput = canMove ? moveAction?.ReadValue<Vector2>() : Vector2.zero;
        if (moveInput == null)
        {
            desiredMovementVelocity = Vector3.zero;
            return;
        }

        IsMagnetizedWalking = moveInput.Value.sqrMagnitude > 0f;

        // calculate movement direction in world space
        Vector3 direction = (transform.right * moveInput.Value.x + transform.forward * moveInput.Value.y).normalized;

        // store desired movement velocity (will be applied in FixedUpdate)
        desiredMovementVelocity = direction * maxMagnetizedWalkSpeed * moveInput.Value.magnitude;
    }

    private void HandleMovement()
    {
        Vector2? moveInput = canMove ? moveAction?.ReadValue<Vector2>() : Vector2.zero;

        if (moveInput == null)
        {
            desiredGravityForce = Vector3.zero;
            return;
        }

        float adjustedMoveForce = moveForce;
        if (!isGrounded)
        {
            adjustedMoveForce *= airControlMultiplier;
        }

        Vector3 direction = (transform.right * moveInput.Value.x + transform.forward * moveInput.Value.y).normalized;
        desiredGravityForce = direction * adjustedMoveForce;

        gravityModeMaxSpeed = isGrounded ? maxWalkSpeed : maxJumpSpeed;
    }

    void StartRotationThrustSound()
    {
        if (isRotationThrustPlaying)
        {
            return;
        }

        AkUnitySoundEngine.PostEvent("play_thrust_loop", gameObject);
        isRotationThrustPlaying = true;
    }

    void StopRotationThrustSound()
    {
        if (!isRotationThrustPlaying)
        {
            return;
        }

        AkUnitySoundEngine.ExecuteActionOnEvent("play_thrust_loop", AkActionOnEventType.AkActionOnEventType_Stop, gameObject);
        AkUnitySoundEngine.PostEvent("play_thrust_stop", gameObject);
        isRotationThrustPlaying = false;
    }

    void StartJumpThrustSound()
    {
        if (isJumpThrustSoundPlaying)
        {
            return;
        }

        AkUnitySoundEngine.PostEvent("play_thrust_forward_loop", gameObject);
        isJumpThrustSoundPlaying = true;
    }

    void StopJumpThrustSound()
    {
        if (!isJumpThrustSoundPlaying)
        {
            return;
        }

        AkUnitySoundEngine.ExecuteActionOnEvent("play_thrust_forward_loop", AkActionOnEventType.AkActionOnEventType_Stop, gameObject);
        AkUnitySoundEngine.PostEvent("stop_thrust_forward_loop", gameObject);
        isJumpThrustSoundPlaying = false;
    }

    void StartThrustForwardSound()
    {
        if (isThrustForwardPlaying)
        {
            return;
        }

        AkUnitySoundEngine.PostEvent("play_thrust_forward_loop", gameObject);
        isThrustForwardPlaying = true;
    }

    void StopThrustForwardSound()
    {
        if (!isThrustForwardPlaying)
        {
            return;
        }

        AkUnitySoundEngine.PostEvent("stop_thrust_forward_loop", gameObject);
        isThrustForwardPlaying = false;
    }

    void StartMagnetizedSound()
    {
        if (isMagnetizedSoundPlaying)
        {
            return;
        }

        AkUnitySoundEngine.PostEvent("play_magnetized", gameObject);
        isMagnetizedSoundPlaying = true;
    }

    void StopMagnetizedSound()
    {
        if (!isMagnetizedSoundPlaying)
        {
            return;
        }

        AkUnitySoundEngine.PostEvent("stop_magnetized", gameObject);
        isMagnetizedSoundPlaying = false;
    }

    // owns the magnetized-sound distance check generically across every magnetizable source in
    // the scene (mesh, plane, point, ...), each of which just exposes a raw geometric distance
    // via GetDistanceToSurface. Finds the closest one, applies magnetizeRadius, and drives the
    // play/stop loop plus the DistanceToSurface RTPC (0 = at the surface, 100 = at magnetizedSoundRange)
    void HandleMagnetizedSound()
    {
        // this is a pre-magnetization approach cue only - once the player is actually caught by
        // a surface (MovementMode.Magnetized) or standing on one, it must stay silent
        if (isGrounded || MovementMode == ControllerMovementMode.Magnetized)
        {
            StopMagnetizedSound();
            return;
        }

        Vector3 position = transform.position;
        float closestDistance = float.PositiveInfinity;

        // the registry follows levels streaming in and out, so surfaces in a newly loaded level count too
        IReadOnlyList<GravitySourceComponent> sources = Registry<GravitySourceComponent>.All;
        for (int i = 0; i < sources.Count; i++)
        {
            GravitySourceComponent? source = sources[i];
            if (source == null || !source.isMagnetized || !source.isGravityEnabled)
            {
                continue;
            }

            float distance = source.GetDistanceToSurface(position) - magnetizeRadius;
            if (distance < closestDistance)
            {
                closestDistance = distance;
            }
        }

        if (closestDistance <= magnetizedSoundRange)
        {
            StartMagnetizedSound();

            float distanceRatio = Mathf.Clamp01(closestDistance / magnetizedSoundRange);
            AkUnitySoundEngine.SetRTPCValue("DistanceToSurface", distanceRatio * 100f, gameObject);
        }
        else
        {
            StopMagnetizedSound();
        }
    }

    void HandleZeroGLook()
    {
        if (_rigidbody == null || playerCamera == null || cameraArm == null)
        {
            return;
        }

        if (isTurningLook)
        {
            UpdateLookTurn();
        }

        if (!canLook || isTurningLook)
        {
            _pendingRollTorque = Vector3.zero;
            _pendingAutoRollAcceleration = Vector3.zero;
            rotationOxygenContribution = 0.0f;
            StopRotationThrustSound();
            return;
        }

        Vector2? lookInput = lookAction?.ReadValue<Vector2>();
        if (lookInput != null)
        {
            float lookX, lookY;

            if (IsUsingGamepad)
            {
                // Gamepad: use Time.deltaTime for smooth, frame-independent rotation
                lookX = lookInput.Value.x * lookSensitivity * controllerLookMultiplier * Time.deltaTime;
                lookY = lookInput.Value.y * lookSensitivity * controllerLookMultiplier * Time.deltaTime;
            }
            else
            {
                // Mouse: don't use Time.deltaTime (mouse delta is already frame-independent)
                lookX = lookInput.Value.x * lookSensitivity;
                lookY = lookInput.Value.y * lookSensitivity;
            }

            // Apply pitch and yaw rotation to the rigidbody using the arm's forward as reference -
            // cameraArm is the instant, authoritative pivot; playerCamera is a visually-smoothed
            // follower and must never be read for control/gameplay purposes (see its declaration)
            Vector3 eyePivot = transform.TransformPoint(eyePivotLocal);
            _rigidbody.transform.RotateAround(eyePivot, cameraArm.transform.up, lookX);
            _rigidbody.transform.RotateAround(eyePivot, cameraArm.transform.right, -lookY);

            // Cache look values for external use
            LastLookX = lookX;
            LastLookY = lookY;
        }

        if (isLookConeActive)
        {
            ClampZeroGLookToCone();
        }

        float rotateLeftInput = rotateLeftAction?.ReadValue<float>() ?? 0f;
        float rotateRightInput = rotateRightAction?.ReadValue<float>() ?? 0f;

        float rollInput = rotateLeftInput - rotateRightInput;
        if (Mathf.Abs(rollInput) > 0.01f)
        {
            _pendingRollTorque = transform.forward * rollInput * rollSpeed;
            _pendingAutoRollAcceleration = Vector3.zero;
            rotationOxygenContribution = rotationOxygenBurnRate;
            StartRotationThrustSound();
        }
        else
        {
            _pendingRollTorque = Vector3.zero;

            bool stabilizeActive = canStabilize && (stabilizeAction?.IsPressed() ?? false);
            bool isStabilizingAngularVelocity = stabilizeActive && _rigidbody.angularVelocity.magnitude >= stabilizeStopAngularSpeed;
            if (isStabilizingAngularVelocity)
            {
                rotationOxygenContribution = rotationOxygenBurnRate;
                StartRotationThrustSound();
            }
            else
            {
                rotationOxygenContribution = 0.0f;
                StopRotationThrustSound();
            }

            // orient player to align with gravity, but only if we're looking at a surface we can magnetize to
            bool isLookingAtMagnetizableSurface = false;
            Ray forwardRay = new Ray(cameraArm.transform.position, cameraArm.transform.forward);
            if (Physics.Raycast(forwardRay, out RaycastHit lookHit, jumpTargetRaycastDistance, LayerMask.GetMask("Default")))
            {
                GravitySourceComponent? lookedAtGravitySource = lookHit.collider.GetComponentInParent<GravitySourceComponent>();
                isLookingAtMagnetizableSurface = lookedAtGravitySource != null && lookedAtGravitySource.isMagnetized;
            }

            if (_rigidbody.linearVelocity.magnitude >= autoRollMinSpeed
                && Physics.Raycast(forwardRay, out RaycastHit surfaceHit, autoRollRaycastDistance)
                // 0 = looking straight along the surface (grazing), 90 = looking straight into it (head-on)
                && 90f - Vector3.Angle(transform.forward, -surfaceHit.normal) < autoRollAngleThreshold
                && Vector3.Angle(transform.forward, forwardRay.direction) < autoRollLookAngleThreshold
                && isLookingAtMagnetizableSurface)
            {
                Vector3 normalOnPlane = Vector3.ProjectOnPlane(surfaceHit.normal, transform.forward);
                if (normalOnPlane.sqrMagnitude > 0.001f)
                {
                    float t = surfaceHit.distance / autoRollRaycastDistance;
                    float easing = Mathf.Log(1f + (1f - t) * (Mathf.Exp(1f) - 1f));
                    float angle = Vector3.SignedAngle(transform.up, normalOnPlane.normalized, transform.forward);
                    float rollAngularSpeedDeg = Vector3.Dot(_rigidbody.angularVelocity, transform.forward) * Mathf.Rad2Deg;

                    // Critically damped (zeta = 1): closes `angle` to 0 in ~autoRollSettleTime with no overshoot,
                    // regardless of the player's mass/inertia (applied via ForceMode.Acceleration in FixedUpdate).
                    float omega = 2f / Mathf.Max(autoRollSettleTime, 0.01f);
                    float accelerationDeg = (angle * omega * omega - rollAngularSpeedDeg * 2f * omega) * easing;
                    _pendingAutoRollAcceleration = transform.forward * accelerationDeg * Mathf.Deg2Rad;
                }
                else
                {
                    _pendingAutoRollAcceleration = Vector3.zero;
                }
            }
            else
            {
                _pendingAutoRollAcceleration = Vector3.zero;
            }
        }
    }

    void HandleZeroGMovement()
    {
        if (_rigidbody == null || playerCamera == null || cameraArm == null)
        {
            return;
        }

        bool? isStabilizePressed = stabilizeAction?.IsPressed();

        if (isStabilizePressed == null)
        {
            return;
        }

        bool stabilizeActive = canStabilize && isStabilizePressed.Value;

        float forwardThrustInput = canThrust ? (forwardThrustAction?.ReadValue<float>() ?? 0f) : 0f;
        float backwardThrustInput = canThrust ? (backwardThrustAction?.ReadValue<float>() ?? 0f) : 0f;
        float leftThrustInput = canThrust ? (leftThrustAction?.ReadValue<float>() ?? 0f) : 0f;
        float rightThrustInput = canThrust ? (rightThrustAction?.ReadValue<float>() ?? 0f) : 0f;
        float upThrustInput = canThrust ? (upThrustAction?.ReadValue<float>() ?? 0f) : 0f;
        float downThrustInput = canThrust ? (downThrustAction?.ReadValue<float>() ?? 0f) : 0f;

        Vector3 velocity = _rigidbody.linearVelocity;

        // velocity as of last FixedUpdate already reflects last step's applied forces (AddForce isn't
        // integrated until the physics engine steps after FixedUpdate returns, so we compare against
        // the previous step's result rather than trying to read this step's change back immediately)
        float velocityChangeLastStep = (velocity - _previousZeroGVelocity).magnitude;
        _previousZeroGVelocity = velocity;

        bool isManualThrusting = forwardThrustInput > 0f || backwardThrustInput > 0f
            || leftThrustInput > 0f || rightThrustInput > 0f
            || upThrustInput > 0f || downThrustInput > 0f;
        bool isStabilizingLinearVelocity = stabilizeActive && velocity.magnitude >= stabilizeStopSpeed;
        if (isManualThrusting || isStabilizingLinearVelocity)
        {
            StartThrustForwardSound();
        }
        else
        {
            StopThrustForwardSound();
        }

        Vector3 stabilizationAccelForce = Vector3.zero;
        if (stabilizeActive)
        {
            stabilizationAccelForce = -velocity * (1.0f - stabilizeMultiplier);

            Vector3 angularVelocity = _rigidbody.angularVelocity;
            Vector3 stabilizationTorque = -angularVelocity * (1.0f - stabilizeMultiplier);
            _rigidbody.AddTorque(stabilizationTorque, ForceMode.Acceleration);
        }

        Vector3 thrustVector = Vector3.zero;
        thrustVector += cameraArm.transform.forward * forwardThrustInput;
        thrustVector += -cameraArm.transform.forward * backwardThrustInput;
        thrustVector += -cameraArm.transform.right * leftThrustInput;
        thrustVector += cameraArm.transform.right * rightThrustInput;
        thrustVector += cameraArm.transform.up * upThrustInput;
        thrustVector += -cameraArm.transform.up * downThrustInput;

        // burn oxygen in proportion to the velocity change the thrust actually produced last step,
        // so it drops to zero once the speed clamp fully absorbs further thrust in the same direction,
        // and rises naturally when redirecting a fast-moving body (a bigger delta-v to turn a bigger vector)
        float movementOxygenBurnRate;
        if (stabilizeActive && velocity.sqrMagnitude > 1.0f)
        {
            movementOxygenBurnRate = 1.0f;
        }
        else if (thrustVector.sqrMagnitude > 0.0f)
        {
            // floor at minOxygenBurnRate while actively holding thrust, even once the speed clamp
            // has absorbed all further acceleration - a real thruster still burns fuel while firing,
            // it shouldn't go free just because you've reached max speed
            float maxPossibleVelocityChange = (flightForce / _rigidbody.mass) * Time.fixedDeltaTime;
            movementOxygenBurnRate = maxPossibleVelocityChange > 0f
                ? Mathf.Max(minOxygenBurnRate, Mathf.Clamp01(velocityChangeLastStep / maxPossibleVelocityChange))
                : minOxygenBurnRate;
        }
        else
        {
            movementOxygenBurnRate = 0.0f;
        }

        oxygenBurnRate = Math.Max(Math.Max(movementOxygenBurnRate, rotationOxygenContribution), jumpThrustOxygenContribution);

        _rigidbody.AddForce(thrustVector.normalized * flightForce);

        Vector3 idleDampingAccelForce = Vector3.zero;
        if (!stabilizeActive && thrustVector.sqrMagnitude == 0f)
        {
            idleDampingAccelForce = -_rigidbody.linearVelocity * zeroGIdleDamping;
        }

        _rigidbody.AddForce(stabilizationAccelForce + idleDampingAccelForce, ForceMode.Acceleration);

        velocity = _rigidbody.linearVelocity;
        if (velocity.magnitude > maxFlightSpeed)
        {
            _rigidbody.linearVelocity = velocity.normalized * maxFlightSpeed;
        }
    }

    // only spin left over from the roll input is braked, so auto-roll and spins set by other scripts are unaffected
    private void UpdateRollRelease()
    {
        if (_rigidbody == null)
        {
            return;
        }

        if (_pendingRollTorque != Vector3.zero)
        {
            isStoppingRoll = true;
            return;
        }

        if (!isStoppingRoll)
        {
            return;
        }

        // auto-roll waits until the roll has stopped
        _pendingAutoRollAcceleration = Vector3.zero;

        if (_rigidbody.angularVelocity.magnitude < stabilizeStopAngularSpeed)
        {
            _rigidbody.angularVelocity = Vector3.zero;
            isStoppingRoll = false;
            return;
        }

        _rigidbody.AddTorque(-_rigidbody.angularVelocity * rollReleaseDamping, ForceMode.Acceleration);
    }

    private void UpdateStabilizedStop()
    {
        if (_rigidbody == null)
        {
            return;
        }

        bool stabilizeActive = canStabilize && (stabilizeAction?.IsPressed() ?? false);

        // thrusting or rolling while stabilizing has to be able to build up speed from rest
        bool isMovementStopped = stabilizeActive && !IsThrustInputActive()
            && _rigidbody.linearVelocity.magnitude < stabilizeStopSpeed;
        bool isSpinStopped = stabilizeActive && _pendingRollTorque == Vector3.zero && _pendingAutoRollAcceleration == Vector3.zero
            && _rigidbody.angularVelocity.magnitude < stabilizeStopAngularSpeed;

        if (isMovementStopped)
        {
            _rigidbody.linearVelocity = Vector3.zero;
        }

        if (isSpinStopped)
        {
            _rigidbody.angularVelocity = Vector3.zero;
        }

        if (!isMovementStopped || !isSpinStopped)
        {
            isStabilized = false;
            return;
        }

        if (!isStabilized)
        {
            isStabilized = true;
            AkUnitySoundEngine.PostEvent("play_stabilized", gameObject);
        }
    }

    private bool IsThrustInputActive()
    {
        if (!canThrust)
        {
            return false;
        }

        InputAction?[] thrustActions = { forwardThrustAction, backwardThrustAction, leftThrustAction, rightThrustAction, upThrustAction, downThrustAction };
        foreach (InputAction? thrustAction in thrustActions)
        {
            if (thrustAction != null && thrustAction.ReadValue<float>() > 0f)
            {
                return true;
            }
        }

        return false;
    }

    // each half extent is the furthest the camera moves (meters) or turns (degrees) either way on that axis;
    // new offsets are picked every updateInterval seconds
    public void TriggerCameraShake(float duration, Vector3 positionHalfExtents, Vector3 rotationHalfExtents, float updateInterval)
    {
        cameraShakeTimeLeft = duration;
        cameraShakePositionHalfExtents = positionHalfExtents;
        cameraShakeRotationHalfExtents = rotationHalfExtents;
        cameraShakeUpdateInterval = updateInterval;
        cameraShakeUpdateTimer = 0f;
    }

    // added on top of the finished camera pose each frame and never fed back into the follow state, so the
    // camera is exactly where it should be once the shake ends
    private void ApplyCameraShake()
    {
        if (cameraFollowTransform == null || cameraShakeTimeLeft <= 0f)
        {
            return;
        }

        cameraShakeTimeLeft -= Time.deltaTime;
        cameraShakeUpdateTimer -= Time.deltaTime;
        if (cameraShakeUpdateTimer <= 0f)
        {
            cameraShakeUpdateTimer = cameraShakeUpdateInterval;
            cameraShakePositionOffset = GetRandomOffset(cameraShakePositionHalfExtents);
            cameraShakeRotationOffset = GetRandomOffset(cameraShakeRotationHalfExtents);
        }

        cameraFollowTransform.position += cameraFollowTransform.rotation * cameraShakePositionOffset;
        cameraFollowTransform.rotation *= Quaternion.Euler(cameraShakeRotationOffset);
    }

    private static Vector3 GetRandomOffset(Vector3 halfExtents)
    {
        return new Vector3(
            UnityEngine.Random.Range(-halfExtents.x, halfExtents.x),
            UnityEngine.Random.Range(-halfExtents.y, halfExtents.y),
            UnityEngine.Random.Range(-halfExtents.z, halfExtents.z));
    }

    private bool TryGetObstacleHit(Vector3 startPosition, Vector3 movementDelta, GravitySourceComponent gravitySource, out float hitDistance, out Vector3 hitNormal, out Collider? hitCollider)
    {
        hitDistance = 0f;
        hitNormal = Vector3.zero;
        hitCollider = null;

        if (bodyCollider == null)
        {
            return false;
        }

        float distance = movementDelta.magnitude;
        if (distance < 0.0001f)
        {
            return false;
        }

        float scaledHeight = bodyCollider.height * bodyCollider.transform.lossyScale.y;
        float scaledRadius = bodyCollider.radius * bodyCollider.transform.lossyScale.x;
        Vector3 worldCenter = startPosition + transform.TransformVector(bodyCollider.center);
        Vector3 p1 = worldCenter + transform.up * (scaledHeight / 2f - scaledRadius);
        Vector3 p2 = worldCenter - transform.up * (scaledHeight / 2f - scaledRadius);
        int groundMask = LayerMask.GetMask("Default");

        RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, scaledRadius, movementDelta / distance, distance, groundMask, QueryTriggerInteraction.Ignore);

        bool foundHit = false;
        float closestDistance = float.MaxValue;
        Vector3 closestNormal = Vector3.zero;
        Collider? closestCollider = null;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == bodyCollider)
            {
                continue;
            }

            // the surface we are actively standing on is expected to overlap us and must be
            // ignored so walking across it isn't treated as hitting a wall - but that exemption
            // must not apply while still airborne/approaching it, or a fast fall/bounce has zero
            // collision protection against the very surface it's heading for (HandleGrounded's
            // raycasts are periodic and discrete, and can simply be outrun at speed, tunnelling
            // straight through). Only skip it once we're actually attached.
            // gravity sources are nested under their own surface's collider (not a shared scene-graph root),
            // so walk up from the gravity source instead of comparing transform.root
            if (isGrounded && gravitySource.transform.IsChildOf(hit.collider.transform))
            {
                continue;
            }

            if (hit.distance < closestDistance)
            {
                closestDistance = hit.distance;
                closestNormal = hit.normal;
                closestCollider = hit.collider;
                foundHit = true;
            }
        }

        if (foundHit)
        {
            hitDistance = closestDistance;
            hitNormal = closestNormal;
            hitCollider = closestCollider;
        }

        return foundHit;
    }

    // re-roots all Magnetized surface-tracking state onto newSource's surface and returns velocity
    // carried over onto it - walking forward into the new surface continues as walking up it
    private Vector3 SwapToGravitySource(GravitySourceComponent newSource, Vector3 oldUp, Vector3 newUp, Vector3 velocity)
    {
        Quaternion swapRotation = Quaternion.FromToRotation(oldUp, newUp);

        // only the along-surface part carries over; anything into the old surface is dropped
        Vector3 carriedVelocity = swapRotation * Vector3.ProjectOnPlane(velocity, oldUp);

        // input direction is still expressed in the old frame until next Update() - rotate it too so
        // a FixedUpdate tick before then doesn't push us straight back into the new surface
        desiredMovementVelocity = swapRotation * desiredMovementVelocity;

        // already on the new surface - neither a corner (debounce/isCorner) nor a genuine landing
        surfaceNormal = newUp;
        lastMagnetizedVerticalAxis = newUp;
        pendingCornerAxisTicks = 0;
        attachedMagnetizedSource = newSource;

        // Update() snaps the body onto the new up and depenetrates, same as a corner crossing
        pendingGravityAlignment = true;

        if (gravityController != null)
        {
            isSwappingGravitySource = true;
            gravityController.SetPreferredSource(newSource);
            isSwappingGravitySource = false;
        }

        return carriedVelocity;
    }

    // another magnetized source we're already inside whose surface owns hitCollider - walking into
    // it should hand us off to it rather than treat it as a wall
    private GravitySourceComponent? FindSwapTargetSource(Collider hitCollider, GravitySourceComponent currentSource)
    {
        if (gravityController == null)
        {
            return null;
        }

        foreach (GravitySourceComponent source in gravityController.GetGravitySources())
        {
            if (source == currentSource || !source.isMagnetized || !source.isGravityEnabled)
            {
                continue;
            }

            // same nesting convention as TryGetObstacleHit's own-surface exclusion
            if (source.transform.IsChildOf(hitCollider.transform))
            {
                return source;
            }
        }

        return null;
    }

    private void ClearIgnoredGravitySource()
    {
        if (ignoredGravitySource != null)
        {
            ignoredGravitySource.isGravityEnabled = true;
            ignoredGravitySource = null;
        }
        approachTimer = 0f;
    }

    private void DoMagnetizedHeadBob(float distanceThisFrame)
    {
        if (Mathf.Abs(distanceThisFrame) < 0.01f)
        {
            // @todo trae - ease this to 0 instead
            distanceTraveled = 0.0f;
        }

        float impactPhase = Mathf.PI - headBobImpactPhaseOffset;
        if (previousBobPhase < impactPhase && distanceTraveled >= impactPhase)
        {
            TriggerHeadBobDip();

            AkUnitySoundEngine.PostEvent("play_footstep_thud", gameObject);
        }
        previousBobPhase = distanceTraveled;

        // head bob
        float cosVal = Mathf.Cos(distanceTraveled - 1.0f);
        cameraArmBobOffset = 0.5f * headBobHeight * cosVal;

        ApplyCameraArmLocalPos();
    }

    private void TriggerLandingSound()
    {
        StartCoroutine(DoDelayedDoubleSound("play_footstep_soft"));
    }

    private void TriggerMagnetizeSound()
    {
        StartCoroutine(DoDelayedDoubleSound("play_footstep_thud"));
    }

    private IEnumerator DoDelayedDoubleSound(string eventName)
    {
        AkUnitySoundEngine.PostEvent(eventName, gameObject);
        yield return new WaitForSeconds(impactDoubleSoundDelay);
        AkUnitySoundEngine.PostEvent(eventName, gameObject);
    }

    // fires a footstep sound while walking on the ground in normal Gravity mode, no head bob involved
    private void DoGravityFootsteps(float distanceThisFrame)
    {
        if (Mathf.Abs(distanceThisFrame) < 0.01f)
        {
            gravityFootstepPhase = 0.0f;
            gravityFootstepPreviousPhase = 0.0f;
            return;
        }

        gravityFootstepPhase += distanceThisFrame * footstepSpeed;
        while (gravityFootstepPhase > 2.0f * Math.PI)
        {
            gravityFootstepPhase -= 2.0f * (float)Math.PI;
        }

        float impactPhase = Mathf.PI - footstepImpactPhaseOffset;
        if (gravityFootstepPreviousPhase < impactPhase && gravityFootstepPhase >= impactPhase)
        {
            AkUnitySoundEngine.PostEvent("play_footstep_soft", gameObject);
        }
        gravityFootstepPreviousPhase = gravityFootstepPhase;
    }

    private void TriggerHeadBobDip()
    {
        if (headBobDipCoroutine != null)
        {
            StopCoroutine(headBobDipCoroutine);
        }
        headBobDipCoroutine = StartCoroutine(DoHeadBobDip());
    }

    private IEnumerator DoHeadBobDip()
    {
        float elapsed = 0.0f;
        while (elapsed < headBobDipDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / headBobDipDuration);
            cameraArmDipOffset = -headBobDipDepth * Mathf.Sin(t * Mathf.PI);
            ApplyCameraArmLocalPos();
            yield return null;
        }

        cameraArmDipOffset = 0.0f;
        headBobDipCoroutine = null;
        ApplyCameraArmLocalPos();
    }

    private IEnumerator JumpThrust(Vector3 upDirection, float jumpForce, Vector3 thrustDirection, float thrustForce, float magnetizedJumpOxygenCostAmount)
    {
        if (_rigidbody != null && playerCamera != null)
        {
            StartJumpThrustSound();
            jumpThrustOxygenContribution = 1.0f;

            // wait a frame before charging the flat jump cost so the HUD's laggy oxygen bar
            // freezes at the pre-cost baseline first; otherwise the rising-edge snap reads the
            // already-depleted value and the flat cost never shows as a visible drop
            yield return null;
            oxygenSystem?.DepleteOxygen(magnetizedJumpOxygenCostAmount);

            // up (hang) and out (forward thrust) start simultaneously at release
            _rigidbody.AddForce(thrustDirection * thrustForce, ForceMode.Impulse);
            AkUnitySoundEngine.PostEvent("play_thrust_impulse", gameObject);

            float elapsed = 0f;
            while (elapsed < jumpThrustPhaseOneDuration)
            {
                float ratio = (float)Math.Clamp(elapsed / jumpThrustPhaseOneDuration, 0.0, 1.0);

                _rigidbody.AddForce(upDirection * jumpForce * (1.0f - ratio), ForceMode.Force);
                _rigidbody.AddForce(-upDirection * jumpForce * ratio, ForceMode.Force);

                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
            }

            StopJumpThrustSound();

            float impulseElapsed = 0f;
            while (impulseElapsed < jumpThrustImpulseDuration)
            {
                yield return new WaitForFixedUpdate();
                impulseElapsed += Time.fixedDeltaTime;
            }

            jumpThrustOxygenContribution = 0.0f;
        }

        jumpThrustCoroutine = null;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (ignoredGravitySource != null && Time.time > ignoredSourceSetTime + ignoredSourceCollisionGrace)
        {
            var source = collision.collider.GetComponentInParent<GravitySourceComponent>();
            if (source == ignoredGravitySource)
            {
                ClearIgnoredGravitySource();
            }
        }

        if (isGrounded) { return; }
        if (MovementMode != ControllerMovementMode.Gravity) { return; }
        if (collision.rigidbody == null || collision.rigidbody.isKinematic) { return; }
        if (_rigidbody == null) { return; }

        _rigidbody.linearVelocity = Vector3.Lerp(_rigidbody.linearVelocity, _preCollisionVelocity, airCollisionDampening);
    }

    private void OnDestroy()
    {
        // deliberately unparented (see where it's created in Start()) so it doesn't get destroyed
        // automatically along with the player hierarchy
        if (cameraFollowTransform != null)
        {
            Destroy(cameraFollowTransform.gameObject);
        }

        if (jumpAction != null)
        {
            jumpAction.performed -= OnMagnetizedJump;
        }
        if (jumpThrustCoroutine != null)
        {
            StopCoroutine(jumpThrustCoroutine);
            jumpThrustCoroutine = null;
            StopJumpThrustSound();
            jumpThrustOxygenContribution = 0.0f;
        }
        if (interactAction != null)
        {
            interactAction.performed -= OnInteractPerformed;
        }
        if (gravityController != null)
        {
            gravityController.ActiveSourceChanged -= OnActiveGravitySourceChanged;
        }
    }
}