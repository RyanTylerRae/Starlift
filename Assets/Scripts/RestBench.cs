#nullable enable

using UnityEngine;

/// <summary>
/// A place to sit and look at the view. Call Sit (e.g. from an InteractUseable's InteractEvent): the player's
/// controls lock, the camera eases to the shot transform and holds it with a slow sway, and the cinematic bars
/// come in, which fades the HUD. The player stays as long as they like; moving, jumping or pressing use gets
/// them up again, and the controls come back once the camera is back in first person.
/// Frame the view by placing the shot transform - its forward is where the camera looks.
/// </summary>
public class RestBench : MonoBehaviour
{
    private enum BenchState
    {
        Empty,
        Seated,
        GettingUp
    }

    public Transform? shot;
    public float blendSeconds = 2.0f;

    [Header("Sway")]
    // how far the held shot slowly turns either way
    public float swayDegrees = 1.5f;
    // one full sway left and right
    public float swaySeconds = 24.0f;

    [Header("Getting Up")]
    // input is ignored this long after sitting down, so the press that sat the player down doesn't also stand them up
    public float ignoreInputSeconds = 1.0f;

    private BenchState state = BenchState.Empty;
    private FirstPersonController? playerController;
    private Entity? playerEntity;
    private InteractUseable? useable;
    private Transform? swayPivot;
    private float seatedTime = 0.0f;

    public bool IsSeated { get { return state == BenchState.Seated; } }

    private void Start()
    {
        useable = GetComponent<InteractUseable>();

        if (shot != null)
        {
            swayPivot = new GameObject("Sway").transform;
            swayPivot.SetParent(shot, false);
        }
    }

    private void OnDisable()
    {
        if (state != BenchState.Empty)
        {
            Release(0.0f);
            RestoreControls();
        }
    }

    public void Sit()
    {
        if (state != BenchState.Empty || swayPivot == null)
        {
            return;
        }

        playerController = StarliftStatics.FindFirstPersonController();
        if (playerController == null)
        {
            return;
        }

        playerController.TryGetComponent(out playerEntity);
        if (playerController.TryGetComponent(out Rigidbody body))
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        SetControlsEnabled(false);
        swayPivot.localRotation = Quaternion.identity;
        playerController.SetCameraOverride(swayPivot, blendSeconds);
        CinematicBars.Instance?.Show(this);

        if (useable != null)
        {
            useable.canUse = false;
        }

        seatedTime = 0.0f;
        state = BenchState.Seated;
    }

    public void StandUp()
    {
        if (state != BenchState.Seated)
        {
            return;
        }

        Release(blendSeconds);
        state = BenchState.GettingUp;
    }

    private void Update()
    {
        if (state == BenchState.Seated)
        {
            UpdateSeated();
        }
        else if (state == BenchState.GettingUp)
        {
            // controls wait for the camera, so the press that stood the player up can't also jump them away
            if (playerController == null || !playerController.IsCameraOverridden)
            {
                RestoreControls();
            }
        }
    }

    private void UpdateSeated()
    {
        if (playerController == null)
        {
            state = BenchState.Empty;
            return;
        }

        if (playerEntity != null && !playerEntity.IsAlive)
        {
            Release(0.0f);
            RestoreControls();
            return;
        }

        seatedTime += Time.deltaTime;

        if (swayPivot != null && swaySeconds > 0.0f)
        {
            float phase = seatedTime / swaySeconds * Mathf.PI * 2.0f;
            swayPivot.localRotation = Quaternion.Euler(Mathf.Sin(phase * 0.5f) * swayDegrees * 0.3f, Mathf.Sin(phase) * swayDegrees, 0.0f);
        }

        if (seatedTime >= ignoreInputSeconds && (playerController.IsAnyMovementInputHeld() || playerController.WasInteractPressedThisFrame()))
        {
            StandUp();
        }
    }

    private void Release(float cameraBlendSeconds)
    {
        playerController?.SetCameraOverride(null, cameraBlendSeconds);
        CinematicBars.Instance?.Hide(this);
    }

    private void RestoreControls()
    {
        SetControlsEnabled(true);

        if (useable != null)
        {
            useable.canUse = true;
        }

        playerController = null;
        playerEntity = null;
        state = BenchState.Empty;
    }

    private void SetControlsEnabled(bool enabled)
    {
        if (playerController == null)
        {
            return;
        }

        playerController.SetMoveEnabled(enabled);
        playerController.SetJumpEnabled(enabled);
        playerController.SetThrustEnabled(enabled);
        playerController.SetStabilizeEnabled(enabled);
        playerController.SetLookEnabled(enabled);
        playerController.SetZoomEnabled(enabled);
    }
}
