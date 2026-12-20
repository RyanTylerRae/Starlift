#nullable enable

using TMPro;
using UnityEngine;

/// <summary>
/// A 3D HUD element that tracks a world object: a screen-space frame of 8 corner lines around the object, a
/// smaller inner box inside it that fills with progress while highlighted, and a centred name label below.
/// Built entirely in code (via HUDBuilder) by WorldHUDProjector.CreateElement - sizes, font and materials come
/// from the projector so every element looks the same. The label is distance-scaled and placed through the
/// projector each frame; the frame lives under the projector's element root rather than this object, so it's
/// positioned directly in HUD-camera space and hugs the object regardless of that scale.
/// SetDistanceMarker swaps the frame for a dot on the object's centre with the label under it, e.g. for a
/// scannable that's out of range showing its distance.
/// </summary>
public class WorldHUDElement : MonoBehaviour
{
    public enum OffScreenMode
    {
        Hide,
        ClampToEdge,
    }

    public OffScreenMode offScreenMode = OffScreenMode.Hide;

    // world-space offset applied to the target's bounds before the frame and label are placed
    public Vector3 worldOffset = Vector3.zero;

    // how far from the frame (in HUD units, 0 = inside it) the screen centre can be for IsCrosshairNear
    public float crosshairProximity = 0.6f;

    private WorldHUDProjector? projector;
    private Transform? target;
    private GameObject? visuals;
    private TextMeshPro? label;

    private GameObject? frame;
    private readonly LineRenderer[] cornerLines = new LineRenderer[4];
    private GameObject? innerBox;
    private LineRenderer? innerOutline;
    private Transform? fillQuad;
    private Material? fillMaterial;
    private bool isCrosshairNear = false;
    private Bounds targetBounds = new Bounds();
    private bool hasTargetBounds = false;

    // like the frame, lives under the projector's element root so its width is in HUD units
    private LineRenderer? dot;
    private bool isDistanceMarker = false;

    // what the target's bounds are measured from: its meshes, or its colliders if it has no meshes
    private Renderer[] targetRenderers = System.Array.Empty<Renderer>();
    private Collider[] targetColliders = System.Array.Empty<Collider>();

    // worked out in LateUpdate, so readers in Update see the previous frame's value
    public bool IsCrosshairNear { get { return isCrosshairNear; } }

    // the target's world-space bounds as last measured in LateUpdate, without worldOffset. False until the first
    // LateUpdate has run
    public bool TryGetTargetBounds(out Bounds bounds)
    {
        bounds = targetBounds;
        return hasTargetBounds;
    }

    public void Build(WorldHUDProjector owner, Transform trackedTarget)
    {
        projector = owner;
        target = trackedTarget;

        // only mesh renderers describe the object's shape - particles, trails and lines would inflate it
        targetRenderers = System.Array.FindAll(trackedTarget.GetComponentsInChildren<Renderer>(true),
            (Renderer targetRenderer) => { return targetRenderer is MeshRenderer || targetRenderer is SkinnedMeshRenderer; });
        targetColliders = trackedTarget.GetComponentsInChildren<Collider>(true);

        int layer = owner.gameObject.layer;

        // starts hidden until the first placement in LateUpdate
        visuals = HUDBuilder.CreateChild("Visuals", transform, layer);
        visuals.SetActive(false);

        // the element's origin is the top-centre of the label, which the projector drops below the frame
        label = HUDBuilder.CreateText("Label", visuals.transform, layer, owner.font, owner.fontSize, owner.labelColor,
            TextAlignmentOptions.Top, new Vector2(0.5f, 1.0f), new Vector2(owner.labelWidth, owner.fontSize), new Vector3(0.0f, 0.0f, -0.002f));
        label.text = string.Empty;

        // the frame sits with no offset under the element root, so its local space is the HUD camera's
        Transform frameParent = owner.ElementRoot != null ? owner.ElementRoot : owner.transform;
        frame = HUDBuilder.CreateChild($"ScanFrame_{trackedTarget.name}", frameParent, layer);
        frame.SetActive(false);

        for (int i = 0; i < cornerLines.Length; ++i)
        {
            cornerLines[i] = CreateFrameLine($"Corner_{i}", frame.transform, layer, owner.frameLineWidth, owner);
            cornerLines[i].positionCount = 3;
        }

        innerBox = HUDBuilder.CreateChild("InnerBox", frame.transform, layer);

        innerOutline = CreateFrameLine("Outline", innerBox.transform, layer, owner.innerLineWidth, owner);
        innerOutline.loop = true;
        innerOutline.positionCount = 4;

        // the ProgressBar shader is built on ShaderGraph's Canvas sub-target, which doesn't reliably
        // depth-sort, so draw order is forced with sortingOrder (below the lines' 2) as well as depth
        MeshRenderer fillRenderer = HUDBuilder.CreateBarQuad("Fill", innerBox.transform, Vector2.one, 0.0f, owner.barFillMaterial, 1);
        fillQuad = fillRenderer.transform;
        if (owner.barFillMaterial != null)
        {
            fillMaterial = fillRenderer.material;
            fillMaterial.SetFloat("_Opacity", owner.fillOpacity);
        }

        innerBox.SetActive(false);

        // a line shorter than it is wide, with round caps, draws as a round dot
        dot = CreateFrameLine($"DistanceDot_{trackedTarget.name}", frameParent, layer, owner.dotSize, owner);
        dot.numCapVertices = 8;
        dot.positionCount = 2;
        dot.gameObject.SetActive(false);

        SetProgress(0.0f);
    }

    private static LineRenderer CreateFrameLine(string lineName, Transform parent, int layer, float width, WorldHUDProjector owner)
    {
        LineRenderer line = HUDBuilder.CreateLine(lineName, parent, layer, width, owner.frameLineMaterial, 2);
        line.startColor = owner.frameColor;
        line.endColor = owner.frameColor;
        return line;
    }

    public void SetText(string text)
    {
        if (label == null)
        {
            return;
        }

        label.text = text;
        label.enabled = !string.IsNullOrEmpty(text);
    }

    public void SetProgress(float progress)
    {
        if (fillMaterial != null)
        {
            fillMaterial.SetFloat("_Progress", Mathf.Clamp01(progress));
        }
    }

    // shows the inner box (and its fill) inside the corner frame
    public void SetHighlighted(bool highlighted)
    {
        if (innerBox != null && innerBox.activeSelf != highlighted)
        {
            innerBox.SetActive(highlighted);
        }
    }

    // true shows a dot on the object's centre with the label under it in place of the frame - the frame, inner
    // box and IsCrosshairNear are all off while it's shown
    public void SetDistanceMarker(bool shown)
    {
        if (isDistanceMarker == shown)
        {
            return;
        }

        isDistanceMarker = shown;

        // the element's origin is the dot's centre in this mode, so the label moves down clear of it
        if (label != null && projector != null)
        {
            float labelTop = shown ? -(projector.dotSize * 0.5f + projector.dotLabelGap) : 0.0f;
            label.rectTransform.localPosition = new Vector3(0.0f, labelTop, -0.002f);
        }
    }

    // LateUpdate so the player camera has finished moving for the frame
    public void LateUpdate()
    {
        if (projector == null || visuals == null || frame == null)
        {
            return;
        }

        if (target == null)
        {
            Destroy(gameObject);
            return;
        }

        targetBounds = GetTargetBounds(target);
        hasTargetBounds = true;

        Bounds hudBounds = targetBounds;
        hudBounds.center += worldOffset;

        // the label's origin is its top edge, so it has no extent above the origin
        bool isVisible = projector.TryGetHudPlacement(hudBounds, 0.0f, offScreenMode, out Vector3 hudPosition, out Quaternion hudRotation, out float scale, isDistanceMarker);
        if (isVisible)
        {
            transform.SetPositionAndRotation(hudPosition, hudRotation);
            transform.localScale = Vector3.one * scale;
        }

        if (visuals.activeSelf != isVisible)
        {
            visuals.SetActive(isVisible);
        }

        UpdateDot(projector, isVisible && isDistanceMarker, scale);

        bool isFrameVisible = false;
        isCrosshairNear = false;
        if (isVisible && !isDistanceMarker && projector.TryGetHudFrameRect(hudBounds, out Vector2 hudMin, out Vector2 hudMax))
        {
            isFrameVisible = true;
            UpdateFrame(projector, hudMin, hudMax);

            // the screen centre is the element root's origin (the HUD camera looks straight down its Z)
            isCrosshairNear = DistanceToRect(Vector2.zero, hudMin, hudMax) <= crosshairProximity;
        }

        if (frame.activeSelf != isFrameVisible)
        {
            frame.SetActive(isFrameVisible);
        }
    }

    // the dot sits on the element's origin, sized with the element's distance scale
    private void UpdateDot(WorldHUDProjector owner, bool shown, float scale)
    {
        if (dot == null)
        {
            return;
        }

        if (dot.gameObject.activeSelf != shown)
        {
            dot.gameObject.SetActive(shown);
        }

        if (!shown)
        {
            return;
        }

        Transform dotParent = dot.transform.parent;
        Vector3 center = dotParent.InverseTransformPoint(transform.position);
        Vector3 halfLength = new Vector3(0.001f, 0.0f, 0.0f);

        dot.widthMultiplier = owner.dotSize * scale;
        dot.SetPosition(0, center - halfLength);
        dot.SetPosition(1, center + halfLength);
    }

    private void UpdateFrame(WorldHUDProjector owner, Vector2 hudMin, Vector2 hudMax)
    {
        float depth = owner.planeDistance;
        Vector2 size = hudMax - hudMin;
        Vector2 armLength = size * owner.cornerFraction;

        // each corner is one polyline: end of the horizontal arm -> corner -> end of the vertical arm
        for (int i = 0; i < cornerLines.Length; ++i)
        {
            bool isRight = (i & 1) != 0;
            bool isTop = (i & 2) != 0;
            Vector2 corner = new Vector2(isRight ? hudMax.x : hudMin.x, isTop ? hudMax.y : hudMin.y);
            Vector2 inward = new Vector2(isRight ? -1.0f : 1.0f, isTop ? -1.0f : 1.0f);

            LineRenderer cornerLine = cornerLines[i];
            cornerLine.SetPosition(0, new Vector3(corner.x + inward.x * armLength.x, corner.y, depth));
            cornerLine.SetPosition(1, new Vector3(corner.x, corner.y, depth));
            cornerLine.SetPosition(2, new Vector3(corner.x, corner.y + inward.y * armLength.y, depth));
        }

        Vector2 inset = size * owner.innerBoxInset;
        Vector2 innerMin = hudMin + inset;
        Vector2 innerMax = hudMax - inset;

        if (innerOutline != null)
        {
            innerOutline.SetPosition(0, new Vector3(innerMin.x, innerMin.y, depth));
            innerOutline.SetPosition(1, new Vector3(innerMin.x, innerMax.y, depth));
            innerOutline.SetPosition(2, new Vector3(innerMax.x, innerMax.y, depth));
            innerOutline.SetPosition(3, new Vector3(innerMax.x, innerMin.y, depth));
        }

        // a small step away from the camera keeps the fill behind the outline
        if (fillQuad != null)
        {
            Vector2 innerCenter = (innerMin + innerMax) * 0.5f;
            Vector2 innerSize = innerMax - innerMin;
            fillQuad.localPosition = new Vector3(innerCenter.x, innerCenter.y, depth + 0.001f);
            fillQuad.localScale = new Vector3(innerSize.x, innerSize.y, 1.0f);
        }
    }

    private static float DistanceToRect(Vector2 point, Vector2 rectMin, Vector2 rectMax)
    {
        float dx = Mathf.Max(rectMin.x - point.x, 0.0f, point.x - rectMax.x);
        float dy = Mathf.Max(rectMin.y - point.y, 0.0f, point.y - rectMax.y);
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    // world-space AABB of the target's active meshes, falling back to its colliders, then to its pivot.
    // Recomputed every frame since the target can move, rotate or animate
    private Bounds GetTargetBounds(Transform trackedTarget)
    {
        Bounds bounds = new Bounds(trackedTarget.position, Vector3.zero);
        bool hasBounds = false;

        foreach (Renderer targetRenderer in targetRenderers)
        {
            if (targetRenderer != null && targetRenderer.enabled && targetRenderer.gameObject.activeInHierarchy)
            {
                if (hasBounds)
                {
                    bounds.Encapsulate(targetRenderer.bounds);
                }
                else
                {
                    bounds = targetRenderer.bounds;
                    hasBounds = true;
                }
            }
        }

        if (hasBounds)
        {
            return bounds;
        }

        foreach (Collider targetCollider in targetColliders)
        {
            if (targetCollider != null && targetCollider.enabled && targetCollider.gameObject.activeInHierarchy)
            {
                if (hasBounds)
                {
                    bounds.Encapsulate(targetCollider.bounds);
                }
                else
                {
                    bounds = targetCollider.bounds;
                    hasBounds = true;
                }
            }
        }

        return bounds;
    }

    public void OnDestroy()
    {
        if (fillMaterial != null)
        {
            Destroy(fillMaterial);
        }

        // the frame and dot aren't children of this object, so they have to go separately
        if (frame != null)
        {
            Destroy(frame);
        }

        if (dot != null)
        {
            Destroy(dot.gameObject);
        }
    }
}
