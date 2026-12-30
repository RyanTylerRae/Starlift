#nullable enable

using System.Collections.Generic;
using UnityEngine;

public class GameState : MonoBehaviour
{
    private static GameState? instance;

    public static GameState Instance
    {
        get
        {
            if (instance == null)
            {
                GameObject go = new GameObject(nameof(GameState));
                instance = go.AddComponent<GameState>();
                instance.saveData = SaveGame.Load();
                DontDestroyOnLoad(go);
            }
            return instance;
        }
    }

    public SaveGameData saveData = new();

    // pickups this run while PlayerSettings.ResetCollectiblesEachRun is on - never written to the save
    private readonly HashSet<string> collectiblesFoundThisRun = new();

    public void Save()
    {
        SaveGame.Save(saveData);
    }

    public void StartNewGame()
    {
        saveData = new SaveGameData();
        Save();
    }

    // called whenever a game starts from the main menu, since this object outlives the level
    public void BeginRun()
    {
        collectiblesFoundThisRun.Clear();
    }

    public bool IsCollectibleFound(string collectibleId)
    {
        if (PlayerSettings.ResetCollectiblesEachRun)
        {
            return collectiblesFoundThisRun.Contains(collectibleId);
        }

        return saveData.foundCollectibles.Contains(collectibleId);
    }

    public void MarkCollectibleFound(string collectibleId)
    {
        if (PlayerSettings.ResetCollectiblesEachRun)
        {
            collectiblesFoundThisRun.Add(collectibleId);
            return;
        }

        if (saveData.foundCollectibles.Contains(collectibleId))
        {
            return;
        }

        saveData.foundCollectibles.Add(collectibleId);
        Save();
    }
}
