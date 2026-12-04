#nullable enable

using Unity.Cinemachine;
using UnityEngine;

// runs before the player so its Update ground raycasts see this frame's pose
[DefaultExecutionOrder(-100)]
public class SlowlyRotate : MonoBehaviour
{
    public bool randomizeAxis = false;
    public Vector3 rotationAxis = Vector3.up;
    public float rotationsPerSecond = 1.0f;

    void Start()
    {
        if (randomizeAxis)
        {
            rotationAxis = new Vector3(Random.Range(-1.0f, 1.0f), Random.Range(-1.0f, 1.0f), Random.Range(-1.0f, 1.0f));
            rotationAxis.Normalize();
        }
    }

    // rotated every rendered frame, not in FixedUpdate: stepping at the physics rate made the surface
    // (and the player carried on it) jump each tick while the eased CameraFollow moves every frame,
    // so the view popped and settled constantly (TYL-15). With Auto Sync Transforms off, colliders
    // would otherwise only catch up on the next physics step and the player's ground raycasts would
    // hit a stale pose, so push the new pose to physics straight away (only dirty transforms are
    // synced, so further calls in the same frame are cheap)
    void Update()
    {
        transform.Rotate(rotationAxis.normalized, 360.0f * rotationsPerSecond * Time.deltaTime);
        Physics.SyncTransforms();
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        var localAxis = randomizeAxis ? rotationAxis : rotationAxis.normalized;
        if (localAxis == Vector3.zero)
        {
            return;
        }
        var worldAxis = transform.TransformDirection(localAxis);
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(transform.position - worldAxis * 10.0f, transform.position + worldAxis * 10.0f);
        Gizmos.DrawSphere(transform.position + worldAxis * 10.0f, 0.05f);
    }
#endif
}
