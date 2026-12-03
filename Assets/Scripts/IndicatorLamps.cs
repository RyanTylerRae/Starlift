#nullable enable

using UnityEngine;

/// <summary>
/// A row of lamps showing progress: the first N are lit (litColor), the rest are unlit (unlitColor).
/// Colours are applied with a MaterialPropertyBlock, so the lamps can share one material.
/// </summary>
public class IndicatorLamps : MonoBehaviour
{
    public Renderer[] lamps = System.Array.Empty<Renderer>();
    public Color unlitColor = new Color(1f, 0.15f, 0.1f);
    public Color litColor = new Color(0.2f, 1f, 0.35f);
    public string colorProperty = "_BaseColor";

    private int litCount = 0;
    private MaterialPropertyBlock? block;

    public int LitCount { get { return litCount; } }

    private void Start()
    {
        Apply();
    }

    public void SetLitCount(int count)
    {
        int clampedCount = Mathf.Clamp(count, 0, lamps.Length);
        if (clampedCount == litCount)
        {
            return;
        }

        litCount = clampedCount;
        Apply();
    }

    private void Apply()
    {
        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }

        for (int i = 0; i < lamps.Length; i++)
        {
            Renderer lamp = lamps[i];
            if (lamp == null)
            {
                continue;
            }

            lamp.GetPropertyBlock(block);
            block.SetColor(colorProperty, i < litCount ? litColor : unlitColor);
            lamp.SetPropertyBlock(block);
        }
    }
}
