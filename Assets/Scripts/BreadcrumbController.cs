#nullable enable

using Unity;
using UnityEngine;

public class BreadcrumbController : MonoBehaviour
{
    public GameObject? breadcrumbGameObject;

    public float delayDistance;
    private Vector3 lastSpawnPos = Vector3.zero;
    private GravityController? gravityController;
    private FirstPersonController? playerController;
    private OxygenSystem? oxygenSystem;

    public void Start()
    {
        lastSpawnPos = gameObject.transform.position;
        gravityController = GetComponent<GravityController>();
        playerController = GetComponent<FirstPersonController>();
        oxygenSystem = GetComponent<OxygenSystem>();
    }

    public void Update()
    {
        // no trail while on a magnetized surface, or while standing on anything outside an oxygen zone - keep
        // the spawn point following us so the trail resumes a full delayDistance after leaving, rather than
        // dropping one at launch
        GravitySourceComponent? activeSource = gravityController?.GetActiveGravitySource();
        bool isOnMagnetizedSurface = activeSource != null && activeSource.isMagnetized;
        bool isGrounded = playerController != null && playerController.IsGrounded;
        bool isInOxygenZone = oxygenSystem != null && oxygenSystem.IsInOxygenPocket;
        if (isOnMagnetizedSurface || (isGrounded && !isInOxygenZone))
        {
            lastSpawnPos = gameObject.transform.position;
            return;
        }

        Vector3 vec = gameObject.transform.position - lastSpawnPos;
        if (vec.sqrMagnitude < delayDistance * delayDistance)
        {
            return;
        }

        if (breadcrumbGameObject == null)
        {
            return;
        }

        GameObject.Instantiate(breadcrumbGameObject, gameObject.transform.position, gameObject.transform.rotation);

        lastSpawnPos = gameObject.transform.position;
    }
}
