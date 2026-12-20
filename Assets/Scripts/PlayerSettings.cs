#nullable enable

#if UNITY_EDITOR
using UnityEditor;
#endif

public static class PlayerSettings
{
    private const string GodModeOxygenDisabledKey = "Starlift.PlayerSettings.GodModeOxygenDisabled";
    private const string ResetCollectiblesEachRunKey = "Starlift.PlayerSettings.ResetCollectiblesEachRun";

    // playtesting: every run starts with all collectibles back. Also what builds use - set false to save pickups again
    private const bool ResetCollectiblesEachRunDefault = true;

    private static bool godModeOxygenDisabled;
    private static bool resetCollectiblesEachRun = ResetCollectiblesEachRunDefault;

    public static bool GodModeOxygenDisabled
    {
        get => godModeOxygenDisabled;
        set
        {
            godModeOxygenDisabled = value;
#if UNITY_EDITOR
            EditorPrefs.SetBool(GodModeOxygenDisabledKey, value);
#endif
        }
    }

    // collectibles picked up are only remembered for the current run, and the save file's list is left alone
    public static bool ResetCollectiblesEachRun
    {
        get
        {
            return resetCollectiblesEachRun;
        }
        set
        {
            resetCollectiblesEachRun = value;
#if UNITY_EDITOR
            EditorPrefs.SetBool(ResetCollectiblesEachRunKey, value);
#endif
        }
    }

#if UNITY_EDITOR
    [InitializeOnLoadMethod]
    private static void LoadFromEditorPrefs()
    {
        godModeOxygenDisabled = EditorPrefs.GetBool(GodModeOxygenDisabledKey, false);
        resetCollectiblesEachRun = EditorPrefs.GetBool(ResetCollectiblesEachRunKey, ResetCollectiblesEachRunDefault);
    }
#endif
}
