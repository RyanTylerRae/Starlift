#nullable enable

using UnityEngine;

/// <summary>
/// One drone voice line: a spatialized take and a radio take of the same performance, as two Wwise events with
/// identical timing (e.g. play_voice_sample / play_voice_sample_radio). Sits in the level as a scene-side stand-in
/// for the drone: call Play (from a TriggerVolume or any other UnityEvent, a Timeline signal, or the component's
/// context menu in play mode) and it goes through DroneManager to every registered drone's DroneVoice.
/// </summary>
public class DroneVoiceLine : MonoBehaviour
{
    public AK.Wwise.Event? spatialEvent;
    public AK.Wwise.Event? radioEvent;

    [ContextMenu("Play")]
    public void Play()
    {
        if (spatialEvent == null || !spatialEvent.IsValid() || radioEvent == null || !radioEvent.IsValid())
        {
            Debug.LogWarning("DroneVoiceLine: both a spatial and a radio event are needed", this);
            return;
        }

        if (DroneManager.Instance == null)
        {
            Debug.LogWarning("DroneVoiceLine: no DroneManager - it belongs on _ROOT_'s [ MANAGERS ]", this);
            return;
        }

        DroneManager.Instance.PlayVoiceLine(spatialEvent, radioEvent);
    }
}
