#nullable enable

using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Pressing Play in a streamed level (any scene with a PlayerSpawn) starts in ChX_Base instead, which holds
/// the player, HUD and managers, and tells its LevelStreamer to boot the level you were editing. The level
/// must be Addressable with its scene name as the address. Scenes without a PlayerSpawn (GameEntry, the
/// test sandboxes) play exactly as before.
/// </summary>
[InitializeOnLoad]
public static class LevelBootstrap
{
    private const string BaseScenePath = "Assets/Scenes/Levels/ChX_Base.unity";

    static LevelBootstrap()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.ExitingEditMode)
        {
            return;
        }

        EditorSceneManager.playModeStartScene = null;
        SessionState.EraseString(LevelStreamer.BootLevelSessionKey);

        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.path == BaseScenePath || !ContainsPlayerSpawn(activeScene))
        {
            return;
        }

        // the level is loaded from disk, so unsaved edits wouldn't show up in Play mode
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            EditorApplication.isPlaying = false;
            return;
        }

        SceneAsset? baseScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(BaseScenePath);
        if (baseScene == null)
        {
            Debug.LogWarning($"LevelBootstrap: {BaseScenePath} is missing, playing {activeScene.name} on its own");
            return;
        }

        // LevelStreamer loads levels through Addressables by scene name, so a level that isn't set up that
        // way would fail to load after the player had already been set up
        if (!IsAddressableLevel(activeScene))
        {
            Debug.LogError($"LevelBootstrap: {activeScene.name} isn't an Addressable level. Tick Addressable at the top of the scene's inspector and set its address to \"{activeScene.name}\".", AssetDatabase.LoadAssetAtPath<SceneAsset>(activeScene.path));
            EditorApplication.isPlaying = false;
            return;
        }

        EditorSceneManager.playModeStartScene = baseScene;
        SessionState.SetString(LevelStreamer.BootLevelSessionKey, activeScene.name);
    }

    private static bool IsAddressableLevel(Scene scene)
    {
        AddressableAssetSettings? settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null)
        {
            return false;
        }

        AddressableAssetEntry? entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(scene.path));
        return entry != null && entry.address == scene.name;
    }

    private static bool ContainsPlayerSpawn(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<PlayerSpawn>(true) != null)
            {
                return true;
            }
        }

        return false;
    }
}
