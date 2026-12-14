#nullable enable

using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Companion drone that follows the player on its own. Decides where the drone should be and what it should
/// look at each frame; DroneMotor does the flying. Created by PlayerDrone. Starts disabled and is enabled when
/// the drone is activated - while disabled its Rigidbody is kinematic so sequences can animate it freely.
/// Whenever any Scannable is scanned, the drone flies over to it, looks at it for a while, then returns. If it's
/// farther than scanLeashRadius from the player and they can't see it, it first teleports to just inside that
/// radius, out of view, and flies in from there.
/// </summary>
[RequireComponent(typeof(DroneMotor))]
public class DroneController : StateMachineComponent
{
    private const string IdleState = "Idle";
    private const string FollowState = "Follow";
    private const string RegroupState = "Regroup";
    private const string TeleportState = "Teleport";
    private const string ApproachTeleportState = "ApproachTeleport";
    private const string ApproachState = "Approach";
    private const string InspectState = "Inspect";

    // Follow hands back to the rubber band once the drone is this close to the edge of the comfort zone
    private const float handBackMargin = 1f;
    // extra gap kept between a teleport spot and any wall, on top of the drone's radius
    private const float teleportClearance = 0.05f;
    // a teleport spot has to be at least this fraction of the comfort radius away from the player
    private const float minTeleportDistanceFraction = 0.4f;
    // how far past the screen edge (in viewport units) still counts as on-screen, so the drone's body is hidden too
    private const float offScreenMargin = 0.1f;
    // the drone counts as at its standoff point within this distance, on top of the hover wander
    private const float approachArriveMargin = 0.5f;
    // how far out a leash teleport aims, as a fraction of scanLeashRadius - walls can pull it in closer
    private const float leashSpotMinFraction = 0.85f;
    private const float leashSpotMaxFraction = 0.95f;
    // with no leash teleport spot found after this long, the drone flies to the scan target from where it is
    private const float leashTeleportTimeout = 2f;

    [Header("Rubber Band")]
    // the drone can be anywhere within this distance of the player without being pulled back
    public float comfortRadius = 7f;
    // how hard the drone is pulled back per metre it's stretched past the comfort radius
    public float rubberBandStrength = 0.3f;
    // while the player is in gravity or on a surface, the comfort zone is centred this far above their eye
    // (along their up). In zero-G it's centred on the eye, since there's no meaningful up
    public float heightAbovePlayer = 1.5f;

    [Header("Personal Space")]
    // while idle, if the drone ends up closer than this to the player's eye it backs off
    public float tooCloseRadius = 2f;
    // how far from the player's eye it backs off to - keep it above tooCloseRadius plus the hover wander
    public float backOffRadius = 3.5f;

    [Header("Follow")]
    // past this distance the band lets go and the drone flies straight back toward the player
    public float followStartDistance = 16f;
    // while faster than this the drone faces where it's going, otherwise it faces what it's heading for
    public float faceTravelAboveSpeed = 2f;

    [Header("Hover")]
    // layered on top of every destination, in every state
    public float hoverWanderDistance = 0.7f;
    public float hoverWanderFrequency = 0.08f;

    [Header("Sight")]
    // radius swept when checking the drone can fly between two points - keep it a little under the collider radius
    public float pathCheckRadius = 0.2f;
    // line-of-sight has to be lost for this long before the drone counts the player as out of sight
    public float lostSightGraceTime = 0.75f;

    [Header("Regroup")]
    // the player's trail gets a new crumb after they've moved this far
    public float breadcrumbSpacing = 1.5f;
    public int maxBreadcrumbs = 40;
    // how often the drone re-picks which crumb to fly to
    public float breadcrumbRecheckInterval = 0.25f;
    // gives up on the trail and teleports after regrouping for this long
    public float regroupTimeout = 6f;

    [Header("Teleport")]
    // teleports instead of regrouping once the player is farther away than this
    public float teleportDistance = 30f;
    // spots tried per frame when looking for somewhere to teleport to
    public int teleportCandidateCount = 16;

    [Header("Scan Targets")]
    // how far from the edge of a scanned object the drone hovers while looking at it
    public float approachDistance = 2f;
    // seconds spent looking at a scanned object before returning to the player
    public float inspectDuration = 3f;
    // gives up on reaching a scanned object after this long
    public float approachTimeout = 12f;
    // farther than this from the player's eye when something is scanned, and out of their sight, the drone first
    // teleports to just inside this distance, out of view, then flies to the scanned object
    public float scanLeashRadius = 40f;

    private DroneMotor? motor;
    private DroneVoice? voice;
    private SphereCollider? droneCollider;
    private FirstPersonController? playerController;
    private int defaultLayerMask = 0;
    private float droneRadius = 0.5f;
    private RaycastHit[] castHits = new RaycastHit[16];
    private Collider[] overlapHits = new Collider[16];

    private Vector3 playerEye = Vector3.zero;
    private Vector3 playerUp = Vector3.up;
    private bool canSeePlayer = false;
    private float lostSightTimer = 0f;

    private Vector3 idleAnchor = Vector3.zero;
    // the destination a state asked for, before the hover wander is added
    private Vector3 baseDestination = Vector3.zero;
    private bool hasBaseDestination = false;
    private float wanderSeedX = 0f;
    private float wanderSeedY = 0f;
    private float wanderSeedZ = 0f;

    private List<Vector3> breadcrumbs = new();
    private Vector3 previousPlayerEye = Vector3.zero;
    private bool hasPreviousPlayerEye = false;

    private Vector3 regroupTarget = Vector3.zero;
    private bool hasRegroupTarget = false;
    private bool noCrumbReachable = false;
    private float regroupTimer = 0f;
    private float crumbRecheckTimer = 0f;

    private bool hasTeleported = false;
    private float leashTeleportTimer = 0f;

    private Transform? scanTarget;
    // the scan target's bounds centre in its own space, so the look point follows it if it moves
    private Vector3 scanTargetLocalCenter = Vector3.zero;
    private Vector3 scanStandoff = Vector3.zero;
    // the state a new scan target sends the drone to, or empty when there's nothing pending
    private string pendingScanRoute = "";
    private float approachTimer = 0f;
    private float inspectTimer = 0f;

    private bool spawnNearPlayer = false;

    public bool CanSeePlayer { get { return canSeePlayer; } }

    public Transform? ScanTarget { get { return scanTarget; } }

    // false while a new scan target is pending: the drone may still be inspecting the previous one
    public bool IsAtScanTarget { get { return pendingScanRoute == "" && stateMachine.GetCurrentState() == InspectState; } }

    // true from SetScanTarget until the drone finishes inspecting, gives up, or the target is cleared
    public bool IsBusyWithScanTarget
    {
        get
        {
            string state = stateMachine.GetCurrentState();
            return pendingScanRoute != "" || state == ApproachTeleportState || state == ApproachState || state == InspectState;
        }
    }

    // sends the drone to look at target. Decides here, before the drone moves, whether it has to teleport first
    public void SetScanTarget(Transform target)
    {
        scanTarget = target;
        scanTargetLocalCenter = target.InverseTransformPoint(GetBounds(target).center);
        scanStandoff = GetStandoffPoint(target);

        bool isOutsideLeash = Vector3.Distance(transform.position, playerEye) > scanLeashRadius;
        pendingScanRoute = isOutsideLeash && !IsSeenByPlayer() ? ApproachTeleportState : ApproachState;
    }

    public void ClearScanTarget()
    {
        scanTarget = null;
        pendingScanRoute = "";
    }

    // call before the drone's first frame: it starts somewhere off-screen near the player instead of where it
    // was created
    public void SpawnNearPlayer()
    {
        spawnNearPlayer = true;
    }

    private void OnEnable()
    {
        if (TryGetComponent<Rigidbody>(out var body))
        {
            body.isKinematic = false;
        }

        Scannable.AnyScanned += OnAnyScanned;
    }

    private void OnDisable()
    {
        if (TryGetComponent<Rigidbody>(out var body))
        {
            body.isKinematic = true;
        }

        Scannable.AnyScanned -= OnAnyScanned;
    }

    private void OnAnyScanned(Scannable scannable)
    {
        // scanning the drone itself is what activates it, not something for it to go and look at
        if (scannable.transform.IsChildOf(transform))
        {
            return;
        }

        SetScanTarget(scannable.transform);
    }

    protected override void Start()
    {
        motor = GetComponent<DroneMotor>();
        voice = GetComponent<DroneVoice>();
        defaultLayerMask = LayerMask.GetMask("Default");

        droneCollider = GetComponent<SphereCollider>();
        if (droneCollider != null)
        {
            Vector3 scale = transform.lossyScale;
            droneRadius = droneCollider.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        }

        wanderSeedX = Random.Range(0f, 100f);
        wanderSeedY = Random.Range(0f, 100f);
        wanderSeedZ = Random.Range(0f, 100f);

        base.Start();

        // before the state machine starts, so Idle anchors on the new spot rather than where the drone was created
        if (spawnNearPlayer && TryUpdatePlayerInfo())
        {
            TeleportNearPlayer();
        }

        // the drone always runs once it's enabled, whatever startAutomatically says in the inspector
        StartStateMachine();
    }

    protected override void Update()
    {
        if (!TryUpdatePlayerInfo())
        {
            return;
        }

        UpdateLineOfSight();
        RecordBreadcrumbs();

        base.Update();

        switch (stateMachine.GetCurrentState())
        {
            case IdleState:
            {
                UpdateIdle();
                break;
            }
            case FollowState:
            {
                UpdateFollow();
                break;
            }
            case RegroupState:
            {
                UpdateRegroup();
                break;
            }
            case TeleportState:
            {
                UpdateTeleport();
                break;
            }
            case ApproachTeleportState:
            {
                UpdateApproachTeleport();
                break;
            }
            case ApproachState:
            {
                UpdateApproach();
                break;
            }
            case InspectState:
            {
                UpdateInspect();
                break;
            }
        }
    }

    protected override void BuildStateMachine()
    {
        stateMachine.RegisterState(IdleState, isStartingState: true);
        stateMachine.RegisterState(FollowState);
        stateMachine.RegisterState(RegroupState);
        stateMachine.RegisterState(TeleportState);
        stateMachine.RegisterState(ApproachTeleportState);
        stateMachine.RegisterState(ApproachState);
        stateMachine.RegisterState(InspectState);

        // a new scan target wins over everything else, from every state - added first so it's checked first
        string[] allStates = { IdleState, FollowState, RegroupState, TeleportState, ApproachTeleportState, ApproachState, InspectState };
        foreach (string state in allStates)
        {
            stateMachine.AddEdge(state, ApproachTeleportState, () => pendingScanRoute == ApproachTeleportState);
            stateMachine.AddEdge(state, ApproachState, () => pendingScanRoute == ApproachState);
        }

        stateMachine.AddEdge(IdleState, RegroupState, () => !canSeePlayer);
        stateMachine.AddEdge(IdleState, FollowState, () =>
        {
            return Vector3.Distance(transform.position, playerEye) > followStartDistance;
        });

        stateMachine.AddEdge(FollowState, RegroupState, () => !canSeePlayer);
        stateMachine.AddEdge(FollowState, IdleState, () =>
        {
            return Vector3.Distance(transform.position, GetComfortCenter()) <= comfortRadius + handBackMargin;
        });

        stateMachine.AddEdge(RegroupState, IdleState, () => canSeePlayer);
        stateMachine.AddEdge(RegroupState, TeleportState, () =>
        {
            bool playerTooFar = Vector3.Distance(transform.position, playerEye) > teleportDistance;
            return noCrumbReachable || regroupTimer > regroupTimeout || playerTooFar;
        });

        stateMachine.AddEdge(TeleportState, IdleState, () => hasTeleported || canSeePlayer);

        stateMachine.AddEdge(ApproachTeleportState, IdleState, () => scanTarget == null);
        // the player can see the drone, so it can't vanish - fly there instead. Likewise if no spot turns up
        stateMachine.AddEdge(ApproachTeleportState, ApproachState, () =>
        {
            return hasTeleported || IsSeenByPlayer() || leashTeleportTimer > leashTeleportTimeout;
        });

        stateMachine.AddEdge(ApproachState, IdleState, () => scanTarget == null || approachTimer > approachTimeout);
        stateMachine.AddEdge(ApproachState, InspectState, () =>
        {
            return Vector3.Distance(transform.position, scanStandoff) <= hoverWanderDistance + approachArriveMargin;
        });

        // Follow takes the drone back to the player, and hands straight on to Idle if it's already close
        stateMachine.AddEdge(InspectState, FollowState, () => scanTarget == null || inspectTimer >= inspectDuration);

        stateMachine.GetState(IdleState).OnEnterState += () =>
        {
            // carry on toward wherever the drone was already heading, so entering Idle doesn't change its course
            if (hasBaseDestination)
            {
                idleAnchor = baseDestination;
            }
            else
            {
                idleAnchor = transform.position - GetWanderOffset();
            }
        };

        stateMachine.GetState(RegroupState).OnEnterState += () =>
        {
            regroupTimer = 0f;
            crumbRecheckTimer = 0f;
            hasRegroupTarget = false;
            noCrumbReachable = false;
        };

        stateMachine.GetState(TeleportState).OnEnterState += () =>
        {
            hasTeleported = false;
        };

        stateMachine.GetState(ApproachTeleportState).OnEnterState += () =>
        {
            pendingScanRoute = "";
            hasTeleported = false;
            leashTeleportTimer = 0f;
        };

        stateMachine.GetState(ApproachState).OnEnterState += () =>
        {
            pendingScanRoute = "";
            approachTimer = 0f;
        };

        stateMachine.GetState(InspectState).OnEnterState += () =>
        {
            inspectTimer = 0f;

            if (voice != null)
            {
                voice.PlayScanLine();
            }
        };
    }

    private void UpdateIdle()
    {
        if (motor == null)
        {
            return;
        }

        PullAnchorIntoComfortZone();
        PushAnchorOutOfPersonalSpace();
        SetDestination(idleAnchor);
        motor.SetLookTarget(playerEye, playerUp);
    }

    private void UpdateFollow()
    {
        SetDestination(GetComfortEdgePoint(GetComfortCenter(), transform.position));
        LookWhileTravelling(playerEye);
    }

    // flies the player's trail: always toward the newest crumb the drone has a clear path to. Every crumb can
    // reach the one before it and the newest can reach the player, so working forward along it leads back to them
    private void UpdateRegroup()
    {
        regroupTimer += Time.deltaTime;
        crumbRecheckTimer -= Time.deltaTime;

        if (crumbRecheckTimer <= 0f)
        {
            crumbRecheckTimer = breadcrumbRecheckInterval;
            hasRegroupTarget = TryFindNewestReachableCrumb(out regroupTarget);
            noCrumbReachable = !hasRegroupTarget;
        }

        if (!hasRegroupTarget)
        {
            return;
        }

        SetDestination(regroupTarget);
        LookWhileTravelling(regroupTarget);
    }

    private void UpdateTeleport()
    {
        // never vanish in front of the player - wait until they look away
        if (hasTeleported || IsSeenByPlayer())
        {
            return;
        }

        // no valid spot this frame - try again with fresh candidates next frame
        if (TryFindTeleportSpot(playerEye, out Vector3 spot))
        {
            TeleportTo(spot);
        }
    }

    private void UpdateApproachTeleport()
    {
        leashTeleportTimer += Time.deltaTime;

        if (hasTeleported || IsSeenByPlayer())
        {
            return;
        }

        // no valid spot this frame - try again with fresh candidates next frame
        if (TryFindLeashSpot(out Vector3 spot))
        {
            TeleportTo(spot);
        }
    }

    private void UpdateApproach()
    {
        approachTimer += Time.deltaTime;
        SetDestination(scanStandoff);
        LookWhileTravelling(GetScanTargetLookPoint());
    }

    private void UpdateInspect()
    {
        if (motor == null)
        {
            return;
        }

        inspectTimer += Time.deltaTime;
        SetDestination(scanStandoff);
        motor.SetLookTarget(GetScanTargetLookPoint(), playerUp);
    }

    private void TeleportNearPlayer()
    {
        if (!TryFindTeleportSpot(playerEye, out Vector3 spot))
        {
            spot = GetComfortCenter();
        }

        TeleportTo(spot);
    }

    private void TeleportTo(Vector3 spot)
    {
        motor?.Teleport(spot);
        SetDestination(spot);
        hasTeleported = true;
    }

    // slack anywhere inside the comfort zone; outside it the pull grows with the stretch, so the drone lags
    // behind a moving player and catches up harder the further it falls behind
    private void PullAnchorIntoComfortZone()
    {
        Vector3 center = GetComfortCenter();
        float stretch = Vector3.Distance(idleAnchor, center) - comfortRadius;
        if (stretch <= 0f)
        {
            return;
        }

        float pull = 1f - Mathf.Exp(-rubberBandStrength * stretch * Time.deltaTime);
        idleAnchor = Vector3.Lerp(idleAnchor, GetComfortEdgePoint(center, idleAnchor), pull);
    }

    // once the player is within tooCloseRadius of the drone, moves the anchor out to backOffRadius directly away
    // from them. The gap between the two radii keeps it from twitching back and forth at the boundary
    private void PushAnchorOutOfPersonalSpace()
    {
        Vector3 fromPlayer = transform.position - playerEye;
        if (fromPlayer.magnitude >= tooCloseRadius)
        {
            return;
        }

        Vector3 direction = fromPlayer;
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = idleAnchor - playerEye;
        }

        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = playerUp;
        }

        float clearance = Mathf.Max(0f, droneRadius - pathCheckRadius) + teleportClearance;
        idleAnchor = SweepUntilBlocked(playerEye, direction.normalized, backOffRadius, clearance);
    }

    private Vector3 GetComfortCenter()
    {
        if (IsPlayerInZeroG())
        {
            return playerEye;
        }

        // swept so a low ceiling pulls the centre down rather than putting it inside the ceiling
        return SweepUntilBlocked(playerEye, playerUp, heightAbovePlayer, 0f);
    }

    // the point on the edge of the comfort zone in the direction of fromPosition, pulled in short of walls
    private Vector3 GetComfortEdgePoint(Vector3 center, Vector3 fromPosition)
    {
        Vector3 fromCenter = fromPosition - center;
        if (fromCenter.sqrMagnitude < 0.0001f)
        {
            return center;
        }

        return SweepUntilBlocked(center, fromCenter.normalized, comfortRadius, 0f);
    }

    private bool IsPlayerInZeroG()
    {
        return playerController == null || playerController.MovementMode == FirstPersonController.ControllerMovementMode.ZeroG;
    }

    // a point approachDistance out from the target's bounds, on the player's side so they can watch
    private Vector3 GetStandoffPoint(Transform target)
    {
        Bounds bounds = GetBounds(target);
        Vector3 outward = playerEye - bounds.center;
        if (outward.sqrMagnitude < 0.0001f)
        {
            outward = transform.position - bounds.center;
        }

        if (outward.sqrMagnitude < 0.0001f)
        {
            outward = playerUp;
        }

        outward.Normalize();

        // start the sweep at the bounds' surface rather than the centre, so the target's own collider isn't in the
        // way. The box's own extent along outward, not its bounding sphere, which overshoots up to 1.7x for a cube
        Vector3 extents = bounds.extents;
        float surfaceDistance = Mathf.Abs(outward.x) * extents.x + Mathf.Abs(outward.y) * extents.y + Mathf.Abs(outward.z) * extents.z;
        Vector3 surface = bounds.center + outward * surfaceDistance;
        float clearance = Mathf.Max(0f, droneRadius - pathCheckRadius) + teleportClearance;
        return SweepUntilBlocked(surface, outward, approachDistance, clearance);
    }

    private Vector3 GetScanTargetLookPoint()
    {
        if (scanTarget == null)
        {
            return scanStandoff;
        }

        return scanTarget.TransformPoint(scanTargetLocalCenter);
    }

    private Bounds GetBounds(Transform target)
    {
        bool hasBounds = false;
        Bounds bounds = new Bounds(target.position, Vector3.zero);

        foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
        {
            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (hasBounds)
        {
            return bounds;
        }

        foreach (Collider collider in target.GetComponentsInChildren<Collider>())
        {
            if (!hasBounds)
            {
                bounds = collider.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(collider.bounds);
            }
        }

        return bounds;
    }

    // every state steers through here so the hover wander is always layered on top
    private void SetDestination(Vector3 destination)
    {
        baseDestination = destination;
        hasBaseDestination = true;
        motor?.SetDestination(destination + GetWanderOffset());
    }

    // faces where it's going while moving quickly, otherwise faces settledLookTarget
    private void LookWhileTravelling(Vector3 settledLookTarget)
    {
        if (motor == null)
        {
            return;
        }

        Vector3 velocity = motor.Velocity;
        if (velocity.magnitude > faceTravelAboveSpeed)
        {
            motor.SetLookTarget(transform.position + velocity, playerUp);
        }
        else
        {
            motor.SetLookTarget(settledLookTarget, playerUp);
        }
    }

    private Vector3 GetWanderOffset()
    {
        float time = Time.time * hoverWanderFrequency;
        float x = Mathf.PerlinNoise(time + wanderSeedX, 0f) * 2f - 1f;
        float y = Mathf.PerlinNoise(time + wanderSeedY, 0f) * 2f - 1f;
        float z = Mathf.PerlinNoise(time + wanderSeedZ, 0f) * 2f - 1f;
        return new Vector3(x, y, z) * hoverWanderDistance;
    }

    private bool TryUpdatePlayerInfo()
    {
        if (playerController == null)
        {
            playerController = StarliftStatics.FindFirstPersonController();
        }

        if (playerController == null)
        {
            return false;
        }

        Transform playerTransform = playerController.transform;
        playerUp = playerTransform.up;

        // the camera is created in the controller's Start, so it may not exist for the first frame
        if (playerController.playerCamera != null)
        {
            playerEye = playerController.playerCamera.transform.position;
        }
        else
        {
            playerEye = playerTransform.position;
        }

        return true;
    }

    // a thin ray, not the fat flight sweep - standing near a wall shouldn't make the player "invisible"
    private void UpdateLineOfSight()
    {
        if (HasLineOfSight(transform.position, playerEye))
        {
            lostSightTimer = 0f;
            canSeePlayer = true;
            return;
        }

        lostSightTimer += Time.deltaTime;
        if (lostSightTimer >= lostSightGraceTime)
        {
            canSeePlayer = false;
        }
    }

    // on screen and not hidden behind anything, from the player camera's point of view
    private bool IsSeenByPlayer()
    {
        Camera? playerCamera = playerController != null ? playerController.playerCamera : null;
        if (playerCamera == null || !IsOnScreen(playerCamera, transform.position))
        {
            return false;
        }

        return HasLineOfSight(playerCamera.transform.position, transform.position);
    }

    // a crumb is dropped every breadcrumbSpacing, and also at the last spot the player stood before moving out
    // of reach of the previous crumb. That keeps a clear path between every pair of neighbouring crumbs, and
    // between the newest crumb and the player, so the trail can always be flown crumb to crumb
    private void RecordBreadcrumbs()
    {
        if (breadcrumbs.Count == 0)
        {
            AddBreadcrumb(playerEye);
        }
        else
        {
            Vector3 lastCrumb = breadcrumbs[breadcrumbs.Count - 1];

            if (!HasClearPath(lastCrumb, playerEye))
            {
                bool previousIsNewSpot = hasPreviousPlayerEye && (previousPlayerEye - lastCrumb).sqrMagnitude > 0.0001f;
                if (previousIsNewSpot && HasClearPath(lastCrumb, previousPlayerEye))
                {
                    AddBreadcrumb(previousPlayerEye);
                }
                else
                {
                    // the player moved out of reach in a single frame (respawn, teleport) - the old trail no longer
                    // leads to them, so start a new one
                    breadcrumbs.Clear();
                    AddBreadcrumb(playerEye);
                }
            }
            else if (Vector3.Distance(lastCrumb, playerEye) >= breadcrumbSpacing)
            {
                AddBreadcrumb(playerEye);
            }
        }

        previousPlayerEye = playerEye;
        hasPreviousPlayerEye = true;
    }

    private void AddBreadcrumb(Vector3 position)
    {
        breadcrumbs.Add(position);
        while (breadcrumbs.Count > maxBreadcrumbs)
        {
            breadcrumbs.RemoveAt(0);
        }
    }

    private bool TryFindNewestReachableCrumb(out Vector3 crumb)
    {
        for (int i = breadcrumbs.Count - 1; i >= 0; i--)
        {
            if (HasClearPath(transform.position, breadcrumbs[i]))
            {
                crumb = breadcrumbs[i];
                return true;
            }
        }

        crumb = Vector3.zero;
        return false;
    }

    // a spot near the player that's off-screen, clear of geometry, and has a clear path to mustReach. Candidates
    // lean behind the player's view (and above them when there's an up); the first valid one wins
    private bool TryFindTeleportSpot(Vector3 mustReach, out Vector3 spot)
    {
        spot = Vector3.zero;

        Camera? playerCamera = playerController != null ? playerController.playerCamera : null;
        Vector3 viewForward = playerCamera != null ? playerCamera.transform.forward : transform.forward;
        Vector3 lean = -viewForward;
        if (!IsPlayerInZeroG())
        {
            lean += playerUp * 0.5f;
        }

        Vector3 comfortCenter = GetComfortCenter();
        float clearance = Mathf.Max(0f, droneRadius - pathCheckRadius) + teleportClearance;

        for (int i = 0; i < teleportCandidateCount; i++)
        {
            Vector3 direction = Random.onUnitSphere + lean;
            if (direction.sqrMagnitude < 0.0001f)
            {
                continue;
            }

            float distance = comfortRadius * Random.Range(0.6f, 1f);
            Vector3 candidate = SweepUntilBlocked(comfortCenter, direction.normalized, distance, clearance);

            if (Vector3.Distance(candidate, comfortCenter) < comfortRadius * minTeleportDistanceFraction)
            {
                continue;
            }

            if (IsOnScreen(playerCamera, candidate) || IsOverlappingSomething(candidate) || !HasClearPath(candidate, mustReach))
            {
                continue;
            }

            spot = candidate;
            return true;
        }

        return false;
    }

    // a spot just inside scanLeashRadius of the player (or as far as walls allow), off-screen, clear of geometry,
    // and not so close to the scan target that the drone would arrive without being seen to fly there. Prefers a
    // spot with a clear path to the scan target, then one with a clear path to the player
    private bool TryFindLeashSpot(out Vector3 spot)
    {
        spot = Vector3.zero;

        Camera? playerCamera = playerController != null ? playerController.playerCamera : null;
        float clearance = Mathf.Max(0f, droneRadius - pathCheckRadius) + teleportClearance;
        bool hasFallback = false;

        for (int i = 0; i < teleportCandidateCount; i++)
        {
            float distance = scanLeashRadius * Random.Range(leashSpotMinFraction, leashSpotMaxFraction);
            Vector3 candidate = SweepUntilBlocked(playerEye, Random.onUnitSphere, distance, clearance);

            if (Vector3.Distance(candidate, playerEye) < comfortRadius * minTeleportDistanceFraction)
            {
                continue;
            }

            if (Vector3.Distance(candidate, scanStandoff) < comfortRadius)
            {
                continue;
            }

            if (IsOnScreen(playerCamera, candidate) || IsOverlappingSomething(candidate))
            {
                continue;
            }

            if (HasClearPath(candidate, scanStandoff))
            {
                spot = candidate;
                return true;
            }

            if (!hasFallback && HasClearPath(candidate, playerEye))
            {
                spot = candidate;
                hasFallback = true;
            }
        }

        return hasFallback;
    }

    private bool IsOnScreen(Camera? playerCamera, Vector3 position)
    {
        if (playerCamera == null)
        {
            return false;
        }

        Vector3 viewport = playerCamera.WorldToViewportPoint(position);
        if (viewport.z <= 0f)
        {
            return false;
        }

        bool insideX = viewport.x > -offScreenMargin && viewport.x < 1f + offScreenMargin;
        bool insideY = viewport.y > -offScreenMargin && viewport.y < 1f + offScreenMargin;
        return insideX && insideY;
    }

    private bool IsOverlappingSomething(Vector3 position)
    {
        int hitCount = Physics.OverlapSphereNonAlloc(position, droneRadius, overlapHits, defaultLayerMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hitCount; i++)
        {
            if (!IsIgnoredCollider(overlapHits[i]))
            {
                return true;
            }
        }

        return false;
    }

    private bool HasLineOfSight(Vector3 from, Vector3 to)
    {
        Vector3 offset = to - from;
        float distance = offset.magnitude;
        if (distance < 0.001f)
        {
            return true;
        }

        int hitCount = Physics.RaycastNonAlloc(from, offset / distance, castHits, distance, defaultLayerMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hitCount; i++)
        {
            if (!IsIgnoredCollider(castHits[i].collider))
            {
                return false;
            }
        }

        return true;
    }

    // whether the drone could fly from one point to the other
    private bool HasClearPath(Vector3 from, Vector3 to)
    {
        Vector3 offset = to - from;
        float distance = offset.magnitude;
        if (distance < 0.001f)
        {
            return true;
        }

        Vector3 direction = offset / distance;
        int hitCount = Physics.SphereCastNonAlloc(from, pathCheckRadius, direction, castHits, distance, defaultLayerMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hitCount; i++)
        {
            if (IsBlockingHit(castHits[i], from, direction))
            {
                return false;
            }
        }

        return true;
    }

    // how far a pathCheckRadius sphere gets from origin along direction, up to maxDistance, before it comes within
    // clearance of something
    private Vector3 SweepUntilBlocked(Vector3 origin, Vector3 direction, float maxDistance, float clearance)
    {
        float travel = maxDistance;

        int hitCount = Physics.SphereCastNonAlloc(origin, pathCheckRadius, direction, castHits, maxDistance + clearance, defaultLayerMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hitCount; i++)
        {
            if (IsBlockingHit(castHits[i], origin, direction))
            {
                travel = Mathf.Min(travel, Mathf.Max(0f, castHits[i].distance - clearance));
            }
        }

        return origin + direction * travel;
    }

    // sweeps that start already touching something (the drone resting against a wall, a crumb close to one) report
    // it as a hit at distance 0. That only blocks the sweep if it's heading further into the thing it's touching
    private bool IsBlockingHit(RaycastHit hit, Vector3 origin, Vector3 direction)
    {
        if (IsIgnoredCollider(hit.collider))
        {
            return false;
        }

        if (hit.distance > 0f || droneCollider == null)
        {
            return true;
        }

        Transform other = hit.collider.transform;
        bool isOverlapping = Physics.ComputePenetration(droneCollider, origin, transform.rotation, hit.collider, other.position, other.rotation, out Vector3 separation, out float _);
        if (!isOverlapping)
        {
            return false;
        }

        return Vector3.Dot(separation, direction) < 0f;
    }

    // the player and the drone are on Default along with the level, so they have to be filtered out of every cast
    private bool IsIgnoredCollider(Collider collider)
    {
        if (collider.transform.IsChildOf(transform))
        {
            return true;
        }

        return playerController != null && collider.transform.IsChildOf(playerController.transform);
    }

    private void OnDrawGizmos()
    {
        if (!Application.isPlaying || playerController == null)
        {
            return;
        }

        Gizmos.color = canSeePlayer ? Color.green : Color.red;
        Gizmos.DrawLine(transform.position, playerEye);

        Gizmos.color = Color.magenta;
        for (int i = 0; i < breadcrumbs.Count; i++)
        {
            Gizmos.DrawSphere(breadcrumbs[i], 0.06f);
            if (i > 0)
            {
                Gizmos.DrawLine(breadcrumbs[i - 1], breadcrumbs[i]);
            }
        }

        string state = stateMachine.GetCurrentState();

        if (state == IdleState)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(GetComfortCenter(), comfortRadius);
            Gizmos.DrawSphere(idleAnchor, 0.08f);

            Gizmos.color = new Color(1f, 0.3f, 0.3f);
            Gizmos.DrawWireSphere(playerEye, tooCloseRadius);
            Gizmos.DrawWireSphere(playerEye, backOffRadius);
        }

        if (state == RegroupState && hasRegroupTarget)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(regroupTarget, 0.3f);
        }

        if (state == ApproachState || state == InspectState || state == ApproachTeleportState)
        {
            Gizmos.color = new Color(1f, 0.5f, 0f);
            Gizmos.DrawWireSphere(scanStandoff, 0.3f);
            Gizmos.DrawLine(scanStandoff, GetScanTargetLookPoint());
        }

        if (motor != null && motor.HasDestination)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(motor.Destination, 0.15f);
            Gizmos.DrawLine(transform.position, motor.Destination);
        }

#if UNITY_EDITOR
        Handles.Label(transform.position + Vector3.up * 0.5f, state);
#endif
    }
}
