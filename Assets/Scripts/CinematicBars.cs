#nullable enable

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Letterbox bars that ease in from the top and bottom of the screen while any requester wants them
/// (e.g. a DirectedSequence with showCinematicBars), and fade the HUD out on the same curve. Builds its
/// own screen-space overlay canvas in code - place it on the player next to the HUD canvas. HUDZoomFade
/// reads HudAlpha for the 3D HUD; other screen-space HUD pieces are faded through hudGroups.
/// </summary>
public class CinematicBars : MonoBehaviour
{
    public static CinematicBars? Instance;

    [Header("Layout")]
    // height of each bar as a fraction of the screen height
    [Range(0f, 0.5f)]
    public float barHeight = 0.12f;
    public Color barColor = Color.black;

    // above the HUD canvas, below the subtitle canvas so subtitles draw over the bottom bar
    public int sortingOrder = 10;

    [Header("Timing")]
    public float transitionDuration = 0.75f;

    [Header("HUD")]
    // screen-space HUD pieces not faded by anything else (e.g. the use tooltip) - their alpha follows HudAlpha
    public CanvasGroup[] hudGroups = System.Array.Empty<CanvasGroup>();

    private RectTransform? topBar;
    private RectTransform? bottomBar;
    private readonly HashSet<Object> requesters = new();
    private float progress = 0.0f;
    private float easedProgress = 0.0f;

    public bool IsShowing { get { return requesters.Count > 0; } }

    // 1 with no bars, 0 with the bars fully in
    public float HudAlpha { get { return 1.0f - easedProgress; } }

    public void Start()
    {
        Instance = this;
        Build();
        ApplyProgress();
    }

    public void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void Show(Object requester)
    {
        requesters.Add(requester);
    }

    public void Hide(Object requester)
    {
        requesters.Remove(requester);
    }

    private void Build()
    {
        Canvas canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null)
        {
            canvas = gameObject.AddComponent<Canvas>();
        }

        // under another canvas this becomes a nested canvas, which only uses its sorting order when overriding
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = sortingOrder;

        // an object made under a canvas defaults to a 100x100 box in the middle - fill the parent instead
        RectTransform canvasRect = (RectTransform)transform;
        canvasRect.anchorMin = Vector2.zero;
        canvasRect.anchorMax = Vector2.one;
        canvasRect.offsetMin = Vector2.zero;
        canvasRect.offsetMax = Vector2.zero;

        topBar = CreateBar("TopBar");
        bottomBar = CreateBar("BottomBar");
    }

    private RectTransform CreateBar(string barName)
    {
        GameObject barObject = new GameObject(barName);
        barObject.layer = gameObject.layer;
        barObject.transform.SetParent(transform, false);

        Image barImage = barObject.AddComponent<Image>();
        barImage.color = barColor;
        barImage.raycastTarget = false;

        RectTransform barRect = barImage.rectTransform;
        barRect.offsetMin = Vector2.zero;
        barRect.offsetMax = Vector2.zero;
        return barRect;
    }

    public void Update()
    {
        float target = IsShowing ? 1.0f : 0.0f;
        float step = transitionDuration > 0.0f ? Time.deltaTime / transitionDuration : 1.0f;
        progress = Mathf.MoveTowards(progress, target, step);
        easedProgress = Mathf.SmoothStep(0.0f, 1.0f, progress);

        ApplyProgress();
    }

    // bars are sized by anchors so their height is a fixed fraction of the screen at any resolution
    private void ApplyProgress()
    {
        float height = barHeight * easedProgress;

        if (topBar != null)
        {
            topBar.anchorMin = new Vector2(0.0f, 1.0f - height);
            topBar.anchorMax = new Vector2(1.0f, 1.0f);
        }

        if (bottomBar != null)
        {
            bottomBar.anchorMin = new Vector2(0.0f, 0.0f);
            bottomBar.anchorMax = new Vector2(1.0f, height);
        }

        foreach (CanvasGroup hudGroup in hudGroups)
        {
            if (hudGroup != null)
            {
                hudGroup.alpha = HudAlpha;
            }
        }
    }
}
