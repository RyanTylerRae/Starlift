#nullable enable

using UnityEngine;

/// <summary>
/// A warning beacon like a police light: two spot lights pointing opposite ways on a pivot that spins
/// around this transform's up while it's on. Builds its own housing, lights and beam cones - place an
/// empty where the beacon goes, with up pointing out of the mount surface.
/// </summary>
public class RotatingBeacon : MonoBehaviour
{
    public bool startOn = false;

    [Header("Light")]
    public Color color = new Color(1.0f, 0.3f, 0.05f);
    public float degreesPerSecond = 300.0f;
    public float intensity = 60.0f;
    public float range = 40.0f;
    [Range(1.0f, 179.0f)]
    public float spotAngle = 30.0f;
    // tips both lights away from the mount surface, e.g. down at the walls from a ceiling
    [Range(0.0f, 80.0f)]
    public float tiltDegrees = 0.0f;
    public bool castShadows = false;

    [Header("Look")]
    // height of the housing the lights sit in
    public float housingHeight = 0.6f;
    public float housingRadius = 0.35f;
    public Material? housingMaterial;
    // optional visible beam along each light - an additive transparent material works best
    public Material? beamMaterial;
    public float beamLength = 6.0f;
    [Range(0.0f, 1.0f)]
    public float beamOpacity = 0.25f;

    private const int beamSegments = 16;

    private Transform? pivot;
    private readonly Light[] lights = new Light[2];
    private readonly Renderer?[] beams = new Renderer?[2];
    private bool isOn = false;

    private void Start()
    {
        Build();
        SetOn(startOn);
    }

    private void Update()
    {
        if (isOn && pivot != null)
        {
            pivot.Rotate(0.0f, degreesPerSecond * Time.deltaTime, 0.0f, Space.Self);
        }
    }

    public void SetOn(bool on)
    {
        isOn = on;

        foreach (Light beaconLight in lights)
        {
            if (beaconLight != null)
            {
                beaconLight.enabled = on;
            }
        }

        foreach (Renderer? beam in beams)
        {
            if (beam != null)
            {
                beam.enabled = on;
            }
        }
    }

    private void Build()
    {
        GameObject housing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        housing.name = "Housing";
        Destroy(housing.GetComponent<Collider>());
        housing.transform.SetParent(transform, false);
        housing.transform.localPosition = new Vector3(0.0f, housingHeight * 0.5f, 0.0f);
        // the primitive cylinder is 2 units tall
        housing.transform.localScale = new Vector3(housingRadius * 2.0f, housingHeight * 0.5f, housingRadius * 2.0f);
        if (housingMaterial != null)
        {
            housing.GetComponent<Renderer>().sharedMaterial = housingMaterial;
        }

        pivot = new GameObject("Pivot").transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = new Vector3(0.0f, housingHeight * 0.5f, 0.0f);

        Mesh? beamMesh = beamMaterial != null ? BuildBeamMesh() : null;

        for (int i = 0; i < lights.Length; i++)
        {
            GameObject head = new GameObject(i == 0 ? "Front" : "Back");
            head.transform.SetParent(pivot, false);
            head.transform.localRotation = Quaternion.Euler(-tiltDegrees, i * 180.0f, 0.0f);

            Light beaconLight = head.AddComponent<Light>();
            beaconLight.type = LightType.Spot;
            beaconLight.color = color;
            beaconLight.intensity = intensity;
            beaconLight.range = range;
            beaconLight.spotAngle = spotAngle;
            beaconLight.innerSpotAngle = spotAngle * 0.6f;
            beaconLight.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            lights[i] = beaconLight;

            if (beamMesh != null)
            {
                GameObject beam = new GameObject("Beam");
                beam.transform.SetParent(head.transform, false);
                beam.AddComponent<MeshFilter>().sharedMesh = beamMesh;

                MeshRenderer beamRenderer = beam.AddComponent<MeshRenderer>();
                beamRenderer.sharedMaterial = beamMaterial;
                beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                beamRenderer.receiveShadows = false;

                MaterialPropertyBlock block = new MaterialPropertyBlock();
                Color beamColor = color;
                beamColor.a = beamOpacity;
                block.SetColor("_BaseColor", beamColor * beamOpacity);
                beamRenderer.SetPropertyBlock(block);

                beams[i] = beamRenderer;
            }
        }
    }

    // open cone from the light's position along +Z, as wide as the spot
    private Mesh BuildBeamMesh()
    {
        float endRadius = beamLength * Mathf.Tan(spotAngle * 0.5f * Mathf.Deg2Rad);

        Vector3[] vertices = new Vector3[beamSegments + 1];
        int[] triangles = new int[beamSegments * 3];

        vertices[0] = Vector3.zero;
        for (int i = 0; i < beamSegments; i++)
        {
            float angle = i * Mathf.PI * 2.0f / beamSegments;
            vertices[i + 1] = new Vector3(Mathf.Cos(angle) * endRadius, Mathf.Sin(angle) * endRadius, beamLength);

            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = i + 1;
            triangles[i * 3 + 2] = (i + 1) % beamSegments + 1;
        }

        Mesh mesh = new Mesh();
        mesh.name = "BeaconBeam";
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        return mesh;
    }
}
