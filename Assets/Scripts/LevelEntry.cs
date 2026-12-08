#nullable enable

using UnityEngine;

/// <summary>
/// The door a level is entered through. It starts open so the player can walk in from the previous level;
/// once they're past it (CloseBehindPlayer, called by a TriggerVolume) it closes and LevelStreamer unloads
/// everything behind it. When the game boots straight into this level there's nothing behind the door,
/// so it starts closed.
/// </summary>
public class LevelEntry : MonoBehaviour
{
    // inactive while open, active once closed
    public GameObject? entryDoor;

    private bool isClosed = false;

    private void Start()
    {
        bool bootedHere = LevelStreamer.Instance == null || LevelStreamer.Instance.CurrentLevel == gameObject.scene;
        if (bootedHere)
        {
            Close();
        }
    }

    public void CloseBehindPlayer()
    {
        if (isClosed)
        {
            return;
        }

        Close();
        LevelStreamer.Instance?.EnterLevel(gameObject.scene);
    }

    private void Close()
    {
        isClosed = true;

        if (entryDoor != null)
        {
            entryDoor.SetActive(true);
        }
    }
}
