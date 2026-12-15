#nullable enable

using UnityEngine;

public class GravitySourceMesh : GravitySourceComponent
{
    public Collider? meshCollider;
    public float maxDistanceToSurface = 1.0f;

    private bool isPlayerInRange = false;

    private bool isInitialized = false;
    private GameObject? player = null;
    private FirstPersonController? firstPersonController = null;
    private static float MIN_UPDATE_DISTANCE_SQRD = 100.0f * 100.0f;

    // when a point sits within float precision of the surface (the normal resting state while
    // magnetized), point - closestPoint is too short to normalize and Vector3.normalized silently
    // returns zero - which reads as "gravity vanished" and thrashes the movement mode every frame.
    // Falling back to the last real surface direction keeps gravity continuous through that case.
    private Vector3 lastSurfaceDirection = Vector3.down;

    public override void Update()
    {
        if (!isInitialized)
        {
            player = StarliftStatics.FindPlayer();
            firstPersonController = StarliftStatics.FindFirstPersonController();
            isInitialized = true;
        }

        if (player == null || meshCollider == null)
        {
            return;
        }

        // measured to the collider's bounds, not its center: the surface of a big wall can be right here while
        // its center is hundreds of meters away
        if (meshCollider.bounds.SqrDistance(player.transform.position) > MIN_UPDATE_DISTANCE_SQRD)
        {
            // a teleport (respawn, debug) can jump straight past the range check below without a
            // frame in between, so still release the player rather than staying stuck as a source
            if (isPlayerInRange)
            {
                isPlayerInRange = false;
                OnTriggerExitInternal(player);
            }
            return;
        }

        bool wasPlayerInRange = isPlayerInRange;

        if (firstPersonController != null)
        {
            Vector3 playerPos = player.transform.position;
            Vector3 closestPoint = meshCollider.ClosestPoint(player.transform.position);
            Vector3 normal = playerPos - closestPoint;

            if (normal.magnitude - firstPersonController.magnetizeRadius < maxDistanceToSurface)
            {
                isPlayerInRange = true;
            }
            else
            {
                isPlayerInRange = false;
            }

            normal.Normalize();

            if (wasPlayerInRange && !isPlayerInRange)
            {
                OnTriggerExitInternal(player);
            }

            if (!wasPlayerInRange && isPlayerInRange)
            {
                OnTriggerEnterInternal(player);
            }
        }
    }

    public override void OnTriggerEnter(Collider other)
    {
        // overriding to do nothing
    }

    public override void OnTriggerExit(Collider other)
    {
        // overriding to do nothing
    }

    public override Vector3 GetGravityVector(Vector3 point)
    {
        if (!isGravityEnabled)
        {
            return Vector3.zero;
        }

        if (meshCollider == null)
        {
            return Vector3.zero;
        }

        Vector3 closestPoint = meshCollider.ClosestPoint(point);
        Vector3 normal = point - closestPoint;

        Vector3 direction;
        if (normal.sqrMagnitude > 0.0001f)
        {
            direction = normal.normalized;
            lastSurfaceDirection = direction;
        }
        else
        {
            direction = lastSurfaceDirection;
        }

        return direction * defaultGravity * G_multiplier;
    }

    public override float GetDistanceToSurface(Vector3 point)
    {
        if (meshCollider == null)
        {
            return float.PositiveInfinity;
        }

        return Vector3.Distance(point, meshCollider.ClosestPoint(point));
    }
}
