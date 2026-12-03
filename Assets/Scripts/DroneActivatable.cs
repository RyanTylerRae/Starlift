#nullable enable

using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// An object the companion drone powers up. Scanning it sends the drone over (DroneController listens for
/// Scannable.AnyScanned); it activates when the drone arrives and starts inspecting it: it turns activatedColor,
/// its scan marker is removed and onActivated fires once.
/// Scans aren't queued. The Scannable is repeatable, so its marker stays until activation. While this is the
/// drone's current target the scan bar is blocked. If the drone is sent somewhere else (or gives up) first, this
/// is forgotten and has to be scanned again.
/// </summary>
[RequireComponent(typeof(Scannable))]
public class DroneActivatable : MonoBehaviour
{
    public Color activatedColor = new Color(0.2f, 1f, 0.35f);
    public string colorProperty = "_BaseColor";

    // fires once, when the drone arrives
    public UnityEvent onActivated = new();

    private Scannable? scannable;
    private DroneController? drone;
    private bool isActivated = false;

    public bool IsActivated { get { return isActivated; } }

    private void Awake()
    {
        scannable = GetComponent<Scannable>();

        // the marker has to outlive the scan, since the scan only counts once the drone gets here
        scannable.repeatable = true;
    }

    private void Update()
    {
        if (isActivated || scannable == null)
        {
            return;
        }

        if (drone == null)
        {
            drone = FindAnyObjectByType<DroneController>();
        }

        bool isDroneTarget = drone != null && drone.isActiveAndEnabled && drone.ScanTarget == transform && drone.IsBusyWithScanTarget;
        scannable.SetScanBlocked(isDroneTarget);

        if (isDroneTarget && drone != null && drone.IsAtScanTarget)
        {
            Activate();
        }
    }

    private void Activate()
    {
        isActivated = true;

        if (scannable != null)
        {
            scannable.SetScanBlocked(false);
            // disabling removes the marker
            scannable.enabled = false;
        }

        MaterialPropertyBlock block = new();
        foreach (Renderer meshRenderer in GetComponentsInChildren<Renderer>())
        {
            meshRenderer.GetPropertyBlock(block);
            block.SetColor(colorProperty, activatedColor);
            meshRenderer.SetPropertyBlock(block);
        }

        onActivated.Invoke();
    }
}
