#nullable enable

using TMPro;
using UnityEngine;

/// <summary>
/// World text that stays where it's placed and fades in as the player's camera gets near it: invisible beyond
/// hiddenDistance, fully visible within visibleDistance, eased in between. Once the camera is past the text
/// (on its front side, where it would read mirrored) it fades back out.
/// Face the text the way the player approaches: its forward should point along their travel direction.
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class ProximityText : MonoBehaviour
{
    public float visibleDistance = 15f;
    public float hiddenDistance = 30f;
    // seconds to go between fully hidden and fully visible, so crossing past the text doesn't pop it
    public float fadeTime = 0.35f;

    private TMP_Text? text;
    private Camera? playerCamera;
    private float visibleAlpha = 1f;

    private void Awake()
    {
        text = GetComponent<TMP_Text>();
        visibleAlpha = text.alpha;
        text.alpha = 0f;
    }

    private void Update()
    {
        if (text == null)
        {
            return;
        }

        // the camera lives on its own CameraFollow object rather than under the player, so it has to come from the
        // controller - StarliftStatics.FindPlayerCamera only searches the player's children
        if (playerCamera == null)
        {
            playerCamera = StarliftStatics.FindFirstPersonController()?.playerCamera;
        }

        float targetAlpha = GetTargetAlpha() * visibleAlpha;
        float step = fadeTime > 0f ? visibleAlpha / fadeTime * Time.deltaTime : visibleAlpha;
        text.alpha = Mathf.MoveTowards(text.alpha, targetAlpha, step);
    }

    private float GetTargetAlpha()
    {
        if (playerCamera == null)
        {
            return 0f;
        }

        Vector3 toText = transform.position - playerCamera.transform.position;

        // past the text, looking at its back
        if (Vector3.Dot(transform.forward, toText) <= 0f)
        {
            return 0f;
        }

        float distance = toText.magnitude;
        if (hiddenDistance <= visibleDistance)
        {
            return distance <= visibleDistance ? 1f : 0f;
        }

        float t = Mathf.InverseLerp(hiddenDistance, visibleDistance, distance);
        return Mathf.SmoothStep(0f, 1f, t);
    }
}
