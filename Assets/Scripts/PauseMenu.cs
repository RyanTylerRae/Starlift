#nullable enable

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// The in-game pause menu. The Pause action freezes time, audio and player input and shows the menu; pressing it
/// again (or Cancel) backs out one screen at a time. Lives in a prefab under the player, next to its PlayerInput.
/// The buttons call the public methods.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    private const string mainMenuSceneName = "MainMenu";

    public GameObject? canvas;

    [Header("Screens")]
    public GameObject? pauseScreen;
    public GameObject? settingsScreen;

    [Header("Selected when each screen opens")]
    public GameObject? continueButton;
    public GameObject? settingsButton;
    public GameObject? settingsFirstSelected;

    private PlayerInput? playerInput;
    private InputAction? pauseAction;

    // everything switched off by pausing, to switch back on afterwards
    private readonly List<InputAction> disabledActions = new();
    private bool isPaused = false;
    private bool isQuitting = false;
    private bool shouldSuspendAudioAgain = false;

    public bool IsPaused
    {
        get
        {
            return isPaused;
        }
    }

    private void Start()
    {
        playerInput = GetComponentInParent<PlayerInput>();
        if (playerInput != null && playerInput.actions != null)
        {
            pauseAction = playerInput.actions.FindActionMap("DiageticUI")?.FindAction("Pause");
        }

        SetActive(canvas, false);
    }

    private void Update()
    {
        if (isQuitting)
        {
            return;
        }

        if (shouldSuspendAudioAgain)
        {
            shouldSuspendAudioAgain = false;
            if (isPaused)
            {
                SuspendAudio();
            }
        }

        bool isPausePressed = pauseAction != null && pauseAction.WasPressedThisFrame();
        if (!isPaused)
        {
            if (isPausePressed)
            {
                Pause();
            }

            return;
        }

        // Esc is bound to both, so they're checked together to back out only one step per press
        if (isPausePressed || WasCancelPressed())
        {
            Back();
        }
    }

    // Wwise suspends and wakes itself as the window loses and regains focus, which would bring the sound back
    private void OnApplicationFocus(bool hasFocus)
    {
        shouldSuspendAudioAgain = isPaused;
    }

    private void OnDestroy()
    {
        if (!isPaused)
        {
            return;
        }

        // the level is going away, so nothing from it should be heard when the sound comes back
        isPaused = false;
        Time.timeScale = 1f;
        EnableActions();
        if (AkUnitySoundEngine.IsInitialized())
        {
            AkUnitySoundEngine.StopAll();
            WakeAudio();
        }
    }

    public void Pause()
    {
        if (isPaused)
        {
            return;
        }

        isPaused = true;
        Time.timeScale = 0f;
        SuspendAudio();
        DisableActions();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        SetActive(canvas, true);
        ShowPauseScreen(continueButton);
    }

    public void Continue()
    {
        if (!isPaused || isQuitting)
        {
            return;
        }

        isPaused = false;
        Time.timeScale = 1f;
        WakeAudio();
        EnableActions();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        Select(null);
        SetActive(canvas, false);
    }

    public void Settings()
    {
        if (isQuitting)
        {
            return;
        }

        SetActive(pauseScreen, false);
        SetActive(settingsScreen, true);
        Select(settingsFirstSelected);
    }

    public void Back()
    {
        if (isQuitting)
        {
            return;
        }

        if (settingsScreen != null && settingsScreen.activeSelf)
        {
            ShowPauseScreen(settingsButton);
            return;
        }

        Continue();
    }

    // stays paused until the main menu replaces this scene; OnDestroy then restores time and audio
    public void QuitToMainMenu()
    {
        if (isQuitting)
        {
            return;
        }

        // a level held in preload would hold up the main menu behind it
        LevelStreamer.Instance?.ReleaseHeldPreload();

        // null when the scene is missing from the build's scene list
        isQuitting = SceneManager.LoadSceneAsync(mainMenuSceneName) != null;
    }

    private void ShowPauseScreen(GameObject? selected)
    {
        SetActive(settingsScreen, false);
        SetActive(pauseScreen, true);
        Select(selected);
    }

    // time scale doesn't stop input: mouse look isn't scaled by time, and jump and interact are events
    private void DisableActions()
    {
        disabledActions.Clear();
        if (playerInput == null || playerInput.actions == null)
        {
            return;
        }

        foreach (InputAction action in playerInput.actions)
        {
            if (action.enabled && action != pauseAction)
            {
                disabledActions.Add(action);
            }
        }

        foreach (InputAction action in disabledActions)
        {
            action.Disable();
        }
    }

    private void EnableActions()
    {
        // skipped when the player is being destroyed, since its input goes with it
        if (playerInput != null && playerInput.isActiveAndEnabled)
        {
            foreach (InputAction action in disabledActions)
            {
                action.Enable();
            }
        }

        disabledActions.Clear();
    }

    private static bool WasCancelPressed()
    {
        if (EventSystem.current == null || !EventSystem.current.TryGetComponent(out InputSystemUIInputModule uiInput))
        {
            return false;
        }

        return uiInput.cancel != null && uiInput.cancel.action.WasPressedThisFrame();
    }

    private static void SuspendAudio()
    {
        if (AkUnitySoundEngine.IsInitialized())
        {
            // false stops playback where it is, rather than letting it run on silently
            AkUnitySoundEngine.Suspend(false);
            AkUnitySoundEngine.RenderAudio();
        }
    }

    private static void WakeAudio()
    {
        if (AkUnitySoundEngine.IsInitialized())
        {
            AkUnitySoundEngine.WakeupFromSuspend();
            AkUnitySoundEngine.RenderAudio();
        }
    }

    private static void Select(GameObject? target)
    {
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(target);
        }
    }

    private static void SetActive(GameObject? target, bool isActive)
    {
        if (target != null)
        {
            target.SetActive(isActive);
        }
    }
}
