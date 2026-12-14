#nullable enable

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Go-between for anything that needs to reach the drone. Lives in _ROOT_, which outlasts every level, so scene
/// objects send to it (through DroneManager.Instance) instead of referencing a drone that may live in another
/// scene or not exist yet. Drones register themselves (through their DroneVoice, which is always enabled - the
/// DroneController isn't until the drone is activated) and unregister when destroyed. Anything sent here goes to
/// every registered drone.
/// </summary>
public class DroneManager : MonoBehaviour
{
    public static DroneManager? Instance;

    private List<DroneVoice> drones = new();

    public void Register(DroneVoice drone)
    {
        if (!drones.Contains(drone))
        {
            drones.Add(drone);
        }
    }

    public void Unregister(DroneVoice drone)
    {
        drones.Remove(drone);
    }

    public void PlayVoiceLine(AK.Wwise.Event spatialEvent, AK.Wwise.Event radioEvent)
    {
        foreach (DroneVoice drone in drones)
        {
            drone.Play(spatialEvent, radioEvent);
        }
    }

    public void StopVoiceLine()
    {
        foreach (DroneVoice drone in drones)
        {
            drone.Stop();
        }
    }

    public void Start()
    {
        Instance = this;

        // drones that started before this found no Instance to register with
        foreach (DroneVoice drone in FindObjectsByType<DroneVoice>(FindObjectsInactive.Exclude))
        {
            Register(drone);
        }
    }

    public void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}
