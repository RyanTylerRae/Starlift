#nullable enable

using UnityEngine;

/// <summary>
/// Steers the drone's Rigidbody toward a destination with limited acceleration, braking so it comes to rest
/// on arrival, and turns it to face a look target. Physics handles collisions; steering re-targets every
/// physics step so the drone recovers after bumping off walls. Makes no decisions - DroneController drives it.
/// Does nothing while the Rigidbody is kinematic.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(SphereCollider))]
public class DroneMotor : MonoBehaviour
{
    [Header("Motion")]
    public float maxSpeed = 7f;
    public float acceleration = 2.5f;
    public float arriveDistance = 0.1f;

    [Header("Rotation")]
    // degrees per second
    public float maxAngularSpeed = 45f;
    // degrees per second squared
    public float angularAcceleration = 30f;
    public float arriveAngle = 0.1f;
    // how quickly the point the drone looks at catches up with the requested look target - lower is lazier
    public float lookResponsiveness = 1.5f;
    // multiplies the drone's rotational inertia, so knocks from collisions spin it less. Its own turning is
    // unaffected - that's set by the angular speed and acceleration above
    public float spinResistance = 4f;

    private Rigidbody? body;
    private Vector3 destination = Vector3.zero;
    private bool hasDestination = false;
    private Vector3 requestedLookTarget = Vector3.zero;
    // zero until the first look target arrives, which is then taken as-is
    private Vector3 lookDirection = Vector3.zero;
    private Vector3 lookUp = Vector3.up;
    private bool hasLookTarget = false;

    public Vector3 Destination { get { return destination; } }

    public bool HasDestination { get { return hasDestination; } }

    public Vector3 Velocity
    {
        get
        {
            if (body == null)
            {
                return Vector3.zero;
            }

            return body.linearVelocity;
        }
    }

    public float DistanceToDestination
    {
        get
        {
            if (!hasDestination)
            {
                return 0f;
            }

            return Vector3.Distance(GetPosition(), destination);
        }
    }

    public bool HasArrived
    {
        get
        {
            return hasDestination && DistanceToDestination <= arriveDistance;
        }
    }

    public void SetDestination(Vector3 newDestination)
    {
        destination = newDestination;
        hasDestination = true;
    }

    public void SetLookTarget(Vector3 point, Vector3 up)
    {
        requestedLookTarget = point;
        lookUp = up;
        hasLookTarget = true;
    }

    public void Teleport(Vector3 position)
    {
        if (body != null)
        {
            body.position = position;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        // also move the transform so interpolation doesn't smear the drone across the jump
        transform.position = position;
        destination = position;
    }

    private void Start()
    {
        body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.useGravity = false;
            body.freezeRotation = false;
            body.inertiaTensor *= Mathf.Max(0.01f, spinResistance);
        }
    }

    private void FixedUpdate()
    {
        if (body == null || body.isKinematic)
        {
            return;
        }

        ApplySteering(body);
        ApplyRotation(body);
    }

    private void ApplySteering(Rigidbody droneBody)
    {
        Vector3 desiredVelocity = Vector3.zero;

        if (hasDestination)
        {
            Vector3 toDestination = destination - droneBody.position;
            float distance = toDestination.magnitude;

            if (distance > arriveDistance)
            {
                // fastest speed that can still brake to a stop in the remaining distance: v^2 = 2ad
                float desiredSpeed = Mathf.Min(maxSpeed, Mathf.Sqrt(2f * acceleration * distance));
                desiredVelocity = toDestination / distance * desiredSpeed;
            }
        }

        // the change needed this step, limited to what the thrusters can deliver
        Vector3 steer = (desiredVelocity - droneBody.linearVelocity) / Time.fixedDeltaTime;
        steer = Vector3.ClampMagnitude(steer, acceleration);
        droneBody.AddForce(steer, ForceMode.Acceleration);
    }

    private void ApplyRotation(Rigidbody droneBody)
    {
        if (!hasLookTarget)
        {
            return;
        }

        Vector3 toRequested = requestedLookTarget - droneBody.position;
        if (toRequested.sqrMagnitude < 0.0001f)
        {
            return;
        }

        // the direction is smoothed rather than the point, so a look target moving with the drone (e.g. its
        // travel direction) doesn't trail behind it
        if (lookDirection.sqrMagnitude < 0.0001f)
        {
            lookDirection = toRequested.normalized;
        }

        float blend = 1f - Mathf.Exp(-lookResponsiveness * Time.fixedDeltaTime);
        lookDirection = Vector3.Slerp(lookDirection, toRequested.normalized, blend);

        Quaternion targetRotation = Quaternion.LookRotation(lookDirection, lookUp);
        Quaternion remaining = targetRotation * Quaternion.Inverse(droneBody.rotation);
        remaining.ToAngleAxis(out float angle, out Vector3 axis);

        // ToAngleAxis can return the long way round
        if (angle > 180f)
        {
            angle = 360f - angle;
            axis = -axis;
        }

        // same profile as the steering, applied to the remaining angle
        Vector3 desiredAngularVelocity = Vector3.zero;
        bool hasValidAxis = !float.IsNaN(axis.x) && !float.IsInfinity(axis.x) && axis.sqrMagnitude > 0.0001f;
        if (angle > arriveAngle && hasValidAxis)
        {
            float desiredAngularSpeed = Mathf.Min(maxAngularSpeed, Mathf.Sqrt(2f * angularAcceleration * angle));
            desiredAngularVelocity = axis.normalized * desiredAngularSpeed * Mathf.Deg2Rad;
        }

        // torque rather than setting the rotation, so knocks from collisions spin the drone and it rights itself
        Vector3 angularSteer = (desiredAngularVelocity - droneBody.angularVelocity) / Time.fixedDeltaTime;
        angularSteer = Vector3.ClampMagnitude(angularSteer, angularAcceleration * Mathf.Deg2Rad);
        droneBody.AddTorque(angularSteer, ForceMode.Acceleration);
    }

    private Vector3 GetPosition()
    {
        if (body != null)
        {
            return body.position;
        }

        return transform.position;
    }
}
