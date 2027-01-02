#nullable enable

using System;
using UnityEngine;

/// <summary>
/// The game's opening: the illustrated story frames, then first person inside the cryopod while the infection is
/// detected, the father says goodbye and the glass freezes over. Years later the pod loses power and throws the
/// player out into the chamber in zero-g. Everything up to that point can be skipped by holding any button. They have to stop themselves first, then the movement controls come up on the HUD, and the rest once they've moved.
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
    private const string SkipState = "Skip";
    private const string ReleaseState = "Release";
    private const string StopLessonState = "StopLesson";
    private const string StoppedState = "Stopped";
    private const string MoveLessonState = "MoveLesson";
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
    // how long they drift before being told how to stop
    public float controlsDelay = 1.2f;
    // the pause between coming to a stop and being given the movement controls
    public float moveControlsDelay = 1f;
    // thrusting up to this speed shows they can move, and brings up the rest of the controls
    public float moveLessonSpeed = 1f;
    // the player is spun round toward this as they drift out, e.g. the way out of the chamber
    public Transform? releaseLookTarget;
    public float releaseTurnDuration = 1.2f;

    [Header("Skipping")]
    public float skipHoldDuration = 1f;
    // the black between skipping and the pod door being blown off
    public float skipBlackDuration = 0.6f;
    public float skipFadeInDuration = 0.5f;

    [Header("Status colors")]
    public Color warningColor = new Color(1f, 0.25f, 0.15f);
    public Color normalColor = new Color(0.7f, 0.9f, 1f);

    private FirstPersonController? playerController;
    private Rigidbody? playerRigidbody;
    private ScreenFader? screenFader;
    private ControlsHUD? controlsHud;
    private OxygenBarWidget? oxygenBarWidget;
    private HoldToSkip? holdToSkip;
    private HUDZoomFade[] hudFades = Array.Empty<HUDZoomFade>();

    private float stateTime = 0f;
    private bool hasShownStatus = false;
    private bool isFadingOut = false;
    private bool isFacingDoor = false;
    private bool hasMoved = false;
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
            case MoveLessonState:
                UpdateMoveLesson();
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
        stateMachine.RegisterState(SkipState);
        stateMachine.RegisterState(ReleaseState);
        stateMachine.RegisterState(StopLessonState);
        stateMachine.RegisterState(StoppedState);
        stateMachine.RegisterState(MoveLessonState);
        stateMachine.RegisterState(FreeState);

        stateMachine.AddEdge(InitState, StoryState, TryResolvePlayerReferences);
        stateMachine.AddEdge(StoryState, DiagnosisState, () => storyFrames == null || storyFrames.IsFinished);
        stateMachine.AddEdge(DiagnosisState, FatherState, () => stateTime >= diagnosisDuration);
        stateMachine.AddEdge(FatherState, FreezeState, () => currentLineIndex >= fatherLines.Length);
        stateMachine.AddEdge(FreezeState, AsleepState, () => stateTime >= freezeDuration);
        stateMachine.AddEdge(AsleepState, WakeState, () => stateTime >= asleepDuration);
        stateMachine.AddEdge(WakeState, ReleaseState, () => stateTime >= wakeDuration);
        stateMachine.AddEdge(StoryState, SkipState, IsSkipRequested);
        stateMachine.AddEdge(DiagnosisState, SkipState, IsSkipRequested);
        stateMachine.AddEdge(FatherState, SkipState, IsSkipRequested);
        stateMachine.AddEdge(FreezeState, SkipState, IsSkipRequested);
        stateMachine.AddEdge(AsleepState, SkipState, IsSkipRequested);
        stateMachine.AddEdge(WakeState, SkipState, IsSkipRequested);
        stateMachine.AddEdge(SkipState, ReleaseState, () => stateTime >= skipBlackDuration);
        stateMachine.AddEdge(ReleaseState, StopLessonState, () => stateTime >= controlsDelay);
        stateMachine.AddEdge(StopLessonState, StoppedState, () => playerController != null && playerController.IsStabilized);
        stateMachine.AddEdge(StoppedState, MoveLessonState, () => stateTime >= moveControlsDelay);
        stateMachine.AddEdge(MoveLessonState, FreeState, () => hasMoved && (controlsHud == null || !controlsHud.IsVisible));

        stateMachine.GetState(StoryState).OnEnterState += EnterStory;
        stateMachine.GetState(DiagnosisState).OnEnterState += EnterDiagnosis;
        stateMachine.GetState(FatherState).OnEnterState += EnterFather;
        stateMachine.GetState(FreezeState).OnEnterState += EnterFreeze;
        stateMachine.GetState(AsleepState).OnEnterState += EnterAsleep;
        stateMachine.GetState(WakeState).OnEnterState += EnterWake;
        stateMachine.GetState(SkipState).OnEnterState += EnterSkip;
        stateMachine.GetState(SkipState).OnExitState += ExitSkip;
        stateMachine.GetState(ReleaseState).OnEnterState += EnterRelease;
        stateMachine.GetState(StopLessonState).OnEnterState += EnterStopLesson;
        stateMachine.GetState(StoppedState).OnEnterState += EnterStopped;
        stateMachine.GetState(MoveLessonState).OnEnterState += EnterMoveLesson;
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

        holdToSkip = gameObject.AddComponent<HoldToSkip>();
        holdToSkip.holdDuration = skipHoldDuration;
        holdToSkip.StartListening();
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
            FaceDoor(faceDoorDuration);
        }
    }

    private void FaceDoor(float duration)
    {
        if (pod != null && playerController != null && playerController.cameraArm != null)
        {
            Vector3 eye = playerController.cameraArm.transform.position;
            playerController.TurnLookToward(eye + pod.ReleaseDirection * 10f, duration);
        }
    }

    private bool IsSkipRequested()
    {
        return holdToSkip != null && holdToSkip.IsComplete;
    }

    // leaves everything as it would be at the end of waking up, whichever part was skipped from
    private void EnterSkip()
    {
        stateTime = 0f;
        storyFrames?.Skip();
        screenFader?.SetOpacity(1f);
        SubtitleManager.Instance?.ClearSubtitle();
        pod?.ClearStatus();
        SetChamber(isBefore: false);
        SetPlayerCameraEnabled(true);
        playerController?.SetLookEnabled(true);
        FaceDoor(skipBlackDuration * 0.5f);
    }

    private void ExitSkip()
    {
        FadeTo(0f, skipFadeInDuration);
    }

    private void EnterRelease()
    {
        stateTime = 0f;
        holdToSkip?.StopListening();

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
    private void EnterStopLesson()
    {
        stateTime = 0f;
        SetHudHidden(false);
        playerController?.SetStabilizeEnabled(true);
        controlsHud?.Show(ControlsHUD.Page.Stop);
    }

    private void EnterStopped()
    {
        stateTime = 0f;
        controlsHud?.Hide();
    }

    private void EnterMoveLesson()
    {
        stateTime = 0f;
        hasMoved = false;
        SetControlsEnabled(true);
        controlsHud?.Show(ControlsHUD.Page.MoveAndLook);
    }

    // needs both the input and the speed, so being knocked by debris doesn't count
    private void UpdateMoveLesson()
    {
        if (playerController != null && playerRigidbody != null && playerController.IsAnyMovementInputHeld()
            && playerRigidbody.linearVelocity.magnitude >= moveLessonSpeed)
        {
            hasMoved = true;
        }
    }

    private void EnterFree()
    {
        stateTime = 0f;
        controlsHud?.Show(ControlsHUD.Page.UpDownAndRotate);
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
