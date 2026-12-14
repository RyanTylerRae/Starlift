#nullable enable

using UnityEngine;

/// <summary>
/// Plays the drone's voice lines. Each line is a pair of Wwise events with identical timing: a spatialized take
/// that sounds from the drone, and a radio take with no spatialization. Both start together and the drone's
/// distance from each listener picks which one is heard: the spatialized take within radioDistance, the radio take
/// beyond it - a hard switch, the other take is muted. Each take is posted on its own child emitter, so the mute
/// doesn't touch the drone's other sounds. One line at a time - starting a line stops the one before it.
/// Lives on the drone, and is what registers the drone with DroneManager: unlike DroneController it's enabled even
/// while the drone is dormant. Lines arrive through DroneManager.PlayVoiceLine (e.g. from a DroneVoiceLine).
/// </summary>
public class DroneVoice : MonoBehaviour
{
    // farther than this from the listener, the radio take plays instead of the spatialized one
    public float radioDistance = 12f;

    [Header("Scan Line")]
    // spoken when the drone reaches something the player scanned and starts inspecting it
    public AK.Wwise.Event? scanSpatialEvent;
    public AK.Wwise.Event? scanRadioEvent;

    private GameObject? spatialEmitter;
    private GameObject? radioEmitter;
    private uint spatialPlayingId = AkUnitySoundEngine.AK_INVALID_PLAYING_ID;
    private uint radioPlayingId = AkUnitySoundEngine.AK_INVALID_PLAYING_ID;

    public bool IsSpeaking
    {
        get
        {
            return spatialPlayingId != AkUnitySoundEngine.AK_INVALID_PLAYING_ID || radioPlayingId != AkUnitySoundEngine.AK_INVALID_PLAYING_ID;
        }
    }

    public void Play(AK.Wwise.Event spatialEvent, AK.Wwise.Event radioEvent)
    {
        Stop();

        // a hidden drone can't play sound
        if (!isActiveAndEnabled || spatialEmitter == null || radioEmitter == null)
        {
            return;
        }

        // gains first, so the very first buffer of the line already has the right take muted
        ApplyGains();

        uint callbackFlags = (uint)AkCallbackType.AK_EndOfEvent;
        spatialPlayingId = spatialEvent.Post(spatialEmitter, callbackFlags, OnEventCallback);
        radioPlayingId = radioEvent.Post(radioEmitter, callbackFlags, OnEventCallback);
    }

    public void PlayScanLine()
    {
        if (scanSpatialEvent == null || !scanSpatialEvent.IsValid() || scanRadioEvent == null || !scanRadioEvent.IsValid())
        {
            return;
        }

        Play(scanSpatialEvent, scanRadioEvent);
    }

    public void Stop()
    {
        if (spatialPlayingId != AkUnitySoundEngine.AK_INVALID_PLAYING_ID)
        {
            AkUnitySoundEngine.StopPlayingID(spatialPlayingId);
        }

        if (radioPlayingId != AkUnitySoundEngine.AK_INVALID_PLAYING_ID)
        {
            AkUnitySoundEngine.StopPlayingID(radioPlayingId);
        }

        spatialPlayingId = AkUnitySoundEngine.AK_INVALID_PLAYING_ID;
        radioPlayingId = AkUnitySoundEngine.AK_INVALID_PLAYING_ID;
    }

    private void Start()
    {
        spatialEmitter = CreateEmitter("VoiceSpatial");
        radioEmitter = CreateEmitter("VoiceRadio");

        // if the manager isn't up yet, it picks this drone up itself when it starts
        if (DroneManager.Instance != null)
        {
            DroneManager.Instance.Register(this);
        }
    }

    private void OnDisable()
    {
        Stop();
    }

    private void OnDestroy()
    {
        if (DroneManager.Instance != null)
        {
            DroneManager.Instance.Unregister(this);
        }
    }

    private void Update()
    {
        if (IsSpeaking)
        {
            ApplyGains();
        }
    }

    // a child that follows the drone, registered with Wwise up front so its gains can be set before anything posts
    private GameObject CreateEmitter(string emitterName)
    {
        GameObject emitter = new GameObject(emitterName);
        emitter.transform.SetParent(transform, false);
        emitter.AddComponent<AkGameObj>();
        return emitter;
    }

    // the gain is per emitter per listener, so each listener hears the take for its own distance
    private void ApplyGains()
    {
        if (spatialEmitter == null || radioEmitter == null)
        {
            return;
        }

        ulong spatialId = AkUnitySoundEngine.GetAkGameObjectID(spatialEmitter);
        ulong radioId = AkUnitySoundEngine.GetAkGameObjectID(radioEmitter);

        foreach (AkAudioListener listener in AkAudioListener.DefaultListeners.ListenerList)
        {
            if (listener == null)
            {
                continue;
            }

            bool isRadio = Vector3.Distance(transform.position, listener.transform.position) > radioDistance;
            float spatialGain = isRadio ? 0f : 1f;
            float radioGain = isRadio ? 1f : 0f;

            ulong listenerId = listener.GetAkGameObjectID();
            AkUnitySoundEngine.SetGameObjectOutputBusVolume(spatialId, listenerId, spatialGain);
            AkUnitySoundEngine.SetGameObjectOutputBusVolume(radioId, listenerId, radioGain);
        }
    }

    private void OnEventCallback(object cookie, AkCallbackType type, AkCallbackInfo info)
    {
        var eventInfo = info as AkEventCallbackInfo;
        if (eventInfo == null || type != AkCallbackType.AK_EndOfEvent)
        {
            return;
        }

        // ids from a line that was already stopped or replaced simply won't match
        if (eventInfo.playingID == spatialPlayingId)
        {
            spatialPlayingId = AkUnitySoundEngine.AK_INVALID_PLAYING_ID;
        }

        if (eventInfo.playingID == radioPlayingId)
        {
            radioPlayingId = AkUnitySoundEngine.AK_INVALID_PLAYING_ID;
        }
    }
}
