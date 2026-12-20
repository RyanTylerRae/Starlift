#nullable enable

using UnityEngine;

/// <summary>
/// Smoothly grows this transform from its starting scale up to maxScale times that and back down, over and over.
/// </summary>
public class ScalePulse : MonoBehaviour
{
    public float maxScale = 2.0f;
    public float secondsPerPulse = 2.0f;

    private Vector3 startScale = Vector3.one;
    private float timer = 0.0f;

    private void Start()
    {
        startScale = transform.localScale;
    }

    private void Update()
    {
        if (secondsPerPulse <= 0.0f)
        {
            return;
        }

        timer = (timer + Time.deltaTime) % secondsPerPulse;
        float wave = 0.5f - 0.5f * Mathf.Cos(timer / secondsPerPulse * Mathf.PI * 2.0f);
        transform.localScale = startScale * Mathf.Lerp(1.0f, maxScale, wave);
    }
}
