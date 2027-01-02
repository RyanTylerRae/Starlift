#nullable enable

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A panel on the 3D HUD showing one page of controls, for the keyboard and mouse or the gamepad - whichever
/// was used last. Pages stay up until the player closes them with the Dismiss action, apart from the stop page,
/// which can't be closed by the player and stays up until Hide is called. Built in code around
/// this object's origin (the panel's centre) on this object's layer - place it under LookRoot on the 3D HUD
/// camera, facing the camera. Hidden until Show is called.
/// </summary>
public class ControlsHUD : MonoBehaviour
{
    public enum Page
    {
        Stop,
        MoveAndLook,
        UpDownAndRotate,
    }

    private const int circleSegments = 32;

    [Header("Layout")]
    public float panelWidth = 3.8f;
    public float panelHeight = 4.1f;
    public float lineWidth = 0.04f;
    public float keySize = 0.56f;
    public float keyGap = 0.08f;

    // x of the middle of the key and mouse drawings, and of the left edge of their labels
    public float iconX = -0.85f;
    public float labelX = 0.45f;

    public float titleY = 1.72f;
    public float moveRowY = 0.72f;
    public float lookRowY = -0.72f;
    public float footerY = -1.72f;

    [Header("Stop page layout")]
    public float stopPanelHeight = 2.2f;
    public float stopTitleY = 0.6f;
    public float stopRowY = -0.3f;
    public float spaceKeyWidth = 1.8f;

    [Header("Up, down and rotate page layout")]
    public float upRowY = 0.85f;
    public float downRowY = 0.1f;
    public float rotateRowY = -0.75f;
    public float upDownLabelX = 0.2f;
    public float modifierKeyWidth = 1.25f;
    public float gamepadKeyWidth = 0.75f;

    [Header("Text")]
    // leave empty to use TMP's default font
    public TMP_FontAsset? font;
    public float titleFontSize = 3f;
    public float labelFontSize = 3.6f;
    public float keyFontSize = 3.2f;
    public float footerFontSize = 2.4f;
    public Color textColor = Color.white;

    [Header("Materials")]
    public Material? lineMaterial;

    [Header("Slide in")]
    public float slideDistance = 5f;
    public float slideDuration = 0.4f;

    private GameObject? visuals;
    private GameObject? stopPage;
    private GameObject? movePage;
    private GameObject? upDownPage;
    // each page's drawings for that device
    private readonly List<GameObject> keyboardVisuals = new();
    private readonly List<GameObject> gamepadVisuals = new();
    private Page currentPage = Page.MoveAndLook;
    private FirstPersonController? playerController;
    private InputAction? dismissAction;
    private bool isShown = false;
    private float slideProgress = 0f;

    public bool IsShown { get { return isShown; } }

    // stays true after it's closed until it has finished sliding out
    public bool IsVisible { get { return visuals != null && visuals.activeSelf; } }

    public void Show(Page page)
    {
        if (visuals == null)
        {
            Build();
        }

        isShown = true;
        currentPage = page;
        stopPage?.SetActive(page == Page.Stop);
        movePage?.SetActive(page == Page.MoveAndLook);
        upDownPage?.SetActive(page == Page.UpDownAndRotate);
        UpdateDevice();
        ApplySlide();
        visuals?.SetActive(true);
    }

    public void Hide()
    {
        isShown = false;
    }

    private void Update()
    {
        if (visuals == null || !visuals.activeSelf)
        {
            return;
        }

        if (isShown)
        {
            UpdateDevice();

            if (currentPage != Page.Stop && dismissAction != null && dismissAction.WasPressedThisFrame())
            {
                Hide();
            }
        }

        float step = slideDuration > 0f ? Time.deltaTime / slideDuration : 1f;
        slideProgress = Mathf.MoveTowards(slideProgress, isShown ? 1f : 0f, step);
        ApplySlide();

        if (!isShown && slideProgress <= 0f)
        {
            visuals.SetActive(false);
        }
    }

    private void ApplySlide()
    {
        if (visuals != null)
        {
            float offset = (1f - Mathf.SmoothStep(0f, 1f, slideProgress)) * slideDistance;
            visuals.transform.localPosition = new Vector3(offset, 0f, 0f);
        }
    }

    private void UpdateDevice()
    {
        if (playerController == null)
        {
            playerController = StarliftStatics.FindFirstPersonController();
            if (playerController != null && playerController.TryGetComponent(out PlayerInput playerInput))
            {
                dismissAction = playerInput.actions.FindActionMap("DiageticUI")?.FindAction("Dismiss");
            }
        }

        bool isGamepad = playerController != null && playerController.IsUsingGamepad;
        foreach (GameObject keyboardVisual in keyboardVisuals)
        {
            keyboardVisual.SetActive(!isGamepad);
        }

        foreach (GameObject gamepadVisual in gamepadVisuals)
        {
            gamepadVisual.SetActive(isGamepad);
        }
    }

    private void Build()
    {
        visuals = HUDBuilder.CreateChild("Visuals", transform, gameObject.layer);
        visuals.SetActive(false);

        BuildStopPage(visuals.transform);
        BuildMovePage(visuals.transform);
        BuildUpDownPage(visuals.transform);
    }

    private Transform CreateDeviceVisuals(string deviceName, Transform page, List<GameObject> deviceVisuals)
    {
        GameObject deviceVisual = HUDBuilder.CreateChild(deviceName, page, gameObject.layer);
        deviceVisuals.Add(deviceVisual);
        return deviceVisual.transform;
    }

    private void BuildStopPage(Transform parent)
    {
        stopPage = HUDBuilder.CreateChild("StopPage", parent, gameObject.layer);
        Transform page = stopPage.transform;
        CreateBox("Frame", page, Vector2.zero, new Vector2(panelWidth, stopPanelHeight));
        CreateCenteredText("Title", page, Translate("hud_controls_stop"), titleFontSize, new Vector2(0f, stopTitleY));

        Vector2 buttonCenter = new Vector2(0f, stopRowY);
        Transform keyboard = CreateDeviceVisuals("KeyboardMouse", page, keyboardVisuals);
        CreateKey(Translate("hud_controls_space_key"), keyboard, buttonCenter, spaceKeyWidth);

        Transform gamepad = CreateDeviceVisuals("Gamepad", page, gamepadVisuals);
        CreateRoundButton("A", gamepad, buttonCenter, keySize * 0.75f);
    }

    private void BuildMovePage(Transform parent)
    {
        movePage = HUDBuilder.CreateChild("MoveAndLookPage", parent, gameObject.layer);
        Transform page = movePage.transform;
        CreateBox("Frame", page, Vector2.zero, new Vector2(panelWidth, panelHeight));
        CreateCenteredText("Title", page, Translate("hud_controls_title"), titleFontSize, new Vector2(0f, titleY));
        CreateLabel("MoveLabel", page, Translate("hud_controls_move"), new Vector2(labelX, moveRowY));
        CreateLabel("LookLabel", page, Translate("hud_controls_look"), new Vector2(labelX, lookRowY));

        Transform keyboard = CreateDeviceVisuals("KeyboardMouse", page, keyboardVisuals);
        float keyStep = keySize + keyGap;
        CreateKey("W", keyboard, new Vector2(iconX, moveRowY + keyStep * 0.5f), keySize);
        CreateKey("A", keyboard, new Vector2(iconX - keyStep, moveRowY - keyStep * 0.5f), keySize);
        CreateKey("S", keyboard, new Vector2(iconX, moveRowY - keyStep * 0.5f), keySize);
        CreateKey("D", keyboard, new Vector2(iconX + keyStep, moveRowY - keyStep * 0.5f), keySize);
        CreateMouse(keyboard, new Vector2(iconX, lookRowY));
        CreateCenteredText("Close", keyboard, Translate("hud_controls_close_keyboard"), footerFontSize, new Vector2(0f, footerY));

        Transform gamepad = CreateDeviceVisuals("Gamepad", page, gamepadVisuals);
        CreateRoundButton("L", gamepad, new Vector2(iconX, moveRowY), keySize);
        CreateRoundButton("R", gamepad, new Vector2(iconX, lookRowY), keySize);
        CreateCenteredText("Close", gamepad, Translate("hud_controls_close_gamepad"), footerFontSize, new Vector2(0f, footerY));
    }

    private void BuildUpDownPage(Transform parent)
    {
        upDownPage = HUDBuilder.CreateChild("UpDownAndRotatePage", parent, gameObject.layer);
        Transform page = upDownPage.transform;
        CreateBox("Frame", page, Vector2.zero, new Vector2(panelWidth, panelHeight));
        CreateCenteredText("Title", page, Translate("hud_controls_title"), titleFontSize, new Vector2(0f, titleY));
        CreateLabel("UpLabel", page, Translate("hud_controls_up"), new Vector2(upDownLabelX, upRowY));
        CreateLabel("DownLabel", page, Translate("hud_controls_down"), new Vector2(upDownLabelX, downRowY));
        CreateLabel("RotateLabel", page, Translate("hud_controls_rotate"), new Vector2(upDownLabelX, rotateRowY));

        Transform keyboard = CreateDeviceVisuals("KeyboardMouse", page, keyboardVisuals);
        float keyOffset = (keySize + keyGap) * 0.5f;
        CreateKey(Translate("hud_controls_shift_key"), keyboard, new Vector2(iconX, upRowY), modifierKeyWidth);
        CreateKey(Translate("hud_controls_ctrl_key"), keyboard, new Vector2(iconX, downRowY), modifierKeyWidth);
        CreateKey("Q", keyboard, new Vector2(iconX - keyOffset, rotateRowY), keySize);
        CreateKey("E", keyboard, new Vector2(iconX + keyOffset, rotateRowY), keySize);
        CreateCenteredText("Close", keyboard, Translate("hud_controls_close_keyboard"), footerFontSize, new Vector2(0f, footerY));

        Transform gamepad = CreateDeviceVisuals("Gamepad", page, gamepadVisuals);
        float gamepadKeyOffset = (gamepadKeyWidth + keyGap) * 0.5f;
        CreateKey("RT", gamepad, new Vector2(iconX, upRowY), gamepadKeyWidth);
        CreateKey("LT", gamepad, new Vector2(iconX, downRowY), gamepadKeyWidth);
        CreateKey("LB", gamepad, new Vector2(iconX - gamepadKeyOffset, rotateRowY), gamepadKeyWidth);
        CreateKey("RB", gamepad, new Vector2(iconX + gamepadKeyOffset, rotateRowY), gamepadKeyWidth);
        CreateCenteredText("Close", gamepad, Translate("hud_controls_close_gamepad"), footerFontSize, new Vector2(0f, footerY));
    }

    private void CreateKey(string keyName, Transform parent, Vector2 center, float width)
    {
        CreateBox($"Key_{keyName}", parent, center, new Vector2(width, keySize));
        CreateCenteredText($"Letter_{keyName}", parent, keyName, keyFontSize, center);
    }

    private void CreateMouse(Transform parent, Vector2 center)
    {
        float radius = keySize * 0.5f;
        float straightHalfHeight = keySize * 0.38f;
        Vector3[] outline = new Vector3[circleSegments];
        for (int i = 0; i < circleSegments; i++)
        {
            float angle = (i + 0.5f) / circleSegments * Mathf.PI * 2f;
            float y = Mathf.Sin(angle) * radius;
            y += y > 0f ? straightHalfHeight : -straightHalfHeight;
            outline[i] = new Vector3(center.x + Mathf.Cos(angle) * radius, center.y + y, 0f);
        }

        CreateLine("Mouse", parent, outline, loop: true);

        float wheelTop = center.y + straightHalfHeight + radius * 0.5f;
        CreateLine("MouseWheel", parent, new Vector3[]
        {
            new Vector3(center.x, wheelTop, 0f),
            new Vector3(center.x, wheelTop - radius * 0.7f, 0f),
        }, loop: false);
    }

    private void CreateRoundButton(string letter, Transform parent, Vector2 center, float radius)
    {
        Vector3[] circle = new Vector3[circleSegments];
        for (int i = 0; i < circleSegments; i++)
        {
            float angle = (float)i / circleSegments * Mathf.PI * 2f;
            circle[i] = new Vector3(center.x + Mathf.Cos(angle) * radius, center.y + Mathf.Sin(angle) * radius, 0f);
        }

        CreateLine($"Button_{letter}", parent, circle, loop: true);
        CreateCenteredText($"Letter_{letter}", parent, letter, keyFontSize, center);
    }

    private void CreateBox(string boxName, Transform parent, Vector2 center, Vector2 size)
    {
        float halfWidth = size.x * 0.5f;
        float halfHeight = size.y * 0.5f;
        CreateLine(boxName, parent, new Vector3[]
        {
            new Vector3(center.x - halfWidth, center.y + halfHeight, 0f),
            new Vector3(center.x + halfWidth, center.y + halfHeight, 0f),
            new Vector3(center.x + halfWidth, center.y - halfHeight, 0f),
            new Vector3(center.x - halfWidth, center.y - halfHeight, 0f),
        }, loop: true);
    }

    private void CreateLine(string lineName, Transform parent, Vector3[] points, bool loop)
    {
        LineRenderer line = HUDBuilder.CreateLine(lineName, parent, gameObject.layer, lineWidth, lineMaterial, 2);
        line.loop = loop;
        line.positionCount = points.Length;
        line.SetPositions(points);
    }

    private void CreateLabel(string labelName, Transform parent, string label, Vector2 leftCenter)
    {
        TextMeshPro text = HUDBuilder.CreateText(labelName, parent, gameObject.layer, font, labelFontSize, textColor,
            TextAlignmentOptions.Left, new Vector2(0f, 0.5f), new Vector2(panelWidth * 0.5f, keySize), new Vector3(leftCenter.x, leftCenter.y, -0.002f));
        text.text = label;
    }

    private void CreateCenteredText(string textName, Transform parent, string content, float fontSize, Vector2 center)
    {
        TextMeshPro text = HUDBuilder.CreateText(textName, parent, gameObject.layer, font, fontSize, textColor,
            TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(panelWidth, keySize), new Vector3(center.x, center.y, -0.002f));
        text.text = content;
    }

    private static string Translate(string key)
    {
        return LocalizationManager.Instance?.GetTranslation(key) ?? key;
    }
}
