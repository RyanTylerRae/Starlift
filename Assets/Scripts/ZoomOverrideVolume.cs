#nullable enable

using UnityEngine;

/// <summary>
/// While the player is inside this trigger, holding zoom zooms to zoomDistance instead of the default (Far).
/// Leaving it - or the volume being disabled, e.g. when its level unloads - puts the default back. Where
/// volumes overlap, the one entered last wins. Needs a trigger collider on this object.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ZoomOverrideVolume : MonoBehaviour
{
    public FirstPersonController.ZoomDistance zoomDistance = FirstPersonController.ZoomDistance.Short;

    private FirstPersonController? occupant;

    // the player can have more than one collider, so it's only gone once the last one leaves
    private int occupantColliderCount = 0;

    public void OnTriggerEnter(Collider other)
    {
        FirstPersonController? controller = ResolveController(other);
        if (controller == null)
        {
            return;
        }

        if (occupant == controller)
        {
            occupantColliderCount++;
            return;
        }

        occupant = controller;
        occupantColliderCount = 1;
        controller.AddZoomOverride(this);
    }

    public void OnTriggerExit(Collider other)
    {
        FirstPersonController? controller = ResolveController(other);
        if (controller == null || controller != occupant)
        {
            return;
        }

        occupantColliderCount--;
        if (occupantColliderCount <= 0)
        {
            ClearOccupant();
        }
    }

    public void OnDisable()
    {
        ClearOccupant();
    }

    private void ClearOccupant()
    {
        if (occupant != null)
        {
            occupant.RemoveZoomOverride(this);
        }

        occupant = null;
        occupantColliderCount = 0;
    }

    private static FirstPersonController? ResolveController(Collider other)
    {
        GameObject target = other.attachedRigidbody != null ? other.attachedRigidbody.gameObject : other.gameObject;
        return target.TryGetComponent(out FirstPersonController controller) ? controller : null;
    }
}
