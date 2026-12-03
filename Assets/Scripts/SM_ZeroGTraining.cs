#nullable enable

using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Ch0 zero-g corridor and dome. Started by a TriggerVolume on the walkway that leads off into the corridor.
/// Walk off the walkway into zero-g → hold still in the decontamination scan field so the bulkhead opens →
/// enter the dome with suit oxygen forced low → scan the relays so the drone powers them (lamps on the exit door
/// count up) → the exit door opens.
/// Tutorial text isn't handled here: each prompt is static world text with a ProximityText, fading in as the player nears it.
/// </summary>
public class SM_ZeroGTraining : StateMachineComponent
{
    private const string InitState = "Init";
    private const string WalkwayState = "Walkway";
    private const string CorridorState = "Corridor";
    private const string DeconCompleteState = "DeconComplete";
    private const string DomeState = "Dome";
    private const string CompleteState = "Complete";

    [Header("Decontamination")]
    // the player has to stay inside this, slower than holdStillSpeed, for holdStillSeconds
    public Collider? scanField;
    // tinted from idle to done as the hold-still scan progresses
    public Renderer? scanFieldRenderer;
    public Color scanFieldIdleColor = new Color(1f, 0.55f, 0.1f, 0.25f);
    public Color scanFieldDoneColor = new Color(0.2f, 1f, 0.35f, 0.25f);
    public string scanFieldColorProperty = "_BaseColor";
    public float holdStillSpeed = 0.5f;
    public float holdStillSeconds = 2f;
    // deactivated when the decontamination scan completes
    public GameObject? bulkheadDoor;

    [Header("Dome")]
    // entering this zone (inside the dome) drops the suit's oxygen and makes the relays scannable
    public Collider? domeEntryZone;
    [Range(0f, 1f)]
    public float lowOxygenFraction = 0.2f;
    // their Scannables are disabled until the player is in the dome, so the scan markers don't show through walls
    public DroneActivatable[] relays = System.Array.Empty<DroneActivatable>();
    public IndicatorLamps? exitDoorLamps;
    // deactivated once every relay is powered
    public GameObject? exitDoor;

    public UnityEvent onComplete = new();

    private FirstPersonController? playerController = null;
    private Rigidbody? playerRigidbody = null;
    private Modifiers? playerModifiers = null;
    private OxygenBarWidget? oxygenBarWidget = null;
    private float holdStillTimer = 0f;
    private MaterialPropertyBlock? scanFieldBlock = null;

    protected override void Start()
    {
        SetRelayScannablesEnabled(false);
        SetScanFieldProgress(0f);
        base.Start();
    }

    protected override void Update()
    {
        base.Update();

        string state = stateMachine.GetCurrentState();

        if (state == CorridorState)
        {
            UpdateHoldStill();
        }
        else if (state == DomeState && exitDoorLamps != null)
        {
            exitDoorLamps.SetLitCount(CountActivatedRelays());
        }
    }

    protected override void BuildStateMachine()
    {
        stateMachine.RegisterState(InitState, isStartingState: true);
        stateMachine.RegisterState(WalkwayState);
        stateMachine.RegisterState(CorridorState);
        stateMachine.RegisterState(DeconCompleteState);
        stateMachine.RegisterState(DomeState);
        stateMachine.RegisterState(CompleteState);

        stateMachine.AddEdge(InitState, WalkwayState, () =>
        {
            if (playerController == null || playerRigidbody == null || playerModifiers == null)
            {
                TryResolvePlayerReferences();
            }

            return playerController != null && playerRigidbody != null && playerModifiers != null;
        });

        // walking off the end of the walkway leaves its gravity zone
        stateMachine.AddEdge(WalkwayState, CorridorState, () => playerController != null && playerController.MovementMode == FirstPersonController.ControllerMovementMode.ZeroG);

        stateMachine.AddEdge(CorridorState, DeconCompleteState, () => holdStillTimer >= holdStillSeconds);

        stateMachine.AddEdge(DeconCompleteState, DomeState, () => IsPlayerInside(domeEntryZone));

        stateMachine.AddEdge(DomeState, CompleteState, () => CountActivatedRelays() >= relays.Length);

        // thrusting burns oxygen, so the tank needs to be visible from here on
        stateMachine.GetState(CorridorState).OnEnterState += () =>
        {
            oxygenBarWidget?.SetOxygenHudEnabled(true);
            holdStillTimer = 0f;
        };

        stateMachine.GetState(DeconCompleteState).OnEnterState += () =>
        {
            SetScanFieldProgress(1f);

            if (bulkheadDoor != null)
            {
                bulkheadDoor.SetActive(false);
            }
        };

        // forcing the tank low is a placeholder for the TBD oxygen mechanic, so there's a reason to refill
        stateMachine.GetState(DomeState).OnEnterState += () =>
        {
            if (playerModifiers != null)
            {
                float lowOxygen = playerModifiers.GetMax(ModifierType.Oxygen) * lowOxygenFraction;
                playerModifiers.Set(ModifierType.Oxygen, Mathf.Min(playerModifiers.Get(ModifierType.Oxygen), lowOxygen));
            }

            SetRelayScannablesEnabled(true);
            exitDoorLamps?.SetLitCount(CountActivatedRelays());
        };

        stateMachine.GetState(CompleteState).OnEnterState += () =>
        {
            exitDoorLamps?.SetLitCount(relays.Length);

            if (exitDoor != null)
            {
                exitDoor.SetActive(false);
            }

            onComplete.Invoke();
        };
    }

    private void TryResolvePlayerReferences()
    {
        playerController = StarliftStatics.FindFirstPersonController();
        oxygenBarWidget = FindAnyObjectByType<OxygenBarWidget>();

        GameObject? player = StarliftStatics.FindPlayer();
        if (player == null)
        {
            return;
        }

        if (player.TryGetComponent<Rigidbody>(out var body))
        {
            playerRigidbody = body;
        }

        if (player.TryGetComponent<Modifiers>(out var modifiers))
        {
            playerModifiers = modifiers;
        }
    }

    private void UpdateHoldStill()
    {
        bool isHoldingStill = IsPlayerInside(scanField) && GetPlayerSpeed() < holdStillSpeed;

        if (isHoldingStill)
        {
            holdStillTimer += Time.deltaTime;
        }
        else
        {
            holdStillTimer = 0f;
        }

        SetScanFieldProgress(holdStillSeconds > 0f ? holdStillTimer / holdStillSeconds : 1f);
    }

    private float GetPlayerSpeed()
    {
        return playerRigidbody != null ? playerRigidbody.linearVelocity.magnitude : 0f;
    }

    // works for rotated box colliders, unlike bounds.Contains - ClosestPoint returns the point itself when it's inside
    private bool IsPlayerInside(Collider? zone)
    {
        if (zone == null || playerRigidbody == null)
        {
            return false;
        }

        Vector3 playerPosition = playerRigidbody.position;
        return (zone.ClosestPoint(playerPosition) - playerPosition).sqrMagnitude < 0.0001f;
    }

    private int CountActivatedRelays()
    {
        int count = 0;
        foreach (DroneActivatable relay in relays)
        {
            if (relay != null && relay.IsActivated)
            {
                count++;
            }
        }

        return count;
    }

    private void SetRelayScannablesEnabled(bool enabled)
    {
        foreach (DroneActivatable relay in relays)
        {
            if (relay != null && relay.TryGetComponent<Scannable>(out var scannable))
            {
                scannable.enabled = enabled;
            }
        }
    }

    private void SetScanFieldProgress(float progress)
    {
        if (scanFieldRenderer == null)
        {
            return;
        }

        if (scanFieldBlock == null)
        {
            scanFieldBlock = new MaterialPropertyBlock();
        }

        scanFieldRenderer.GetPropertyBlock(scanFieldBlock);
        scanFieldBlock.SetColor(scanFieldColorProperty, Color.Lerp(scanFieldIdleColor, scanFieldDoneColor, Mathf.Clamp01(progress)));
        scanFieldRenderer.SetPropertyBlock(scanFieldBlock);
    }
}
