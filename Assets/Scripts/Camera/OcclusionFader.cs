using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes props see-through while they hide the vampire or an officer from the camera (crates, cars, barriers, walls...).
///
/// A few times a second it sweeps a sphere from the camera to the vampire's chest and to the chest of every live officer
/// near him that is on screen. Every renderer it passes through fades to fadedAlpha (smoothly); once nothing important is
/// behind it any more it fades back and gets its own materials again. Characters, the floor and effects are never faded.
/// Put it on the main camera.
/// </summary>
[DisallowMultipleComponent]
public class OcclusionFader : MonoBehaviour
{
    [Tooltip("How see-through a blocking object gets (0 = invisible, 1 = solid).")]
    [Range(0f, 1f)] public float fadedAlpha = 0.25f;
    [Tooltip("Fade speed (alpha per second).")]
    public float fadeSpeed = 4f;
    [Tooltip("Width of the line of sight that counts as blocking.")]
    public float sightRadius = 0.45f;
    [Tooltip("Officers further than this from the vampire are not checked.")]
    public float officerRange = 26f;
    [Tooltip("Checks per second.")]
    public float checksPerSecond = 10f;
    [Tooltip("Objects whose top is lower than this are floor or rubble and never fade.")]
    public float minHeight = 0.35f;

    class Faded
    {
        public Renderer renderer;
        public Material[] original;
        public Material[] faded;
        public float alpha = 1f;
        public bool wanted;
    }

    readonly Dictionary<Renderer, Faded> faded = new Dictionary<Renderer, Faded>();
    readonly Dictionary<Material, Material> fadedMaterials = new Dictionary<Material, Material>();
    readonly HashSet<Renderer> hitThisCheck = new HashSet<Renderer>();
    readonly List<Renderer> finished = new List<Renderer>();
    readonly List<Renderer> scratch = new List<Renderer>();
    MaterialPropertyBlock block;
    Camera cam;
    VampireController vampire;
    float nextCheck;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    void Awake()
    {
        cam = GetComponent<Camera>();
        block = new MaterialPropertyBlock();
    }

    void OnDisable()
    {
        // put everything back
        foreach (Faded f in faded.Values) Restore(f);
        faded.Clear();
    }

    void OnDestroy()
    {
        foreach (Material m in fadedMaterials.Values) if (m != null) Destroy(m);
        fadedMaterials.Clear();
    }

    void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        if (vampire == null) vampire = FindFirstObjectByType<VampireController>();
        if (cam == null || vampire == null) return;

        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 1f / Mathf.Max(1f, checksPerSecond);
            Check();
        }
        Animate();
    }

    void Check()
    {
        hitThisCheck.Clear();
        Look(ChestOf(vampire.transform, vampire.GetComponent<Collider>()));
        Vector3 v = vampire.transform.position;
        foreach (PoliceAI officer in FindObjectsByType<PoliceAI>(FindObjectsSortMode.None))   // thralls too (their PoliceAI is off)
        {
            if (officer == null || !officer.IsAlive) continue;
            if ((officer.transform.position - v).sqrMagnitude > officerRange * officerRange) continue;
            Vector3 chest = officer.transform.position + Vector3.up * 1.1f;
            Vector3 vp = cam.WorldToViewportPoint(chest);
            if (vp.z <= 0f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f) continue;   // off screen
            Look(chest);
        }

        foreach (Renderer r in hitThisCheck)
        {
            if (!faded.TryGetValue(r, out Faded f))
            {
                f = new Faded { renderer = r, original = r.sharedMaterials };
                f.faded = new Material[f.original.Length];
                for (int i = 0; i < f.original.Length; i++) f.faded[i] = FadedVersion(f.original[i]);
                r.sharedMaterials = f.faded;
                faded[r] = f;
            }
            f.wanted = true;
        }
        foreach (Faded f in faded.Values) if (!hitThisCheck.Contains(f.renderer)) f.wanted = false;
    }

    static Vector3 ChestOf(Transform t, Collider c) => c != null ? c.bounds.center + Vector3.up * c.bounds.extents.y * 0.3f : t.position + Vector3.up * 1.1f;

    void Look(Vector3 target)
    {
        Vector3 from = cam.transform.position;
        Vector3 to = target - from;
        float dist = to.magnitude - sightRadius * 1.5f;   // stop short of the target itself
        if (dist <= 0f) return;
        foreach (RaycastHit h in Physics.SphereCastAll(from, sightRadius, to.normalized, dist, ~0, QueryTriggerInteraction.Ignore))
        {
            Collider c = h.collider;
            if (IsCharacter(c.transform)) continue;
            scratch.Clear();
            c.GetComponentsInChildren(false, scratch);
            if (scratch.Count == 0 && c.transform.parent != null) c.transform.parent.GetComponentsInChildren(false, scratch);
            foreach (Renderer r in scratch)
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer || r is SkinnedMeshRenderer) continue;
                if (!r.enabled || r.bounds.max.y < minHeight) continue;
                if (IsCharacter(r.transform)) continue;
                hitThisCheck.Add(r);
            }
        }
    }

    static bool IsCharacter(Transform t) =>
        t.GetComponentInParent<VampireController>() != null || t.GetComponentInParent<PoliceAI>() != null ||
        t.GetComponentInParent<HumanAI>() != null || t.GetComponentInParent<CellRat>() != null;

    void Animate()
    {
        finished.Clear();
        float step = fadeSpeed * Time.unscaledDeltaTime;
        foreach (Faded f in faded.Values)
        {
            if (f.renderer == null) { finished.Add(f.renderer); continue; }
            f.alpha = Mathf.MoveTowards(f.alpha, f.wanted ? fadedAlpha : 1f, step);
            if (!f.wanted && f.alpha >= 1f) { Restore(f); finished.Add(f.renderer); continue; }
            for (int i = 0; i < f.faded.Length; i++)
            {
                Material m = f.faded[i];
                if (m == null || !m.HasProperty(BaseColorId)) continue;
                Color c = m.GetColor(BaseColorId);
                c.a *= f.alpha;
                f.renderer.GetPropertyBlock(block, i);
                block.SetColor(BaseColorId, c);
                f.renderer.SetPropertyBlock(block, i);
            }
        }
        foreach (Renderer r in finished) faded.Remove(r);
    }

    void Restore(Faded f)
    {
        if (f.renderer == null) return;
        f.renderer.sharedMaterials = f.original;
        for (int i = 0; i < f.original.Length; i++) f.renderer.SetPropertyBlock(null, i);
    }

    /// <summary>A transparent copy of a material (made once and shared).</summary>
    Material FadedVersion(Material source)
    {
        if (source == null) return null;
        if (fadedMaterials.TryGetValue(source, out Material m)) return m;

        string shader = source.shader != null ? source.shader.name : "";
        if (shader.StartsWith("Universal Render Pipeline/Lit") || shader.StartsWith("Universal Render Pipeline/Simple Lit") || shader.StartsWith("Universal Render Pipeline/Complex Lit"))
        {
            m = new Material(source);
        }
        else
        {
            // other shaders (shader graphs, unlit, legacy): a URP Lit stand-in with the same texture and colour
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            Texture tex = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap")
                        : source.HasProperty("_MainTex") ? source.GetTexture("_MainTex")
                        : source.HasProperty("baseColorTexture") ? source.GetTexture("baseColorTexture") : null;
            Color col = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor")
                      : source.HasProperty("_Color") ? source.GetColor("_Color")
                      : source.HasProperty("baseColorFactor") ? source.GetColor("baseColorFactor") : Color.white;
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", col);
            m.SetFloat("_Smoothness", 0.2f);
        }
        m.name = source.name + " (faded)";
        m.SetFloat("_Surface", 1f);   // transparent
        m.SetFloat("_Blend", 0f);     // alpha
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_SrcBlendAlpha", (int)UnityEngine.Rendering.BlendMode.One);
        m.SetInt("_DstBlendAlpha", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        fadedMaterials[source] = m;
        return m;
    }
}
