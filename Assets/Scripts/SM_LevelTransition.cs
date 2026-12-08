#nullable enable

using UnityEngine;

/// <summary>
/// The walk from one level into the next. Started by a TriggerVolume at the tunnel mouth: the tunnel door
/// opens, the transfer airlock's beacons start spinning, and the next level starts loading in the background
/// while the player walks the tunnel. Stepping into the transfer airlock closes the door behind them and
/// starts the cycle while the next level finishes loading. The exit door opens as soon as the level is fully
/// loaded - so the player never sees it pop in - with cinematic bars only if they actually have to wait.
/// The next level's LevelEntry takes over from there and unloads this level once its own door has closed
/// behind the player.
/// </summary>
public class SM_LevelTransition : StateMachineComponent
{
    private const string IdleState = "Idle";
    private const string TunnelState = "Tunnel";
    private const string CyclingState = "Cycling";
    private const string OpenState = "Open";

    // scene name of the level past the exit door
    public string nextLevel = "";

    [Header("Tunnel")]
    // opens when the transition starts, letting the player into the tunnel
    public GameObject? tunnelDoor;

    [Header("Transfer Airlock")]
    // once the player is inside, the door behind them closes and the cycle starts
    public Collider? airlockZone;
    // starts open (inactive) and closes behind the player
    public GameObject? airlockEntryDoor;
    // opens as soon as the next level is loaded - there's no forced wait
    public GameObject? airlockExitDoor;
    // bars come in only if the player is still waiting on the load after this long, so a level that
    // finished loading during the tunnel doesn't flash them
    public bool showCinematicBars = true;
    public float showBarsAfterSeconds = 0.5f;

    [Header("Beacons")]
    public RotatingBeacon[] beacons = System.Array.Empty<RotatingBeacon>();
    // they start when the tunnel opens and keep spinning this long after the player enters the airlock,
    // whether or not the exit door has opened yet
    public float beaconSecondsAfterAirlock = 10.0f;

    private Rigidbody? playerRigidbody;
    private float airlockTimer = 0.0f;
    private bool areBeaconsOn = false;
    private bool areBarsShowing = false;

    protected override void Update()
    {
        base.Update();

        string state = stateMachine.GetCurrentState();
        if (state != CyclingState && state != OpenState)
        {
            return;
        }

        airlockTimer += Time.deltaTime;

        if (state == CyclingState && showCinematicBars && !areBarsShowing && airlockTimer >= showBarsAfterSeconds)
        {
            areBarsShowing = true;
            CinematicBars.Instance?.Show(this);
        }

        if (areBeaconsOn && airlockTimer >= beaconSecondsAfterAirlock)
        {
            SetBeaconsOn(false);
        }
    }

    private void OnDestroy()
    {
        CinematicBars.Instance?.Hide(this);
    }

    protected override void BuildStateMachine()
    {
        stateMachine.RegisterState(IdleState, isStartingState: true);
        stateMachine.RegisterState(TunnelState);
        stateMachine.RegisterState(CyclingState);
        stateMachine.RegisterState(OpenState);

        stateMachine.AddDefaultEdge(IdleState, TunnelState);
        stateMachine.AddEdge(TunnelState, CyclingState, () => IsPlayerInside(airlockZone));
        stateMachine.AddEdge(CyclingState, OpenState, IsNextLevelLoaded);

        stateMachine.GetState(TunnelState).OnEnterState += () =>
        {
            if (tunnelDoor != null)
            {
                tunnelDoor.SetActive(false);
            }

            // already spinning when the tunnel opens, so they draw the player down it to the airlock
            SetBeaconsOn(true);

            if (LevelStreamer.Instance == null)
            {
                Debug.LogWarning("SM_LevelTransition: no LevelStreamer - play from ChX_Base (or any level with a PlayerSpawn) to stream levels", this);
                return;
            }

            LevelStreamer.Instance.Preload(nextLevel);
        };

        stateMachine.GetState(CyclingState).OnEnterState += () =>
        {
            airlockTimer = 0.0f;

            if (airlockEntryDoor != null)
            {
                airlockEntryDoor.SetActive(true);
            }

            // the player is sealed in, so let the level wake up now - any hitch happens out of sight
            LevelStreamer.Instance?.Activate(nextLevel);
        };

        stateMachine.GetState(OpenState).OnEnterState += () =>
        {
            areBarsShowing = false;
            CinematicBars.Instance?.Hide(this);

            if (airlockExitDoor != null)
            {
                airlockExitDoor.SetActive(false);
            }
        };
    }

    // without a streamer (Ch0 opened without ChX_Base) there's nothing to wait for
    private bool IsNextLevelLoaded()
    {
        return LevelStreamer.Instance == null || LevelStreamer.Instance.IsLoaded(nextLevel);
    }

    private void SetBeaconsOn(bool on)
    {
        areBeaconsOn = on;

        foreach (RotatingBeacon beacon in beacons)
        {
            if (beacon != null)
            {
                beacon.SetOn(on);
            }
        }
    }

    // works for rotated box colliders, unlike bounds.Contains - ClosestPoint returns the point itself when it's inside
    private bool IsPlayerInside(Collider? zone)
    {
        if (playerRigidbody == null)
        {
            GameObject? player = StarliftStatics.FindPlayer();
            if (player != null && player.TryGetComponent<Rigidbody>(out var body))
            {
                playerRigidbody = body;
            }
        }

        if (zone == null || playerRigidbody == null)
        {
            return false;
        }

        Vector3 playerPosition = playerRigidbody.position;
        return (zone.ClosestPoint(playerPosition) - playerPosition).sqrMagnitude < 0.0001f;
    }
}
