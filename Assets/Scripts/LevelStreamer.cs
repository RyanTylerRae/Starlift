#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Lives in ChX_Base, the scene that persists for the whole run (player, HUD, managers, Wwise). Boots the
/// first level, then streams levels in one after another: a level is preloaded in the background and held
/// just short of done, activated when the player is somewhere safe (the transfer airlock), and the level
/// behind them is unloaded once a door has closed between them - levels are linear, so nothing behind
/// that door is needed again. Unloading a level disables everything in it, which drops it from Registry.
///
/// Levels are Addressable scenes, addressed by their scene name. Each level's meshes, textures and
/// lightmaps ship in its own bundle, and unloading the level releases that bundle, so its memory is freed
/// without Resources.UnloadUnusedAssets - which stalls the game while it checks every loaded object.
/// </summary>
public class LevelStreamer : MonoBehaviour
{
    // set by LevelBootstrap when Play is pressed in a level, so that level boots instead of firstLevel
    public const string BootLevelSessionKey = "Starlift.BootLevel";

    public static LevelStreamer? Instance;

    // address (scene name) of the level a build boots into
    public string firstLevel = "Ch0_Tutorial";

    public PlayerSpawner? playerSpawner;

    // how much of each frame Unity may spend finishing a load on the main thread - lower means smaller
    // hitches but a slower load (Low is about 2 ms a frame)
    public ThreadPriority loadingPriority = ThreadPriority.Low;

    // logs the length and worst frame of each preload, activation and unload (editor and development builds)
    public bool logLoadTimings = true;

    private class LoadTimer
    {
        public string label = "";
        public float startTime = 0.0f;
        public int frames = 0;
        public float worstFrame = 0.0f;
        public Func<bool> isDone = () => true;
    }

    private string bootLevel = "";
    private Scene currentLevel;
    // every level loaded through Addressables, by address - unloading through its handle frees its bundle
    private readonly Dictionary<string, AsyncOperationHandle<SceneInstance>> loadedLevels = new();
    // the level being preloaded and held short of activation, if any
    private string pendingLevel = "";
    private bool activatePendingLevel = false;
    private readonly List<AsyncOperationHandle<SceneInstance>> unloads = new();
    private readonly List<AsyncOperation> editorUnloads = new();
    private readonly List<LoadTimer> timers = new();

    public Scene CurrentLevel
    {
        get
        {
            return currentLevel;
        }
    }

    private void Start()
    {
        Instance = this;
        Application.backgroundLoadingPriority = loadingPriority;
        SceneManager.sceneLoaded += OnSceneLoaded;

        bootLevel = GetBootLevel();
        if (bootLevel == "")
        {
            return;
        }

        // already open alongside ChX_Base in the editor
        Scene openLevel = FindLoadedScene(bootLevel);
        if (openLevel.IsValid())
        {
            BeginLevel(openLevel);
            return;
        }

        if (StartLoad(bootLevel, activateOnLoad: true))
        {
            AsyncOperationHandle<SceneInstance> load = loadedLevels[bootLevel];
            StartTimer($"boot {bootLevel}", () => load.IsDone);
        }
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        UpdatePendingLevel();
        UpdateTimers();
    }

    private void UpdatePendingLevel()
    {
        if (pendingLevel == "" || !loadedLevels.TryGetValue(pendingLevel, out AsyncOperationHandle<SceneInstance> load))
        {
            return;
        }

        if (load.Status == AsyncOperationStatus.Failed)
        {
            Debug.LogError($"LevelStreamer: couldn't load {pendingLevel} - is the scene Addressable, with its scene name as the address?", this);
            ForgetLevel(pendingLevel);
            pendingLevel = "";
            activatePendingLevel = false;
            return;
        }

        // the scene can only be activated once its load is held at 90%
        if (!activatePendingLevel || load.Status != AsyncOperationStatus.Succeeded)
        {
            return;
        }

        string level = pendingLevel;
        pendingLevel = "";
        activatePendingLevel = false;

        AsyncOperation activation = load.Result.ActivateAsync();
        StartTimer($"activate {level}", () => activation.isDone);
    }

    private void UpdateTimers()
    {
        for (int i = timers.Count - 1; i >= 0; i--)
        {
            LoadTimer timer = timers[i];
            timer.frames++;
            timer.worstFrame = Mathf.Max(timer.worstFrame, Time.unscaledDeltaTime);

            if (!timer.isDone())
            {
                continue;
            }

            timers.RemoveAt(i);
            if (logLoadTimings && Debug.isDebugBuild)
            {
                float duration = Time.unscaledTime - timer.startTime;
                Debug.Log($"LevelStreamer: {timer.label} took {duration:F2}s over {timer.frames} frames, worst frame {timer.worstFrame * 1000.0f:F1} ms");
            }
        }
    }

    // runs after the new scene's Awake/OnEnable but before its Start, so the player exists by the time
    // the level's own scripts look for it
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!currentLevel.IsValid() && scene.name == bootLevel)
        {
            BeginLevel(scene);
        }
    }

    private void BeginLevel(Scene scene)
    {
        currentLevel = scene;
        SceneManager.SetActiveScene(scene);

        PlayerSpawn? spawn = FindInScene<PlayerSpawn>(scene);
        if (spawn == null)
        {
            Debug.LogWarning($"LevelStreamer: {scene.name} has no PlayerSpawn, so the player wasn't spawned", this);
            return;
        }

        playerSpawner?.SpawnAt(spawn);
    }

    /// <summary>Starts loading a level in the background, holding it just short of done until Activate.</summary>
    public void Preload(string level)
    {
        // while a level is held, every other scene load and unload queues up behind it, so only one at a time
        if (pendingLevel != "" || loadedLevels.ContainsKey(level) || FindLoadedScene(level).IsValid())
        {
            return;
        }

        if (!StartLoad(level, activateOnLoad: false))
        {
            return;
        }

        pendingLevel = level;
        AsyncOperationHandle<SceneInstance> load = loadedLevels[level];
        StartTimer($"preload {level}", () => load.IsDone);
    }

    public bool IsPreloaded(string level)
    {
        if (IsLoaded(level))
        {
            return true;
        }

        return pendingLevel == level && loadedLevels.TryGetValue(level, out AsyncOperationHandle<SceneInstance> load) && load.Status == AsyncOperationStatus.Succeeded;
    }

    /// <summary>
    /// Lets a preloaded level finish: its objects wake up over the next frames. Preloads it first if needed,
    /// and if it's still loading, activates it as soon as it's ready.
    /// </summary>
    public void Activate(string level)
    {
        Preload(level);

        if (pendingLevel == level)
        {
            activatePendingLevel = true;
        }
    }

    /// <summary>
    /// Lets a held preload finish. Every other scene load waits behind it, so call this before leaving for another scene.
    /// </summary>
    public void ReleaseHeldPreload()
    {
        if (pendingLevel != "")
        {
            activatePendingLevel = true;
        }
    }

    public bool IsLoaded(string level)
    {
        return FindLoadedScene(level).IsValid();
    }

    /// <summary>
    /// Call once a door has closed between the player and the previous level: makes this level current
    /// (its lighting and sky take over) and unloads every level behind it.
    /// </summary>
    public void EnterLevel(Scene level)
    {
        if (!level.IsValid() || !level.isLoaded || level == currentLevel)
        {
            return;
        }

        currentLevel = level;
        SceneManager.SetActiveScene(level);

        List<Scene> behind = new();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.isLoaded && scene != level && scene != gameObject.scene)
            {
                behind.Add(scene);
            }
        }

        foreach (Scene scene in behind)
        {
            UnloadLevel(scene);
        }

        if (unloads.Count > 0 || editorUnloads.Count > 0)
        {
            StartTimer($"unload behind {level.name}", IsUnloadFinished);
        }
    }

    private void UnloadLevel(Scene scene)
    {
        // anything riding a gravity source in this level would be unloaded with it, the player included
        foreach (GravityController body in FindObjectsByType<GravityController>(FindObjectsInactive.Include))
        {
            body.ReleaseSourcesInScene(scene);
        }

        if (loadedLevels.TryGetValue(scene.name, out AsyncOperationHandle<SceneInstance> load))
        {
            // releases the level's bundle along with the scene, freeing everything only it used
            loadedLevels.Remove(scene.name);
            unloads.Add(Addressables.UnloadSceneAsync(load));
            return;
        }

        // a level opened by hand next to ChX_Base in the editor, so not loaded through Addressables
        AsyncOperation? unload = SceneManager.UnloadSceneAsync(scene);
        if (unload != null)
        {
            editorUnloads.Add(unload);
        }
    }

    private bool IsUnloadFinished()
    {
        foreach (AsyncOperationHandle<SceneInstance> unload in unloads)
        {
            if (unload.IsValid() && !unload.IsDone)
            {
                return false;
            }
        }

        foreach (AsyncOperation unload in editorUnloads)
        {
            if (!unload.isDone)
            {
                return false;
            }
        }

        unloads.Clear();
        editorUnloads.Clear();
        return true;
    }

    private void StartTimer(string label, Func<bool> isDone)
    {
        timers.Add(new LoadTimer { label = label, startTime = Time.unscaledTime, isDone = isDone });
    }

    private bool StartLoad(string level, bool activateOnLoad)
    {
        AsyncOperationHandle<SceneInstance> load = Addressables.LoadSceneAsync(level, LoadSceneMode.Additive, activateOnLoad);
        if (!load.IsValid())
        {
            Debug.LogError($"LevelStreamer: couldn't start loading {level}", this);
            return false;
        }

        loadedLevels[level] = load;
        return true;
    }

    private void ForgetLevel(string level)
    {
        if (loadedLevels.TryGetValue(level, out AsyncOperationHandle<SceneInstance> load))
        {
            loadedLevels.Remove(level);
            if (load.IsValid())
            {
                load.Release();
            }
        }
    }

    private string GetBootLevel()
    {
#if UNITY_EDITOR
        string editorLevel = SessionState.GetString(BootLevelSessionKey, "");
        if (editorLevel != "")
        {
            // only for this Play press - starting from the main menu later on boots firstLevel
            SessionState.EraseString(BootLevelSessionKey);
            return editorLevel;
        }
#endif
        return firstLevel;
    }

    // levels are addressed by their scene name
    private static Scene FindLoadedScene(string level)
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.isLoaded && scene.name == level)
            {
                return scene;
            }
        }

        return default;
    }

    public static T? FindInScene<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T? found = root.GetComponentInChildren<T>(true);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}
