#nullable enable

using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Always-on "build version X.X.X" label in the bottom-right corner, read from Player Settings → Version
/// (Application.version). Spawns itself once at startup and survives scene loads, so no scene needs setup.
/// </summary>
public class VersionStamp : MonoBehaviour
{
    // pixels in from the bottom-right corner, at the 1920x1080 reference resolution
    public Vector2 margin = new Vector2(16.0f, 12.0f);
    public float fontSize = 18.0f;
    public Color color = new Color(1.0f, 1.0f, 1.0f, 0.5f);

    // above the HUD, CinematicBars (10) and subtitles
    public int sortingOrder = 100;

    // loaded from a Resources folder because this object is spawned in code and has no inspector to assign it
    public string fontResourceName = "ShareTechMono SDF";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Spawn()
    {
        GameObject go = new GameObject(nameof(VersionStamp));
        go.AddComponent<VersionStamp>();
        DontDestroyOnLoad(go);
    }

    public void Start()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920.0f, 1080.0f);
        scaler.matchWidthOrHeight = 1.0f;

        GameObject textObject = new GameObject("VersionText");
        textObject.transform.SetParent(transform, false);

        TextMeshProUGUI versionText = textObject.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset? font = Resources.Load<TMP_FontAsset>(fontResourceName);
        if (font != null)
        {
            versionText.font = font;
        }

        versionText.fontSize = fontSize;
        versionText.color = color;
        versionText.alignment = TextAlignmentOptions.BottomRight;
        versionText.textWrappingMode = TextWrappingModes.NoWrap;
        versionText.overflowMode = TextOverflowModes.Overflow;
        versionText.raycastTarget = false;
        versionText.text = $"build version {Application.version}";

        RectTransform textRect = versionText.rectTransform;
        textRect.anchorMin = new Vector2(1.0f, 0.0f);
        textRect.anchorMax = new Vector2(1.0f, 0.0f);
        textRect.pivot = new Vector2(1.0f, 0.0f);
        textRect.anchoredPosition = new Vector2(-margin.x, margin.y);
    }
}
