#nullable enable

using System;
using UnityEngine;

public static class StarliftStatics
{
    public static GameObject? FindPlayer()
    {
        FirstPersonController? controller = UnityEngine.Object.FindFirstObjectByType<FirstPersonController>(FindObjectsInactive.Include);
        return controller?.gameObject;
    }

    public static Camera? FindPlayerCamera()
    {
        var player = FindPlayer();
        if (player != null)
        {
            try
            {
                return player.GetComponentInChildren<Camera>(includeInactive: true);
            }
            catch (NullReferenceException)
            {
                return null;
            }
        }

        return null;
    }

    public static FirstPersonController? FindFirstPersonController()
    {
        var player = FindPlayer();
        if (player != null)
        {
            try
            {
                return player.GetComponentInChildren<FirstPersonController>(includeInactive: true);
            }
            catch (NullReferenceException)
            {
                return null;
            }
        }

        return null;
    }

    public static DroneController? FindDrone()
    {
        GameObject? player = FindPlayer();
        if (player != null && player.TryGetComponent(out PlayerDrone playerDrone))
        {
            return playerDrone.Drone;
        }

        // a player without PlayerDrone uses the drone placed in the level
        return UnityEngine.Object.FindAnyObjectByType<DroneController>();
    }

    public static GameObject FindRoot(GameObject gameObject)
    {
        while (gameObject.transform.parent != null)
        {
            gameObject = gameObject.transform.parent.gameObject;
        }

        return gameObject;
    }
}
