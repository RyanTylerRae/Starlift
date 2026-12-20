#nullable enable

using UnityEngine;

/// <summary>
/// Smoothly fades a light in and out, over and over. Optionally fades an unlit glow mesh along with it,
/// so the mesh doesn't stay bright while the light around it is dark.
/// </summary>
public class LightPulse : MonoBehaviour
{
    public Light? pulseLight;
    public float minIntensity = 0.0f;
    public float maxIntensity = 4.0f;
    public float secondsPerPulse = 3.0f;

    [Header("Glow Mesh (optional)")]
    public Renderer? glowRenderer;
    [ColorUsage(false, true)]
    public Color glowColor = new Color(0.6f, 1.4f, 2.0f);
    // how much of glowColor is left when the light is at minIntensity
    [Range(0.0f, 1.0f)]
    public float glowAtDimmest = 0.15f;

    private static readonly int baseColorId = Shader.PropertyToID("_BaseColor");

    private MaterialPropertyBlock? glowBlock;
    private float timer = 0.0f;

    private void Start()
    {
        if (pulseLight == null)
        {
            pulseLight = GetComponent<Light>();
        }

        if (glowRenderer != null)
        {
            glowBlock = new MaterialPropertyBlock();
        }
    }

    private void Update()
    {
        if (secondsPerPulse <= 0.0f)
        {
            return;
        }

        timer = (timer + Time.deltaTime) % secondsPerPulse;
        float wave = 0.5f - 0.5f * Mathf.Cos(timer / secondsPerPulse * Mathf.PI * 2.0f);

        if (pulseLight != null)
        {
            pulseLight.intensity = Mathf.Lerp(minIntensity, maxIntensity, wave);
        }

        if (glowRenderer != null && glowBlock != null)
        {
            glowRenderer.GetPropertyBlock(glowBlock);
            glowBlock.SetColor(baseColorId, glowColor * Mathf.Lerp(glowAtDimmest, 1.0f, wave));
            glowRenderer.SetPropertyBlock(glowBlock);
        }
    }
}
