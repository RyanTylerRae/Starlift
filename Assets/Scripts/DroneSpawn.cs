#nullable enable

using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Where the drone waits, inactive, until it's activated - PlayerDrone creates it here when the player spawns.
/// The drone faces along this transform's forward. Only used by the level the player spawns into: a drone that
/// arrives from an earlier level keeps following.
/// </summary>
public class DroneSpawn : MonoBehaviour
{
    // for levels past the one that introduces the drone: booting this level directly gives an already-activated
    // drone that starts near the player, as if it had followed them in
    public bool startActivated = false;

#if UNITY_EDITOR
    private const float gizmoArrowLength = 1f;

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, 0.25f);

        Handles.color = Color.cyan;
        Handles.ArrowHandleCap(0, transform.position, Quaternion.LookRotation(transform.forward, transform.up), gizmoArrowLength, EventType.Repaint);
    }
#endif
}
