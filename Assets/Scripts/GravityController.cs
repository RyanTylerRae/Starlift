#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GravityController : MonoBehaviour
{
    [Header("Zero-G Transition")]
    public float minInitialForce = 20.0f;
    public float maxInitialForce = 30.0f;
    public float minInitialTorque = 0.3f;
    public float maxInitialTorque = 0.7f;
    public float forceConeDegrees = 15.0f;

    public event Action<GravitySourceComponent?>? ActiveSourceChanged;

    private List<GravitySourceComponent> gravitySources = new List<GravitySourceComponent>();
    private Dictionary<GravitySourceComponent, GameObject> _intermediateParents = new();
    private Rigidbody? _rigidBody;
    private GravitySourceComponent? _activeSource;
    private bool hadGravityLastFrame;
    private Vector3 lastGravityDirection = Vector3.down;
    private Vector3? _nextTransitionTorqueAxis = null;

    // overrides priority ordering while it's still one of our sources - set when the player
    // deliberately walks from one magnetized surface onto another (e.g. two intersecting planes),
    // cleared once they leave its volume
    private GravitySourceComponent? _preferredSource = null;

    // the scene this body belongs to. Riding a gravity source parents the body into the source's scene,
    // so whenever it's let go it moves back here - otherwise unloading that level would take the body with it
    private Scene homeScene;

    public void SetNextTransitionTorqueAxis(Vector3 axis)
    {
        _nextTransitionTorqueAxis = axis.normalized;
    }

    public void Start()
    {
        _rigidBody = GetComponent<Rigidbody>();

        if (transform.parent == null)
        {
            homeScene = gameObject.scene;
        }
    }

    public void FixedUpdate()
    {
        if (_rigidBody != null)
        {
            Vector3 gravity = GetGravityVector();
            _rigidBody.AddForce(gravity);

            // Detect transition from gravity to zero-g
            bool hasGravityNow = gravity.sqrMagnitude > 0.01f;

            // Skip transition detection on first frame to initialize state
            if (hadGravityLastFrame && !hasGravityNow)
            {
                ApplyZeroGTransitionForces();
            }

            hadGravityLastFrame = hasGravityNow;
            lastGravityDirection = gravity.normalized;
        }
    }

    private void ApplyZeroGTransitionForces()
    {
        if (_rigidBody == null)
        {
            return;
        }

        // Ensure rigidbody is awake and can receive forces
        _rigidBody.WakeUp();

        // Calculate direction opposite to gravity
        Vector3 oppositeGravity = -lastGravityDirection;

        // Generate random direction within cone
        Vector3 randomDirection = GetRandomDirectionInCone(oppositeGravity, forceConeDegrees);

        // Apply random initial force in the random direction within the cone
        float randomForce = UnityEngine.Random.Range(minInitialForce, maxInitialForce);
        _rigidBody.AddForce(randomDirection * randomForce);

        // Apply random initial torque — constrained to a preferred axis if one was set
        Vector3 torqueAxis;
        if (_nextTransitionTorqueAxis.HasValue)
        {
            torqueAxis = _nextTransitionTorqueAxis.Value;
            _nextTransitionTorqueAxis = null;
        }
        else
        {
            torqueAxis = new Vector3(
                UnityEngine.Random.Range(-1f, 1f),
                UnityEngine.Random.Range(-1f, 1f),
                UnityEngine.Random.Range(-1f, 1f)
            ).normalized;
        }

        float torqueSign = UnityEngine.Random.value > 0.5f ? 1f : -1f;
        float randomTorqueMagnitude = UnityEngine.Random.Range(minInitialTorque, maxInitialTorque);
        _rigidBody.AddTorque(torqueAxis * torqueSign * randomTorqueMagnitude);
    }

    private Vector3 GetRandomDirectionInCone(Vector3 direction, float angleDegrees)
    {
        // Convert angle to radians
        float angleRadians = angleDegrees * Mathf.Deg2Rad;

        // Generate random angle within cone
        float randomAngle = UnityEngine.Random.Range(0f, angleRadians);
        float randomRotation = UnityEngine.Random.Range(0f, 2f * Mathf.PI);

        // Create perpendicular vectors to the direction
        Vector3 perpendicular1 = Vector3.Cross(direction, Vector3.up);
        if (perpendicular1.sqrMagnitude < 0.01f)
        {
            perpendicular1 = Vector3.Cross(direction, Vector3.right);
        }
        perpendicular1.Normalize();

        Vector3 perpendicular2 = Vector3.Cross(direction, perpendicular1).normalized;

        // Calculate point on cone
        float radius = Mathf.Tan(randomAngle);
        Vector3 offset = (perpendicular1 * Mathf.Cos(randomRotation) + perpendicular2 * Mathf.Sin(randomRotation)) * radius;

        return (direction + offset).normalized;
    }

    public IReadOnlyList<GravitySourceComponent> GetGravitySources()
    {
        return gravitySources;
    }

    public void AddGravitySource(GravitySourceComponent gravityComponent)
    {
        if (gravitySources.Contains(gravityComponent))
        {
            return;
        }

        gravitySources.Add(gravityComponent);

        var ip = new GameObject("GravityParent_" + gameObject.name);
        ip.transform.SetParent(gravityComponent.transform, false);
        Vector3 sourceScale = gravityComponent.transform.lossyScale;
        ip.transform.localScale = new Vector3(1f / sourceScale.x, 1f / sourceScale.y, 1f / sourceScale.z);
        _intermediateParents[gravityComponent] = ip;

        RefreshActiveParenting();
    }

    public void RemoveGravitySource(GravitySourceComponent gravityComponent)
    {
        gravitySources.Remove(gravityComponent);

        if (_preferredSource == gravityComponent)
        {
            _preferredSource = null;
        }

        if (_intermediateParents.TryGetValue(gravityComponent, out var ip))
        {
            // ip is already gone when its source's level was unloaded out from under us
            if (ip != null && transform.parent == ip.transform)
            {
                SetParentKeepingScene(null);
            }
            Destroy(ip);
            _intermediateParents.Remove(gravityComponent);
        }

        RefreshActiveParenting();
    }

    private void RefreshActiveParenting()
    {
        var active = GetHighestPrioritySource();
        SetParentKeepingScene(active != null ? GetIntermediateParent(active) : null);

        if (active != _activeSource)
        {
            _activeSource = active;
            ActiveSourceChanged?.Invoke(active);
        }
    }

    private void SetParentKeepingScene(Transform? parent)
    {
        if (parent != null && transform.parent == null && !homeScene.IsValid())
        {
            homeScene = gameObject.scene;
        }

        transform.SetParent(parent, true);

        if (parent == null && homeScene.IsValid() && homeScene.isLoaded && gameObject.scene != homeScene)
        {
            SceneManager.MoveGameObjectToScene(gameObject, homeScene);
        }
    }

    // call before unloading a scene: drops every source in it and moves this body back to its home scene,
    // so the body isn't destroyed along with a gravity source it was parented under
    public void ReleaseSourcesInScene(Scene scene)
    {
        for (int i = gravitySources.Count - 1; i >= 0; i--)
        {
            // a source destroyed with its level is still in the list, but compares equal to null
            GravitySourceComponent source = gravitySources[i];
            if (source == null || source.gameObject.scene == scene)
            {
                RemoveGravitySource(gravitySources[i]);
            }
        }

        if (transform.parent != null && transform.parent.gameObject.scene == scene)
        {
            SetParentKeepingScene(null);
        }
    }

    public void SetPreferredSource(GravitySourceComponent source)
    {
        _preferredSource = source;
        RefreshActiveParenting();
    }

    private GravitySourceComponent? GetHighestPrioritySource()
    {
        if (_preferredSource != null && gravitySources.Contains(_preferredSource))
        {
            return _preferredSource;
        }

        return gravitySources.Count > 0
            ? gravitySources.OrderByDescending(s => s.priority).First()
            : null;
    }

    public Vector3 GetGravityVector()
    {
        var source = GetHighestPrioritySource();
        return source != null ? source.GetGravityVector(gameObject.transform.position) : Vector3.zero;
    }

    public GravitySourceComponent? GetActiveGravitySource()
    {
        return GetHighestPrioritySource();
    }

    public Transform? GetIntermediateParent(GravitySourceComponent source)
    {
        return _intermediateParents.TryGetValue(source, out var ip) ? ip.transform : null;
    }
}
