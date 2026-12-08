#nullable enable

using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Where the player starts in a level. Only used when this level is the one the game boots into - a level
/// streamed in behind another one ignores it, since the player walks in from the previous level. A scene with
/// a PlayerSpawn is a streamed level: pressing Play in it boots through ChX_Base (see LevelBootstrap).
/// The player looks along this transform's forward with its up as up.
/// </summary>
public class PlayerSpawn : MonoBehaviour
{
    // fade in from black on spawn - off when the level opens with its own sequence (e.g. Ch0's cryopod)
    public bool fadeInOnSpawn = true;

    public Vector3 LookDirection
    {
        get
        {
            return transform.forward;
        }
    }

    public Vector3 UpDirection
    {
        get
        {
            return transform.up;
        }
    }

#if UNITY_EDITOR
    private const float gizmoArrowLength = 1.5f;

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, 0.25f);

        Handles.color = Color.green;
        Handles.ArrowHandleCap(0, transform.position, Quaternion.LookRotation(UpDirection, -LookDirection), gizmoArrowLength, EventType.Repaint);

        Handles.color = Color.blue;
        Handles.ArrowHandleCap(0, transform.position, Quaternion.LookRotation(LookDirection, UpDirection), gizmoArrowLength, EventType.Repaint);
    }
#endif
}
