#nullable enable

using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A panel on the 3D HUD listing the movement and look controls, for the keyboard and mouse or the gamepad -
/// whichever was used last. Stays up until the player closes it with the Dismiss action. Built in code around
/// this object's origin (the panel's centre) on this object's layer - place it under LookRoot on the 3D HUD
/// camera, facing the camera. Hidden until Show is called.
/// </summary>
public class ControlsHUD : MonoBehaviour
{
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
    private GameObject? keyboardVisuals;
    private GameObject? gamepadVisuals;
    private FirstPersonController? playerController;
    private InputAction? dismissAction;
    private bool isShown = false;
    private float slideProgress = 0f;

    public bool IsShown { get { return isShown; } }

    public void Show()
    {
        if (visuals == null)
        {
            Build();
        }

        isShown = true;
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

            if (dismissAction != null && dismissAction.WasPressedThisFrame())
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
        keyboardVisuals?.SetActive(!isGamepad);
        gamepadVisuals?.SetActive(isGamepad);
    }

    private void Build()
    {
        visuals = HUDBuilder.CreateChild("Visuals", transform, gameObject.layer);
        visuals.SetActive(false);

        CreateBox("Frame", visuals.transform, Vector2.zero, new Vector2(panelWidth, panelHeight));
        CreateCenteredText("Title", visuals.transform, Translate("hud_controls_title"), titleFontSize, new Vector2(0f, titleY));
        CreateLabel("MoveLabel", Translate("hud_controls_move"), moveRowY);
        CreateLabel("LookLabel", Translate("hud_controls_look"), lookRowY);

        keyboardVisuals = HUDBuilder.CreateChild("KeyboardMouse", visuals.transform, gameObject.layer);
        float keyStep = keySize + keyGap;
        CreateKey("W", new Vector2(iconX, moveRowY + keyStep * 0.5f));
        CreateKey("A", new Vector2(iconX - keyStep, moveRowY - keyStep * 0.5f));
        CreateKey("S", new Vector2(iconX, moveRowY - keyStep * 0.5f));
        CreateKey("D", new Vector2(iconX + keyStep, moveRowY - keyStep * 0.5f));
        CreateMouse(new Vector2(iconX, lookRowY));
        CreateCenteredText("Close", keyboardVisuals.transform, Translate("hud_controls_close_keyboard"), footerFontSize, new Vector2(0f, footerY));

        gamepadVisuals = HUDBuilder.CreateChild("Gamepad", visuals.transform, gameObject.layer);
        CreateStick("L", new Vector2(iconX, moveRowY));
        CreateStick("R", new Vector2(iconX, lookRowY));
        CreateCenteredText("Close", gamepadVisuals.transform, Translate("hud_controls_close_gamepad"), footerFontSize, new Vector2(0f, footerY));
    }

    private void CreateKey(string letter, Vector2 center)
    {
        if (keyboardVisuals == null)
        {
            return;
        }

        CreateBox($"Key_{letter}", keyboardVisuals.transform, center, new Vector2(keySize, keySize));
        CreateCenteredText($"Letter_{letter}", keyboardVisuals.transform, letter, keyFontSize, center);
    }

    private void CreateMouse(Vector2 center)
    {
        if (keyboardVisuals == null)
        {
            return;
        }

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

        CreateLine("Mouse", keyboardVisuals.transform, outline, loop: true);

        float wheelTop = center.y + straightHalfHeight + radius * 0.5f;
        CreateLine("MouseWheel", keyboardVisuals.transform, new Vector3[]
        {
            new Vector3(center.x, wheelTop, 0f),
            new Vector3(center.x, wheelTop - radius * 0.7f, 0f),
        }, loop: false);
    }

    private void CreateStick(string letter, Vector2 center)
    {
        if (gamepadVisuals == null)
        {
            return;
        }

        Vector3[] circle = new Vector3[circleSegments];
        for (int i = 0; i < circleSegments; i++)
        {
            float angle = (float)i / circleSegments * Mathf.PI * 2f;
            circle[i] = new Vector3(center.x + Mathf.Cos(angle) * keySize, center.y + Mathf.Sin(angle) * keySize, 0f);
        }

        CreateLine($"Stick_{letter}", gamepadVisuals.transform, circle, loop: true);
        CreateCenteredText($"Letter_{letter}", gamepadVisuals.transform, letter, keyFontSize, center);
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

    private void CreateLabel(string labelName, string label, float y)
    {
        if (visuals == null)
        {
            return;
        }

        TextMeshPro text = HUDBuilder.CreateText(labelName, visuals.transform, gameObject.layer, font, labelFontSize, textColor,
            TextAlignmentOptions.Left, new Vector2(0f, 0.5f), new Vector2(panelWidth * 0.5f, keySize), new Vector3(labelX, y, -0.002f));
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
