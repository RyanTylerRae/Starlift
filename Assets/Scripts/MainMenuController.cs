#nullable enable

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// Drives the MainMenu scene: switches between the main screen and its sub-screens, and starts the game by
/// loading ChX_Base, whose LevelStreamer boots the first level. The buttons call the public methods.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    private const string gameSceneName = "ChX_Base";

    [Header("Screens")]
    public GameObject? mainScreen;
    public GameObject? newGamePrompt;
    public GameObject? chapterSelectScreen;
    public GameObject? settingsScreen;
    public GameObject? aboutScreen;
    public GameObject? quitPrompt;

    [Header("Selected when each screen opens")]
    public GameObject? continueButton;
    public GameObject? newGameButton;
    public GameObject? newGamePromptFirstSelected;
    public GameObject? chapterSelectFirstSelected;
    public GameObject? settingsFirstSelected;
    public GameObject? aboutFirstSelected;
    public GameObject? quitPromptFirstSelected;

    public InputSystemUIInputModule? uiInput;

    private GameObject? currentScreen;

    // the main screen button that opened the current sub-screen, selected again on the way back
    private GameObject? openedFrom;
    private bool isStartingGame = false;

    private void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        bool hasSave = SaveGame.Exists();
        if (continueButton != null)
        {
            continueButton.SetActive(hasSave);
        }

        ShowScreen(mainScreen, hasSave ? continueButton : newGameButton);
    }

    private void Update()
    {
        if (uiInput == null || uiInput.cancel == null)
        {
            return;
        }

        if (uiInput.cancel.action.WasPressedThisFrame())
        {
            Back();
        }
    }

    // there's no progress in the save yet, so this starts from the first level with the saved upgrades
    public void Continue()
    {
        StartGame();
    }

    public void NewGame()
    {
        if (SaveGame.Exists())
        {
            OpenSubScreen(newGamePrompt, newGamePromptFirstSelected);
            return;
        }

        ConfirmNewGame();
    }

    public void ConfirmNewGame()
    {
        if (isStartingGame)
        {
            return;
        }

        GameState.Instance.StartNewGame();
        StartGame();
    }

    public void ChapterSelect()
    {
        OpenSubScreen(chapterSelectScreen, chapterSelectFirstSelected);
    }

    public void Settings()
    {
        OpenSubScreen(settingsScreen, settingsFirstSelected);
    }

    public void About()
    {
        OpenSubScreen(aboutScreen, aboutFirstSelected);
    }

    public void Back()
    {
        if (isStartingGame || currentScreen == mainScreen)
        {
            return;
        }

        ShowScreen(mainScreen, openedFrom);
    }

    public void Quit()
    {
        OpenSubScreen(quitPrompt, quitPromptFirstSelected);
    }

    public void ConfirmQuit()
    {
#if UNITY_EDITOR
        // Application.Quit does nothing in the editor
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void StartGame()
    {
        if (isStartingGame)
        {
            return;
        }

        GameState.Instance.BeginRun();

        // null when the scene is missing from the build's scene list
        isStartingGame = SceneManager.LoadSceneAsync(gameSceneName) != null;
    }

    private void OpenSubScreen(GameObject? screen, GameObject? firstSelected)
    {
        if (isStartingGame)
        {
            return;
        }

        if (EventSystem.current != null)
        {
            openedFrom = EventSystem.current.currentSelectedGameObject;
        }

        ShowScreen(screen, firstSelected);
    }

    private void ShowScreen(GameObject? screen, GameObject? firstSelected)
    {
        currentScreen = screen;

        SetScreenActive(mainScreen);
        SetScreenActive(newGamePrompt);
        SetScreenActive(chapterSelectScreen);
        SetScreenActive(settingsScreen);
        SetScreenActive(aboutScreen);
        SetScreenActive(quitPrompt);

        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(firstSelected);
        }
    }

    private void SetScreenActive(GameObject? screen)
    {
        if (screen != null)
        {
            screen.SetActive(screen == currentScreen);
        }
    }
}
