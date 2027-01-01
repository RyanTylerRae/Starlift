#nullable enable

using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// One shot of a StoryFrameSequence: a small 3D set with posed figures, which the sequence's camera moves through
/// from cameraStart to cameraEnd. Nothing in the shot moves on its own apart from simple effects (particles,
/// LightPulse). Everything in the shot goes under this object, which is only active while
/// the shot is on screen, so its particles start when it appears.
/// </summary>
public class StoryFrame : MonoBehaviour
{
    public float duration = 7f;

    [Header("Camera")]
    public Transform? cameraStart;
    public Transform? cameraEnd;
    public float fieldOfView = 40f;
    // off gives a constant drift that's already moving when the shot appears and still moving when it ends
    public bool easeCameraMove = false;

    [Header("Fade (0 is a hard cut)")]
    public float fadeInDuration = 1f;
    public float fadeOutDuration = 1f;

    [Header("Sway")]
    // degrees and seconds per cycle, for a shot that feels carried by hand
    public Vector3 swayAngles = Vector3.zero;
    public float swayPeriod = 1.5f;

    [Header("Shake when the shot appears")]
    public float shakeDuration = 0f;
    public Vector3 shakeAngles = new Vector3(1.5f, 1.5f, 1.5f);
    public float shakeUpdateInterval = 0.04f;

    [Header("Atmosphere")]
    // replaces the level's ambient light and fog while the shot is on screen
    public bool overrideAtmosphere = false;
    public Color ambientLight = new Color(0.05f, 0.07f, 0.1f);
    public Color fogColor = new Color(0.08f, 0.14f, 0.2f);
    public float fogDensity = 0.02f;

    public UnityEvent onShown = new();

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (cameraStart == null || cameraEnd == null)
        {
            return;
        }

        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(cameraStart.position, cameraEnd.position);
        Gizmos.DrawRay(cameraStart.position, cameraStart.forward * 2f);
        Gizmos.DrawRay(cameraEnd.position, cameraEnd.forward * 2f);
    }
#endif
}
