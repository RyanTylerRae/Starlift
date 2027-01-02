#nullable enable

using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

/// <summary>
/// Lets the player skip a cutscene by holding any key, mouse button or gamepad button. Pressing one brings up a
/// prompt with a bar that fills while it's held. Builds its own screen-space overlay canvas in code. Mouse movement
/// and the sticks don't count, since they're used to look around, and neither do Esc and Start, which pause the game.
/// </summary>
public class HoldToSkip : MonoBehaviour
{
    public float holdDuration = 1f;
    // how long the prompt stays up after the button is let go
    public float promptDuration = 0f;
    public float promptFadeDuration = 0.25f;

    [Header("Layout (at 1920 x 1080)")]
    public Vector2 cornerOffset = new Vector2(80f, 80f);
    public Vector2 barSize = new Vector2(240f, 6f);
    public float fontSize = 30f;
    // above the screen fade and the subtitles, below the pause menu
    public int sortingOrder = 800;

    private CanvasGroup? promptGroup;
    private RectTransform? barFill;
    private bool isListening = false;
    private bool isComplete = false;
    // a button that was already down has to be let go before it counts
    private bool isWaitingForRelease = false;
    private float heldTime = 0f;
    private float promptTimeLeft = 0f;

    public bool IsComplete { get { return isComplete; } }

    public void StartListening()
    {
        if (promptGroup == null)
        {
            Build();
        }

        isListening = true;
        isComplete = false;
        isWaitingForRelease = true;
        heldTime = 0f;
        promptTimeLeft = 0f;
        SetPrompt(0f, 0f);
    }

    public void StopListening()
    {
        isListening = false;
        SetPrompt(0f, 0f);
    }

    private void Update()
    {
        if (!isListening || isComplete || promptGroup == null)
        {
            return;
        }

        // the pause menu is open, and its buttons aren't meant for this
        if (Time.timeScale == 0f)
        {
            isWaitingForRelease = true;
            heldTime = 0f;
            return;
        }

        bool isHeld = IsAnyButtonHeld();
        if (!isHeld)
        {
            isWaitingForRelease = false;
        }

        bool isHolding = isHeld && !isWaitingForRelease;
        if (isHolding)
        {
            heldTime += Time.deltaTime;
            promptTimeLeft = promptDuration;
        }
        else
        {
            heldTime = 0f;
            promptTimeLeft -= Time.deltaTime;
        }

        isComplete = heldTime >= holdDuration;

        float fadeStep = promptFadeDuration > 0f ? Time.deltaTime / promptFadeDuration : 1f;
        float opacity = Mathf.MoveTowards(promptGroup.alpha, isHolding || promptTimeLeft > 0f ? 1f : 0f, fadeStep);
        SetPrompt(opacity, holdDuration > 0f ? Mathf.Clamp01(heldTime / holdDuration) : 1f);
    }

    private static bool IsAnyButtonHeld()
    {
        Keyboard? keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.isPressed && !keyboard.escapeKey.isPressed)
        {
            return true;
        }

        Mouse? mouse = Mouse.current;
        if (mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed))
        {
            return true;
        }

        Gamepad? gamepad = Gamepad.current;
        if (gamepad == null)
        {
            return false;
        }

        ButtonControl[] buttons =
        {
            gamepad.buttonSouth, gamepad.buttonEast, gamepad.buttonWest, gamepad.buttonNorth,
            gamepad.leftShoulder, gamepad.rightShoulder, gamepad.leftTrigger, gamepad.rightTrigger,
            gamepad.dpad.up, gamepad.dpad.down, gamepad.dpad.left, gamepad.dpad.right,
            gamepad.leftStickButton, gamepad.rightStickButton, gamepad.selectButton,
        };
        foreach (ButtonControl button in buttons)
        {
            if (button.isPressed)
            {
                return true;
            }
        }

        return false;
    }

    private void SetPrompt(float opacity, float progress)
    {
        if (promptGroup != null)
        {
            promptGroup.alpha = opacity;
        }

        if (barFill != null)
        {
            barFill.anchorMax = new Vector2(progress, 1f);
        }
    }

    private void Build()
    {
        GameObject canvasObject = new GameObject("SkipPrompt");
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        promptGroup = canvasObject.AddComponent<CanvasGroup>();
        promptGroup.blocksRaycasts = false;
        promptGroup.interactable = false;

        RectTransform bar = CreateImage("Bar", canvasObject.transform, new Color(1f, 1f, 1f, 0.25f));
        bar.anchorMin = new Vector2(1f, 0f);
        bar.anchorMax = new Vector2(1f, 0f);
        bar.pivot = new Vector2(1f, 0f);
        bar.sizeDelta = barSize;
        bar.anchoredPosition = new Vector2(-cornerOffset.x, cornerOffset.y);

        barFill = CreateImage("Fill", bar, Color.white);
        barFill.anchorMin = Vector2.zero;
        barFill.offsetMin = Vector2.zero;
        barFill.offsetMax = Vector2.zero;

        GameObject textObject = new GameObject("Text");
        textObject.transform.SetParent(bar, false);
        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.text = LocalizationManager.Instance?.GetTranslation("hud_hold_to_skip") ?? "hud_hold_to_skip";
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Bottom;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        text.rectTransform.anchorMin = new Vector2(0f, 1f);
        text.rectTransform.anchorMax = new Vector2(1f, 1f);
        text.rectTransform.pivot = new Vector2(0.5f, 0f);
        text.rectTransform.sizeDelta = new Vector2(0f, fontSize * 1.5f);
        text.rectTransform.anchoredPosition = new Vector2(0f, 6f);
    }

    private static RectTransform CreateImage(string imageName, Transform parent, Color color)
    {
        GameObject imageObject = new GameObject(imageName);
        imageObject.transform.SetParent(parent, false);
        Image image = imageObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image.rectTransform;
    }
}
