#nullable enable

using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Quits the game once the ExitGame action has been held for holdDuration. A label and a bar that fills over the
/// hold are shown in the top-left corner while it's held; letting go early cancels it.
/// Lives on the player, next to its PlayerInput.
/// </summary>
[RequireComponent(typeof(PlayerInput))]
public class HoldToExit : MonoBehaviour
{
    private const int canvasSortingOrder = 1000;
    private const float leftMargin = 40f;

    public float holdDuration = 1f;
    public string promptText = "HOLD ESC TO QUIT";

    // leave empty to use TMP's default font
    public TMP_FontAsset? font;

    private InputAction? exitGameAction;
    private GameObject? prompt;
    private RectTransform? barFill;
    private float holdTimer = 0f;
    private bool isExiting = false;

    private void Start()
    {
        if (TryGetComponent<PlayerInput>(out var playerInput) && playerInput.actions != null)
        {
            exitGameAction = playerInput.actions.FindActionMap("DiageticUI")?.FindAction("ExitGame");
        }

        BuildPrompt();
    }

    private void OnDisable()
    {
        holdTimer = 0f;
        UpdatePrompt();
    }

    private void Update()
    {
        if (isExiting)
        {
            return;
        }

        bool isHeld = exitGameAction != null && exitGameAction.IsPressed();

        // unscaled, so quitting works the same if the game is ever paused or slowed
        holdTimer = isHeld ? holdTimer + Time.unscaledDeltaTime : 0f;
        UpdatePrompt();

        if (isHeld && holdTimer >= holdDuration)
        {
            isExiting = true;
#if UNITY_EDITOR
            // Application.Quit does nothing in the editor
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    private void UpdatePrompt()
    {
        if (prompt == null || barFill == null)
        {
            return;
        }

        prompt.SetActive(holdTimer > 0f);

        float progress = holdDuration > 0f ? Mathf.Clamp01(holdTimer / holdDuration) : 1f;
        barFill.anchorMax = new Vector2(progress, 1f);
    }

    private void BuildPrompt()
    {
        prompt = new GameObject("HoldToExitPrompt", typeof(Canvas), typeof(CanvasScaler));
        prompt.transform.SetParent(transform, false);

        Canvas canvas = prompt.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortingOrder;

        CanvasScaler scaler = prompt.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform label = CreateRect("Label", prompt.transform);
        PlaceAtTopLeft(label, new Vector2(320f, 40f), 40f);
        TextMeshProUGUI text = label.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null)
        {
            text.font = font;
        }

        text.text = promptText;
        text.fontSize = 32f;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.alignment = TextAlignmentOptions.Left;
        text.raycastTarget = false;

        RectTransform bar = CreateRect("Bar", prompt.transform);
        PlaceAtTopLeft(bar, new Vector2(320f, 8f), 84f);
        AddImage(bar, new Color(1f, 1f, 1f, 0.25f));

        // fills left to right by moving its right anchor across the bar
        barFill = CreateRect("Fill", bar);
        barFill.anchorMin = Vector2.zero;
        barFill.anchorMax = new Vector2(0f, 1f);
        barFill.offsetMin = Vector2.zero;
        barFill.offsetMax = Vector2.zero;
        AddImage(barFill, Color.white);

        prompt.SetActive(false);
    }

    private static RectTransform CreateRect(string rectName, Transform parent)
    {
        GameObject child = new GameObject(rectName, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return child.GetComponent<RectTransform>();
    }

    private static void PlaceAtTopLeft(RectTransform rect, Vector2 size, float distanceFromTop)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = size;
        rect.anchoredPosition = new Vector2(leftMargin, -distanceFromTop);
    }

    private static void AddImage(RectTransform rect, Color color)
    {
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
    }
}
