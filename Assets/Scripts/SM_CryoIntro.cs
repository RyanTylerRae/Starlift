#nullable enable

using System;
using UnityEngine;

/// <summary>
/// The game's opening: the illustrated story frames, then first person inside the cryopod while the infection is
/// detected, the father says goodbye and the glass freezes over. Years later the pod loses power and throws the
/// player out into the chamber in zero-g, where the controls come up on the HUD.
/// </summary>
public class SM_CryoIntro : StateMachineComponent
{
    [Serializable]
    public class SpokenLine
    {
        public string key = "";
        public float duration = 3f;
        public float pauseAfter = 0.6f;
    }

    private const string InitState = "Init";
    private const string StoryState = "Story";
    private const string DiagnosisState = "Diagnosis";
    private const string FatherState = "Father";
    private const string FreezeState = "Freeze";
    private const string AsleepState = "Asleep";
    private const string WakeState = "Wake";
    private const string ReleaseState = "Release";
    private const string FreeState = "Free";

    public StoryFrameSequence? storyFrames;
    public CryoPod? pod;

    [Header("Chamber")]
    // only there before the player is frozen: working lights, the father outside the glass
    public GameObject? chamberBefore;
    // only there once they wake: failing lights, drifting debris
    public GameObject? chamberAfter;

    [Header("In the pod")]
    public float lookConeYawHalfAngle = 28f;
    public float lookConePitchHalfAngle = 18f;
    public float podFadeInDuration = 1.5f;
    public float diagnosisDelay = 1.5f;
    public float diagnosisDuration = 5f;
    public SpokenLine[] fatherLines = Array.Empty<SpokenLine>();
    public float freezeDuration = 6f;
    // the last part of the freeze, when the view goes black
    public float freezeFadeOutDuration = 2.5f;

    [Header("Waking up")]
    public float asleepDuration = 3.5f;
    public float wakeFadeInDuration = 2.5f;
    public float wakeDuration = 6.5f;
    // how long before the door goes the status changes to the release warning
    public float releaseWarningDuration = 2f;
    // the view is brought round to the door just before it goes, so the player sees it and isn't thrown out sideways
    public float faceDoorDuration = 0.5f;

    [Header("Release")]
    public float releaseSpeed = 3.5f;
    public float releaseShakeDuration = 0.7f;
    public Vector3 releaseShakePosition = new Vector3(0.05f, 0.05f, 0.05f);
    public Vector3 releaseShakeRotation = new Vector3(1.5f, 1.5f, 2.5f);
    public float controlsDelay = 1.2f;
    // the player is spun round toward this as they drift out, e.g. the way out of the chamber
    public Transform? releaseLookTarget;
    public float releaseTurnDuration = 1.2f;

    [Header("Status colors")]
    public Color warningColor = new Color(1f, 0.25f, 0.15f);
    public Color normalColor = new Color(0.7f, 0.9f, 1f);

    private FirstPersonController? playerController;
    private Rigidbody? playerRigidbody;
    private ScreenFader? screenFader;
    private ControlsHUD? controlsHud;
    private OxygenBarWidget? oxygenBarWidget;
    private HUDZoomFade[] hudFades = Array.Empty<HUDZoomFade>();

    private float stateTime = 0f;
    private bool hasShownStatus = false;
    private bool isFadingOut = false;
    private bool isFacingDoor = false;
    private int currentLineIndex = -1;
    private float lineTime = 0f;

    protected override void Update()
    {
        stateTime += Time.deltaTime;

        switch (stateMachine.GetCurrentState())
        {
            case DiagnosisState:
                UpdateDiagnosis();
                break;
            case FatherState:
                UpdateFatherLines();
                break;
            case FreezeState:
                UpdateFreeze();
                break;
            case WakeState:
                UpdateWake();
                break;
        }

        base.Update();
    }

    protected override void BuildStateMachine()
    {
        stateMachine.RegisterState(InitState, isStartingState: true);
        stateMachine.RegisterState(StoryState);
        stateMachine.RegisterState(DiagnosisState);
        stateMachine.RegisterState(FatherState);
        stateMachine.RegisterState(FreezeState);
        stateMachine.RegisterState(AsleepState);
        stateMachine.RegisterState(WakeState);
        stateMachine.RegisterState(ReleaseState);
        stateMachine.RegisterState(FreeState);

        stateMachine.AddEdge(InitState, StoryState, TryResolvePlayerReferences);
        stateMachine.AddEdge(StoryState, DiagnosisState, () => storyFrames == null || storyFrames.IsFinished);
        stateMachine.AddEdge(DiagnosisState, FatherState, () => stateTime >= diagnosisDuration);
        stateMachine.AddEdge(FatherState, FreezeState, () => currentLineIndex >= fatherLines.Length);
        stateMachine.AddEdge(FreezeState, AsleepState, () => stateTime >= freezeDuration);
        stateMachine.AddEdge(AsleepState, WakeState, () => stateTime >= asleepDuration);
        stateMachine.AddEdge(WakeState, ReleaseState, () => stateTime >= wakeDuration);
        stateMachine.AddEdge(ReleaseState, FreeState, () => stateTime >= controlsDelay);

        stateMachine.GetState(StoryState).OnEnterState += EnterStory;
        stateMachine.GetState(DiagnosisState).OnEnterState += EnterDiagnosis;
        stateMachine.GetState(FatherState).OnEnterState += EnterFather;
        stateMachine.GetState(FreezeState).OnEnterState += EnterFreeze;
        stateMachine.GetState(AsleepState).OnEnterState += EnterAsleep;
        stateMachine.GetState(WakeState).OnEnterState += EnterWake;
        stateMachine.GetState(ReleaseState).OnEnterState += EnterRelease;
        stateMachine.GetState(FreeState).OnEnterState += EnterFree;
    }

    // the player is spawned at runtime and builds its camera in its own Start, so wait until both exist
    private bool TryResolvePlayerReferences()
    {
        playerController = StarliftStatics.FindFirstPersonController();
        if (playerController == null || playerController.playerCamera == null)
        {
            return false;
        }

        playerRigidbody = playerController.GetComponent<Rigidbody>();
        screenFader = playerController.GetComponent<ScreenFader>();
        controlsHud = FindAnyObjectByType<ControlsHUD>();
        oxygenBarWidget = FindAnyObjectByType<OxygenBarWidget>();
        hudFades = FindObjectsByType<HUDZoomFade>();
        return screenFader != null;
    }

    private void EnterStory()
    {
        stateTime = 0f;
        SetControlsEnabled(false);
        SetHudHidden(true);
        oxygenBarWidget?.SetOxygenHudEnabled(false);
        SetPlayerCameraEnabled(false);
        SetChamber(isBefore: true);

        if (playerRigidbody != null)
        {
            playerRigidbody.constraints |= RigidbodyConstraints.FreezePosition;
        }

        if (pod != null)
        {
            pod.SetShellSolid(false);
            pod.SetFrost(0f);
            pod.ClearStatus();
        }

        if (storyFrames != null && screenFader != null)
        {
            storyFrames.Play(screenFader);
        }
    }

    private void EnterDiagnosis()
    {
        stateTime = 0f;
        hasShownStatus = false;
        SetPlayerCameraEnabled(true);
        playerController?.SetLookEnabled(true);
        playerController?.SetLookCone(lookConeYawHalfAngle, lookConePitchHalfAngle);
        FadeTo(0f, podFadeInDuration);
    }

    private void UpdateDiagnosis()
    {
        if (!hasShownStatus && stateTime >= diagnosisDelay)
        {
            hasShownStatus = true;
            pod?.ShowStatus("ch0_pod_infection", warningColor, blink: true);
        }
    }

    private void EnterFather()
    {
        stateTime = 0f;
        currentLineIndex = -1;
        ShowNextLine();
    }

    private void UpdateFatherLines()
    {
        if (currentLineIndex >= fatherLines.Length)
        {
            return;
        }

        SpokenLine line = fatherLines[currentLineIndex];
        bool wasShowing = lineTime < line.duration;
        lineTime += Time.deltaTime;

        if (wasShowing && lineTime >= line.duration)
        {
            SubtitleManager.Instance?.ClearSubtitle();
        }

        if (lineTime >= line.duration + line.pauseAfter)
        {
            ShowNextLine();
        }
    }

    private void ShowNextLine()
    {
        lineTime = 0f;
        currentLineIndex++;
        if (currentLineIndex < fatherLines.Length)
        {
            SubtitleManager.Instance?.DisplaySubtitle(fatherLines[currentLineIndex].key);
        }
    }

    private void EnterFreeze()
    {
        stateTime = 0f;
        isFadingOut = false;
        pod?.ShowStatus("ch0_pod_stasis", normalColor, blink: false);
    }

    private void UpdateFreeze()
    {
        pod?.SetFrost(freezeDuration > 0f ? stateTime / freezeDuration : 1f);

        if (!isFadingOut && stateTime >= freezeDuration - freezeFadeOutDuration)
        {
            isFadingOut = true;
            FadeTo(1f, freezeFadeOutDuration);
        }
    }

    private void EnterAsleep()
    {
        stateTime = 0f;
        screenFader?.SetOpacity(1f);
        pod?.ClearStatus();
        SetChamber(isBefore: false);
    }

    private void EnterWake()
    {
        stateTime = 0f;
        hasShownStatus = false;
        isFacingDoor = false;
        pod?.ShowStatus("ch0_pod_power", warningColor, blink: true);
        FadeTo(0f, wakeFadeInDuration);
    }

    private void UpdateWake()
    {
        float thaw = wakeDuration > 0f ? Mathf.Clamp01(stateTime / wakeDuration) : 1f;
        pod?.SetFrost(Mathf.Lerp(0.9f, 0.3f, thaw));

        if (!hasShownStatus && stateTime >= wakeDuration - releaseWarningDuration)
        {
            hasShownStatus = true;
            pod?.ShowStatus("ch0_pod_release", warningColor, blink: true);
        }

        if (!isFacingDoor && stateTime >= wakeDuration - faceDoorDuration)
        {
            isFacingDoor = true;
            FaceDoor();
        }
    }

    private void FaceDoor()
    {
        if (pod != null && playerController != null && playerController.cameraArm != null)
        {
            Vector3 eye = playerController.cameraArm.transform.position;
            playerController.TurnLookToward(eye + pod.ReleaseDirection * 10f, faceDoorDuration);
        }
    }

    private void EnterRelease()
    {
        stateTime = 0f;

        if (pod != null)
        {
            pod.BlowDoor();
            pod.SetShellSolid(true);
        }

        if (playerRigidbody != null && pod != null)
        {
            playerRigidbody.constraints &= ~RigidbodyConstraints.FreezePosition;
            playerRigidbody.linearVelocity = pod.ReleaseDirection * releaseSpeed;
        }

        playerController?.ClearLookCone();

        if (releaseLookTarget != null)
        {
            playerController?.TurnLookToward(releaseLookTarget.position, releaseTurnDuration);
        }

        playerController?.TriggerCameraShake(releaseShakeDuration, releaseShakePosition, releaseShakeRotation, 0.04f);
    }

    // the oxygen bar stays hidden - oxygen hasn't been introduced yet
    private void EnterFree()
    {
        stateTime = 0f;
        SetHudHidden(false);
        SetControlsEnabled(true);
        controlsHud?.Show();
    }

    private void SetControlsEnabled(bool isEnabled)
    {
        if (playerController == null)
        {
            return;
        }

        playerController.SetLookEnabled(isEnabled);
        playerController.SetZoomEnabled(isEnabled);
        playerController.SetMoveEnabled(isEnabled);
        playerController.SetJumpEnabled(isEnabled);
        playerController.SetStabilizeEnabled(isEnabled);
        playerController.SetThrustEnabled(isEnabled);
    }

    private void SetHudHidden(bool isHidden)
    {
        foreach (HUDZoomFade hudFade in hudFades)
        {
            if (hudFade != null)
            {
                hudFade.SetHudHidden(isHidden);
            }
        }
    }

    private void SetPlayerCameraEnabled(bool isEnabled)
    {
        if (playerController != null && playerController.playerCamera != null)
        {
            playerController.playerCamera.enabled = isEnabled;
        }
    }

    private void SetChamber(bool isBefore)
    {
        if (chamberBefore != null)
        {
            chamberBefore.SetActive(isBefore);
        }

        if (chamberAfter != null)
        {
            chamberAfter.SetActive(!isBefore);
        }
    }

    private void FadeTo(float opacity, float duration)
    {
        _ = screenFader?.FadeToOpacity(opacity, duration);
    }
}
