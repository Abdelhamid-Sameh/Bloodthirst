using UnityEngine;

/// <summary>
/// Makes an Interactable easy to spot from across the room: a softly pulsing light over it and a glowing ring on the
/// floor under it, both gone once it has been used (Interactable.Used). Put it on the same object as the Interactable.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class InteractHint : MonoBehaviour
{
    public Color color = new Color(1f, 0.62f, 0.2f);
    [Tooltip("Where the light hangs, above this object.")]
    public float lightHeight = 1.6f;
    public float lightIntensity = 3f;
    public float lightRange = 3.5f;
    [Tooltip("Ring radius on the floor (metres).")]
    public float ringRadius = 0.8f;
    public float pulseSpeed = 2.5f;

    Interactable interactable;
    Light glow;
    MeshRenderer ring;
    Material ringMaterial;

    void Awake()
    {
        interactable = GetComponent<Interactable>();

        glow = new GameObject("HintLight").AddComponent<Light>();
        glow.transform.SetParent(transform, false);
        glow.transform.position = transform.position + Vector3.up * lightHeight;
        glow.type = LightType.Point;
        glow.color = color;
        glow.range = lightRange;
        glow.shadows = LightShadows.None;

        var r = new GameObject("HintRing");
        r.transform.SetParent(transform, false);
        r.transform.position = new Vector3(transform.position.x, FloorY() + 0.03f, transform.position.z);
        r.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        r.AddComponent<MeshFilter>().sharedMesh = Quad();
        ring = r.AddComponent<MeshRenderer>();
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        ringMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = RingTexture(128) };
        ring.sharedMaterial = ringMaterial;
        Vector3 s = transform.lossyScale;
        r.transform.localScale = new Vector3(ringRadius * 2f / Mathf.Max(0.001f, s.x), ringRadius * 2f / Mathf.Max(0.001f, s.z), 1f);
    }

    float FloorY()
    {
        return Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point.y : transform.position.y;
    }

    void Update()
    {
        bool on = !interactable.Used && interactable.isActiveAndEnabled;
        glow.enabled = ring.enabled = on;
        if (!on) return;
        float p = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
        glow.intensity = lightIntensity * (0.45f + 0.55f * p);
        Color c = color; c.a = 0.35f + 0.5f * p;
        ringMaterial.color = c;
    }

    static Mesh quad;
    static Mesh Quad()
    {
        if (quad != null) return quad;
        quad = new Mesh { name = "HintQuad" };
        quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
        quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        quad.triangles = new[] { 0, 2, 1, 2, 3, 1, 0, 1, 2, 2, 1, 3 };   // both sides
        quad.RecalculateNormals();
        return quad;
    }

    // a soft ring, bright near the edge with a faint fill inside
    static Texture2D RingTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.78f) / 0.16f) + 0.18f * Mathf.Clamp01(1f - d / 0.78f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }
}
