#nullable enable

using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Marks a world object as scannable and shows a WorldHUDElement over it: a corner frame around the object
/// on screen, with its name below. While zoom is held and the screen centre is close enough to the frame, a
/// smaller inner box appears inside it and fills linearly over scanDuration - as long as the player's camera is
/// within scanRange of the object; farther away the marker is a dot with the distance under it. Otherwise
/// progress drains at
/// drainSpeed. When the scan reaches full, onScanned fires once and the marker is removed - unless repeatable is
/// set, in which case the events fire, the marker stays and the bar starts over from empty.
/// SetScanBlocked keeps the bar empty, e.g. while something is already acting on the last scan.
/// The HUD element lives under the 3D HUD camera, not on this object; it's created when this component
/// is enabled and destroyed when it's disabled. The 3D HUD may not exist yet when this enables, so the
/// projector is found lazily.
/// </summary>
public class Scannable : MonoBehaviour
{
    public string displayName = "";

    [Range(0f, 1f)]
    public float scanProgress = 0.0f;

    [Header("Scanning")]
    // scanning only happens while the player holds zoom
    public bool requireZoom = true;

    // seconds of hovering to fill from empty to full
    public float scanDuration = 1.2f;

    // progress per second lost while not scanning - 0 keeps partial progress
    public float drainSpeed = 0.5f;

    // how far from the frame (in HUD units, 0 = inside it) the screen centre can be to scan
    public float crosshairProximity = 0.6f;

    // farthest the player's camera can be from the object's bounds (not its pivot) to scan it. Beyond this the
    // marker turns into a dot with the distance in metres under it, holding zoom over it does nothing and the
    // bar drains
    public float scanRange = 75.0f;

    // when true, finishing a scan fires the events but keeps the marker and empties the bar, so the object can be
    // scanned again - for objects whose scan only counts once something else follows through on it
    public bool repeatable = false;

    // fires when the scan reaches full - once, or every time if repeatable
    public UnityEvent onScanned = new();

    // fires for every scannable that completes, after its own onScanned - for systems that react to any scan
    public static event System.Action<Scannable>? AnyScanned;

    [Header("HUD")]
    public WorldHUDElement.OffScreenMode offScreenMode = WorldHUDElement.OffScreenMode.Hide;

    // world-space offset applied to this object's bounds before the frame and label are placed
    public Vector3 hudOffset = Vector3.zero;

    private WorldHUDElement? hudElement;
    private FirstPersonController? playerController;
    private bool isScanned = false;
    private bool isScanBlocked = false;
    private int shownDistanceMeters = -1;
    private string distanceText = "";

    public float ScanProgress { get { return scanProgress; } }

    // never true for a repeatable scannable
    public bool IsScanned { get { return isScanned; } }

    public bool IsScanBlocked { get { return isScanBlocked; } }

    public void SetScanProgress(float progress)
    {
        scanProgress = Mathf.Clamp01(progress);
    }

    // while blocked the marker still shows, but the bar stays empty and holding zoom over it does nothing
    public void SetScanBlocked(bool blocked)
    {
        isScanBlocked = blocked;

        if (blocked)
        {
            scanProgress = 0.0f;
        }
    }

    public void OnEnable()
    {
        if (!isScanned)
        {
            TryCreateHudElement();
        }
    }

    public void OnDisable()
    {
        DestroyHudElement();
    }

    public void Update()
    {
        if (isScanned)
        {
            return;
        }

        if (hudElement == null)
        {
            TryCreateHudElement();
        }

        if (playerController == null)
        {
            playerController = StarliftStatics.FindFirstPersonController();
        }

        // unknown until the player camera exists and the marker has measured the object once
        bool hasDistance = TryGetDistanceToPlayer(out float distance);
        bool isInRange = hasDistance && distance <= scanRange;

        UpdateScanProgress(isInRange);

        // checked here rather than in UpdateScanProgress so SetScanProgress (or the inspector) can complete it too
        if (scanProgress >= 1.0f)
        {
            CompleteScan();
            return;
        }

        if (hudElement == null)
        {
            return;
        }

        bool isDistanceMarker = hasDistance && !isInRange;

        hudElement.offScreenMode = offScreenMode;
        hudElement.worldOffset = hudOffset;
        hudElement.crosshairProximity = crosshairProximity;
        hudElement.SetDistanceMarker(isDistanceMarker);
        hudElement.SetText(isDistanceMarker ? GetDistanceText(distance) : displayName);
        hudElement.SetProgress(scanProgress);
    }

    private void UpdateScanProgress(bool isInRange)
    {
        bool isScanning = false;

        if (playerController != null && hudElement != null)
        {
            isScanning = isInRange && !isScanBlocked && hudElement.IsCrosshairNear && (!requireZoom || playerController.IsZoomHeld);
            hudElement.SetHighlighted(isScanning);
        }

        if (isScanning)
        {
            float fillSpeed = scanDuration > 0.0f ? 1.0f / scanDuration : float.MaxValue;
            scanProgress = Mathf.MoveTowards(scanProgress, 1.0f, fillSpeed * Time.deltaTime);
        }
        else
        {
            scanProgress = Mathf.MoveTowards(scanProgress, 0.0f, drainSpeed * Time.deltaTime);
        }
    }

    // from the player's camera to the nearest point of this object's bounds, as the marker last measured them.
    // The camera is created at runtime and isn't parented under the player, so it's read off the controller
    private bool TryGetDistanceToPlayer(out float distance)
    {
        distance = 0.0f;

        Camera? playerCamera = playerController != null ? playerController.playerCamera : null;
        if (playerCamera == null || hudElement == null || !hudElement.TryGetTargetBounds(out Bounds bounds))
        {
            return false;
        }

        distance = Mathf.Sqrt(bounds.SqrDistance(playerCamera.transform.position));
        return true;
    }

    // rebuilt only when the whole-metre value changes, so there's no new string every frame
    private string GetDistanceText(float distance)
    {
        int meters = Mathf.RoundToInt(distance);
        if (meters != shownDistanceMeters)
        {
            shownDistanceMeters = meters;
            distanceText = $"{meters}m";
        }

        return distanceText;
    }

    private void CompleteScan()
    {
        if (repeatable)
        {
            scanProgress = 0.0f;
        }
        else
        {
            isScanned = true;
            scanProgress = 1.0f;
            DestroyHudElement();
        }

        onScanned.Invoke();
        AnyScanned?.Invoke(this);
    }

    private void TryCreateHudElement()
    {
        WorldHUDProjector? projector = FindFirstObjectByType<WorldHUDProjector>();
        if (projector == null)
        {
            return;
        }

        hudElement = projector.CreateElement(transform);
    }

    private void DestroyHudElement()
    {
        if (hudElement != null)
        {
            Destroy(hudElement.gameObject);
        }

        hudElement = null;
    }
}
