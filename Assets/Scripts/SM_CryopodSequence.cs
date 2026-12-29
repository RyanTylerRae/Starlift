#nullable enable

using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;

public class SM_CryopodSequence : StateMachineComponent
{
    public DirectedSequence? introSequence;
    public DirectedSequence? wakeSequence;
    public TextFader? zoomPrompt;
    public float fadeInDuration = 4f;
    public bool restrictLook = true;
    public float lookConeYawHalfAngle = 45f;
    public float lookConePitchHalfAngle = 30f;

    // zooming in wakes the drone and plays droneSequence, before everything unlocks
    public DirectedSequence? droneSequence;

    // fires once droneSequence has finished
    public UnityEvent onDroneSequenceFinished = new();

    private FirstPersonController? playerController = null;
    private ScreenFader? screenFader = null;
    // the main HUD and the world-element HUD each have their own fade
    private HUDZoomFade[] hudFades = System.Array.Empty<HUDZoomFade>();
    // hidden separately from the main HUD - it stays hidden for the whole sequence, including after Complete
    private OxygenBarWidget? oxygenBarWidget = null;
    private Task? fadeTask = null;

    private void TryResolvePlayerReferences()
    {
        playerController = StarliftStatics.FindFirstPersonController();
        hudFades = FindObjectsByType<HUDZoomFade>(FindObjectsSortMode.None);
        oxygenBarWidget = FindFirstObjectByType<OxygenBarWidget>();

        GameObject? player = StarliftStatics.FindPlayer();
        if (player != null && player.TryGetComponent<ScreenFader>(out var fader))
        {
            screenFader = fader;
        }
    }

    // the drone belongs to the player, so it's looked up when needed rather than referenced from the level
    private void ActivateDrone()
    {
        DroneController? drone = StarliftStatics.FindDrone();
        if (drone != null)
        {
            drone.enabled = true;
        }
    }

    private void SetAllControlsEnabled(bool enabled)
    {
        if (playerController == null)
        {
            return;
        }

        playerController.SetLookEnabled(enabled);
        playerController.SetZoomEnabled(enabled);
        playerController.SetMoveEnabled(enabled);
        playerController.SetJumpEnabled(enabled);
        playerController.SetStabilizeEnabled(enabled);
        playerController.SetThrustEnabled(enabled);
    }

    private void SetHudHidden(bool hidden)
    {
        foreach (HUDZoomFade hudFade in hudFades)
        {
            if (hudFade != null)
            {
                hudFade.SetHudHidden(hidden);
            }
        }
    }

    private bool IsSequenceFinished(DirectedSequence? sequence)
    {
        return sequence == null || sequence.IsFinished;
    }

    protected override void BuildStateMachine()
    {
        stateMachine.RegisterState("Init", isStartingState: true);
        stateMachine.RegisterState("Intro");
        stateMachine.RegisterState("Wake");
        stateMachine.RegisterState("ZoomPrompt");
        stateMachine.RegisterState("DroneSequence");
        stateMachine.RegisterState("Complete");

        stateMachine.AddEdge("Init", "Intro", () =>
        {
            if (playerController == null || screenFader == null)
            {
                TryResolvePlayerReferences();
            }

            return playerController != null && screenFader != null;
        });

        stateMachine.AddEdge("Intro", "Wake", () => IsSequenceFinished(introSequence));

        stateMachine.AddEdge("Wake", "ZoomPrompt", () =>
        {
            bool fadeFinished = fadeTask == null || fadeTask.IsCompleted;
            return fadeFinished && IsSequenceFinished(wakeSequence);
        });

        stateMachine.AddEdge("ZoomPrompt", "DroneSequence", () => playerController != null && playerController.IsZoomHeld);

        stateMachine.AddEdge("DroneSequence", "Complete", () => IsSequenceFinished(droneSequence));

        stateMachine.GetState("Intro").OnEnterState += () =>
        {
            screenFader?.SetOpacity(1f);
            SetHudHidden(true);
            oxygenBarWidget?.SetOxygenHudEnabled(false);
            SetAllControlsEnabled(false);

            if (restrictLook)
            {
                playerController?.SetLookCone(lookConeYawHalfAngle, lookConePitchHalfAngle);
            }

            introSequence?.Play();
        };

        stateMachine.GetState("Wake").OnEnterState += () =>
        {
            playerController?.SetLookEnabled(true);
            fadeTask = screenFader?.FadeToOpacity(0f, fadeInDuration);
            wakeSequence?.Play();
        };

        stateMachine.GetState("ZoomPrompt").OnEnterState += () =>
        {
            zoomPrompt?.Show();
            playerController?.SetZoomEnabled(true);
        };

        stateMachine.GetState("DroneSequence").OnEnterState += () =>
        {
            zoomPrompt?.Hide();
            ActivateDrone();
            droneSequence?.Play();
        };

        // the oxygen HUD is deliberately not re-enabled here - a later sequence turns it back on
        stateMachine.GetState("Complete").OnEnterState += () =>
        {
            onDroneSequenceFinished.Invoke();
            playerController?.ClearLookCone();
            SetHudHidden(false);
            SetAllControlsEnabled(true);
        };
    }
}
