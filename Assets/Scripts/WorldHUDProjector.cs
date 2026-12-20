#nullable enable

using TMPro;
using UnityEngine;

/// <summary>
/// Places WorldHUDElements on the 3D HUD over the world objects they track. Lives on its own HUD camera
/// (3D_HUD_World_Camera) that renders only its layer to a separate render texture, so the elements can
/// fade independently of the main HUD. The HUD camera sits still somewhere in the world, so a target's
/// world position means nothing to it: targets are projected through the player camera first, corrected
/// for the HUD's fisheye pass, and only the resulting screen position is carried over onto a plane in
/// front of the HUD camera. Elements use this object's layer. Also holds the shared layout so every
/// element is built at the same size.
/// </summary>
[RequireComponent(typeof(Camera))]
public class WorldHUDProjector : MonoBehaviour
{
    [Header("Placement")]
    // distance in front of the HUD camera that elements sit at - matches the rest of the HUD
    public float planeDistance = 10.0f;

    // elements are kept this far inside the screen, as a fraction of the screen
    [Range(0f, 0.45f)]
    public float edgeMargin = 0.08f;

    // space between the bottom of the object's frame on screen and the top of its label, in HUD units
    public float gapBelowObject = 0.1f;

    [Header("Distance Scaling")]
    // distance from the player camera at which elements are drawn at scale 1
    public float referenceDistance = 5.0f;
    public float minScale = 0.4f;
    public float maxScale = 1.5f;

    [Header("Label")]
    public float labelWidth = 4.0f;
    public float fontSize = 3.0f;
    public Color labelColor = Color.white;

    // leave empty to use TMP's default font
    public TMP_FontAsset? font;

    [Header("Scan Frame")]
    // added around the object's on-screen box on every side, in HUD units
    public float framePadding = 0.15f;

    // the frame never gets smaller than this on either axis, in HUD units, so distant objects stay readable
    public float minFrameSize = 1.0f;

    public float frameLineWidth = 0.06f;

    // each corner arm's share of its side - 0.25 leaves the middle half of every side empty
    [Range(0.05f, 0.5f)]
    public float cornerFraction = 0.25f;

    // the inner box sits this fraction of the frame's size in from each side
    [Range(0f, 0.45f)]
    public float innerBoxInset = 0.08f;

    public float innerLineWidth = 0.04f;
    public Color frameColor = Color.white;
    public Material? frameLineMaterial;

    // fills the inner box with scan progress (ProgressBar shader, _Progress filling left to right)
    public Material? barFillMaterial;

    // the fill's opacity (the ProgressBar shader's _Opacity), so the object stays visible through it
    [Range(0f, 1f)]
    public float fillOpacity = 0.35f;

    [Header("Distance Marker")]
    // diameter of the dot shown in place of the frame (e.g. a scannable out of range), in element units - it
    // scales with the label
    public float dotSize = 0.3f;

    // space between the bottom of the dot and the top of the distance label, in element units
    public float dotLabelGap = 0.1f;

    private Camera? hudCamera;
    private FisheyeCamera? fisheyeCamera;
    private Camera? playerCamera;
    private Transform? elementRoot;

    // elements and their frames live under this; it sits on the HUD camera with no offset, so its local
    // space is the HUD camera's space
    public Transform? ElementRoot { get { return elementRoot; } }

    public void Awake()
    {
        hudCamera = GetComponent<Camera>();
        fisheyeCamera = GetComponent<FisheyeCamera>();

        // elements hang directly off the camera rather than LookRoot, so mouse-look sway
        // doesn't pull them off their targets
        GameObject root = new GameObject("WorldElements");
        root.layer = gameObject.layer;
        root.transform.SetParent(transform, false);
        elementRoot = root.transform;
    }

    public WorldHUDElement CreateElement(Transform target)
    {
        GameObject elementObject = new GameObject($"WorldHUDElement_{target.name}");
        elementObject.layer = gameObject.layer;
        elementObject.transform.SetParent(elementRoot != null ? elementRoot : transform, false);

        WorldHUDElement element = elementObject.AddComponent<WorldHUDElement>();
        element.Build(this, target);
        return element;
    }

    // the player camera isn't part of the player hierarchy - FirstPersonController creates it on a
    // separate CameraFollow object at runtime - so it has to come from the controller
    private Camera? ResolvePlayerCamera()
    {
        if (playerCamera == null)
        {
            playerCamera = StarliftStatics.FindFirstPersonController()?.playerCamera;
        }

        return playerCamera;
    }

    // screen-space bounding box of the given world bounds on the player camera, in viewport units: all 8
    // corners projected. Returns false when there's no player camera yet or any corner is behind the camera,
    // where projection breaks down
    public bool TryGetScreenRect(Bounds worldBounds, out Vector2 screenMin, out Vector2 screenMax)
    {
        screenMin = new Vector2(float.MaxValue, float.MaxValue);
        screenMax = new Vector2(float.MinValue, float.MinValue);

        Camera? cameraToProject = ResolvePlayerCamera();
        if (cameraToProject == null)
        {
            return false;
        }

        for (int i = 0; i < 8; ++i)
        {
            Vector3 cornerDirection = new Vector3((i & 1) == 0 ? -1.0f : 1.0f, (i & 2) == 0 ? -1.0f : 1.0f, (i & 4) == 0 ? -1.0f : 1.0f);
            Vector3 corner = worldBounds.center + Vector3.Scale(worldBounds.extents, cornerDirection);
            Vector3 cornerViewport = cameraToProject.WorldToViewportPoint(corner);
            if (cornerViewport.z <= 0.0f)
            {
                return false;
            }

            screenMin = Vector2.Min(screenMin, cornerViewport);
            screenMax = Vector2.Max(screenMax, cornerViewport);
        }

        return true;
    }

    // the scan frame around an object, as a rect in the element root's local XY (HUD units, on the element
    // plane at planeDistance): its screen rect carried onto the HUD, padded by framePadding and grown to
    // minFrameSize. Returns false when the object is (partly) behind the player camera
    public bool TryGetHudFrameRect(Bounds worldBounds, out Vector2 hudMin, out Vector2 hudMax)
    {
        hudMin = Vector2.zero;
        hudMax = Vector2.zero;

        if (hudCamera == null || elementRoot == null || !TryGetScreenRect(worldBounds, out Vector2 screenMin, out Vector2 screenMax))
        {
            return false;
        }

        // the fisheye correction bends the rect's edges outward, furthest at the corners, so the box around
        // the 4 mapped corners holds the whole mapped rect
        hudMin = new Vector2(float.MaxValue, float.MaxValue);
        hudMax = new Vector2(float.MinValue, float.MinValue);
        for (int i = 0; i < 4; ++i)
        {
            Vector2 screenCorner = new Vector2((i & 1) == 0 ? screenMin.x : screenMax.x, (i & 2) == 0 ? screenMin.y : screenMax.y);
            Vector3 hudCorner = elementRoot.InverseTransformPoint(ScreenOffsetToHudPoint(hudCamera, screenCorner - new Vector2(0.5f, 0.5f)));
            hudMin = Vector2.Min(hudMin, hudCorner);
            hudMax = Vector2.Max(hudMax, hudCorner);
        }

        Vector2 center = (hudMin + hudMax) * 0.5f;
        Vector2 halfSize = (hudMax - hudMin) * 0.5f + Vector2.one * framePadding;
        halfSize = Vector2.Max(halfSize, Vector2.one * (minFrameSize * 0.5f));

        hudMin = center - halfSize;
        hudMax = center + halfSize;
        return true;
    }

    // works out where on the HUD an element tracking an object with the given world bounds should sit:
    // centred under the object's scan frame, with the element's top (elementTopExtent above its origin, in
    // element units) clear of it. With asPoint the element's origin sits right on the bounds' centre instead,
    // with no frame to clear. Returns false when the element should be hidden (object off-screen in Hide mode,
    // or no player camera yet)
    public bool TryGetHudPlacement(Bounds worldBounds, float elementTopExtent, WorldHUDElement.OffScreenMode mode, out Vector3 hudPosition, out Quaternion hudRotation, out float scale, bool asPoint = false)
    {
        hudPosition = Vector3.zero;
        hudRotation = Quaternion.identity;
        scale = 1.0f;

        Camera? cameraToProject = ResolvePlayerCamera();
        if (hudCamera == null || cameraToProject == null)
        {
            return false;
        }

        // everything up to the screen position is worked out in the player camera's space
        Vector3 cameraSpaceCenter = cameraToProject.transform.InverseTransformPoint(worldBounds.center);
        bool isInFront = cameraSpaceCenter.z > 0.0f;

        scale = Mathf.Clamp(referenceDistance / Mathf.Max(cameraSpaceCenter.magnitude, 0.0001f), minScale, maxScale);

        float hudPlaneHeight = 2.0f * planeDistance * Mathf.Tan(hudCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);

        // as a point, or with any corner behind the camera, use the bounds' centre as a single point (and no frame)
        float frameGrowth = 0.0f;
        Vector2 screenMin = Vector2.zero;
        Vector2 screenMax = Vector2.zero;
        if (!asPoint && TryGetScreenRect(worldBounds, out screenMin, out screenMax))
        {
            // the frame sits framePadding outside the object, more if it was grown to minFrameSize
            // (approximate - ignores the fisheye correction)
            float objectHeight = (screenMax.y - screenMin.y) * hudPlaneHeight;
            frameGrowth = framePadding + Mathf.Max(0.0f, (minFrameSize - (objectHeight + 2.0f * framePadding)) * 0.5f);
        }
        else
        {
            Vector3 centerViewport = cameraToProject.WorldToViewportPoint(worldBounds.center);
            screenMin = centerViewport;
            screenMax = centerViewport;
        }

        bool isObjectOnScreen = isInFront && screenMax.x >= 0.0f && screenMin.x <= 1.0f && screenMax.y >= 0.0f && screenMin.y <= 1.0f;
        if (mode == WorldHUDElement.OffScreenMode.Hide && !isObjectOnScreen)
        {
            return false;
        }

        // drop the element's origin below the bottom of the frame by its own top extent (scaled) plus the gap,
        // converted from HUD units on the element plane to viewport units
        float dropBelowObject = asPoint ? 0.0f : (frameGrowth + gapBelowObject + elementTopExtent * scale) / hudPlaneHeight;

        // offset from the centre of the screen, in viewport units (-0.5..0.5 when on screen)
        Vector2 screenOffset = new Vector2((screenMin.x + screenMax.x) * 0.5f - 0.5f, screenMin.y - dropBelowObject - 0.5f);
        float halfExtent = Mathf.Max(0.5f - edgeMargin, 0.0001f);

        if (isObjectOnScreen)
        {
            // keep the element readable when the object is near the edge of the screen
            screenOffset.x = Mathf.Clamp(screenOffset.x, -halfExtent, halfExtent);
            screenOffset.y = Mathf.Clamp(screenOffset.y, -halfExtent, halfExtent);
        }
        else
        {
            if (!isInFront)
            {
                // the projection mirrors points behind the camera, so take the direction straight from
                // the camera-space position instead (x divided by aspect to match viewport units)
                screenOffset = new Vector2(cameraSpaceCenter.x / cameraToProject.aspect, cameraSpaceCenter.y);
                if (screenOffset.sqrMagnitude < 0.000001f)
                {
                    screenOffset = Vector2.down;
                }
            }

            // shrink the offset uniformly until it sits on the edge of the margin box; uniform scaling
            // keeps the on-screen direction to the target intact
            float overshoot = Mathf.Max(Mathf.Abs(screenOffset.x), Mathf.Abs(screenOffset.y)) / halfExtent;
            if (!isInFront || overshoot > 1.0f)
            {
                screenOffset /= overshoot;
            }
        }

        hudPosition = ScreenOffsetToHudPoint(hudCamera, screenOffset);
        hudRotation = hudCamera.transform.rotation;
        return true;
    }

    // world position on the element plane that ends up at the given screen offset (from the centre of the
    // screen, in viewport units) once the HUD's fisheye pass has run
    private Vector3 ScreenOffsetToHudPoint(Camera camera, Vector2 screenOffset)
    {
        // the HUD's fisheye pass shows the HUD pixel at  o * (1 + k * |o|^2)  at screen offset o
        // (see FisheyeEffect.shader), so placing a point there lands it on the target once distorted
        if (fisheyeCamera != null)
        {
            float distanceSquared = screenOffset.sqrMagnitude;
            screenOffset.x *= 1.0f + fisheyeCamera.horizontalDistortionStrength * distanceSquared;
            screenOffset.y *= 1.0f + fisheyeCamera.verticalDistortionStrength * distanceSquared;
        }

        // only now move into the HUD camera's space
        return camera.ViewportToWorldPoint(new Vector3(screenOffset.x + 0.5f, screenOffset.y + 0.5f, planeDistance));
    }
}
