#nullable enable

using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Owns the companion drone. Lives on the player prefab, which ChX_Base keeps for the whole run, so the drone
/// outlives the levels it flies through - and its mesh and materials ship with the player rather than in a
/// level's Addressables bundle, which would take them with it when that level unloads.
/// The drone is its own root object in the player's scene, not a child of the player: a physics body under the
/// player would be dragged around with it, and DroneController ignores every collider under the player.
/// It's created inactive at the level's DroneSpawn; with no DroneSpawn it's kept hidden. When the player
/// respawns, an activated drone is replaced with a fresh one near the player.
/// </summary>
public class PlayerDrone : MonoBehaviour
{
    // where a respawned drone is created, above the player - it moves itself off-screen near them on its first frame
    private const float respawnHeight = 3f;

    public GameObject? dronePrefab;

    private DroneController? drone;

    public DroneController? Drone { get { return drone; } }

    // Start rather than Awake: PlayerSpawner only moves the player into ChX_Base after Instantiate returns
    private void Start()
    {
        DroneSpawn? spawn = FindSpawn();
        if (spawn != null && spawn.startActivated)
        {
            drone = CreateActivatedDrone();
            return;
        }

        if (spawn != null)
        {
            drone = CreateDrone(spawn.transform.position, spawn.transform.rotation);
            return;
        }

        drone = CreateDrone(transform.position, transform.rotation);
        if (drone != null)
        {
            drone.gameObject.SetActive(false);
        }
    }

    // LevelStreamer makes the level being started the active scene before spawning the player, so its spawn wins
    // over one in a level that happens to be loaded alongside it
    private DroneSpawn? FindSpawn()
    {
        DroneSpawn? fallback = null;
        foreach (DroneSpawn spawn in FindObjectsByType<DroneSpawn>())
        {
            if (spawn.gameObject.scene == SceneManager.GetActiveScene())
            {
                return spawn;
            }

            fallback = spawn;
        }

        return fallback;
    }

    private void OnDestroy()
    {
        if (drone != null)
        {
            Destroy(drone.gameObject);
        }
    }

    // called by PlayerSpawner once the player is at the respawn point
    public void OnPlayerRespawned()
    {
        // a drone that hasn't been activated yet stays where the level put it
        if (drone == null || !drone.enabled)
        {
            return;
        }

        Destroy(drone.gameObject);
        drone = CreateActivatedDrone();
    }

    private DroneController? CreateActivatedDrone()
    {
        DroneController? activated = CreateDrone(transform.position + transform.up * respawnHeight, transform.rotation);
        if (activated == null)
        {
            return null;
        }

        // the scan that activates the drone has already happened
        if (activated.TryGetComponent(out Scannable scannable))
        {
            scannable.enabled = false;
        }

        activated.SpawnNearPlayer();
        activated.enabled = true;
        return activated;
    }

    private DroneController? CreateDrone(Vector3 position, Quaternion rotation)
    {
        if (dronePrefab == null)
        {
            Debug.LogWarning("PlayerDrone: no drone prefab assigned", this);
            return null;
        }

        GameObject instance = Instantiate(dronePrefab, position, rotation);

        // Instantiate puts it in the active scene, which may be a level - keep it with the player
        if (instance.scene != gameObject.scene)
        {
            SceneManager.MoveGameObjectToScene(instance, gameObject.scene);
        }

        if (!instance.TryGetComponent(out DroneController controller))
        {
            Debug.LogWarning("PlayerDrone: the drone prefab has no DroneController", this);
            Destroy(instance);
            return null;
        }

        return controller;
    }
}
