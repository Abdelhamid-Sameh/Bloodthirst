using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Level 2, Room 2 (Ali): the Throw ability, the vampire's own projectile, the "Bat Fang".
///
/// A bat-winged throwing blade he always carries (his batarang). Nothing is picked up from the room.
/// Locked at first: the squad of three unlocks it (SquadOfThree.onCleared -> Unlock), which shows its HUD button
/// and a LevelToast. Then T throws it toward the mouse: he turns, plays the throw (Sohaila's VampireThrowAnimation,
/// the projectile leaves at its Released moment), the Bat Fang spins out, damages and staggers the first officer or human
/// in its way (their hit reaction plays) and flies back to his hand. Free (no mana), with a short cooldown; each hit
/// gives a little mana like a punch (VampireController.onHit).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(VampireController))]
public class ThrowAbility : MonoBehaviour
{
    [Header("Unlock")]
    [Tooltip("Off until the squad of three is beaten (SquadOfThree.onCleared calls Unlock). On = usable from the start (testing).")]
    public bool unlocked = false;

    [Header("Throw")]
    public Key hotkey = Key.E;
    [Tooltip("Seconds before he can throw again (counted from the release).")]
    public float cooldown = 3f;
    public float damage = 15f;
    [Tooltip("Extra seconds an officer stands dazed after the hit (on top of his hit reaction).")]
    public float staggerSeconds = 0.8f;
    [Tooltip("How far it flies before it turns back (metres).")]
    public float range = 11f;
    public float speed = 17f;
    public float returnSpeed = 22f;
    [Tooltip("How wide it sweeps for targets (metres).")]
    public float hitRadius = 0.35f;
    [Tooltip("Degrees per second it spins.")]
    public float spinSpeed = 1500f;
    [Tooltip("Height it flies at, above his feet.")]
    public float flightHeight = 1.0f;

    [Header("Look and sound")]
    [Tooltip("The Bat Fang (BatFang.prefab). The first child spins.")]
    public GameObject projectilePrefab;
    public Color accent = new Color(0.95f, 0.18f, 0.22f);
    public AudioClip[] throwSounds;
    public AudioClip[] hitSounds;
    public AudioClip wallSound;
    public AudioClip catchSound;

    /// <summary>True once the squad is beaten.</summary>
    public bool IsUnlocked => unlocked;
    public bool InFlight => flying != null;

    VampireController controller;
    VampireThrowAnimation throwAnim;
    Animator animator;
    AudioSource audioSource;
    Camera cam;
    BatFangProjectile flying;
    float cooldownLeft;
    bool windingUp;
    bool aimMode;              // the HUD button was clicked: the next click in the world throws
    CanvasGroup aimPrompt;
    LineRenderer aimLine;      // the beam of chevrons toward the target
    LineRenderer rangeRing;    // how far it reaches
    Transform reticle;         // the crosshair where it will strike
    Material beamMaterial, reticleMaterial;
    GameObject aimRoot;
    Vector3 aimDirection;
    float flashUntil, shakeUntil, popTime = -10f;

    // HUD
    GameObject uiRoot;
    CanvasGroup uiGroup;
    RectTransform buttonRect;
    Vector2 buttonRest;
    /// <summary>For AbilitySelector: the HUD button and where it rests.</summary>
    public RectTransform HudButton => buttonRect;
    public void SetHudRest(Vector2 p) => buttonRest = p;
    Image ringImage, cooldownImage, iconImage;
    TMP_Text cooldownText;

    void Awake()
    {
        controller = GetComponent<VampireController>();
        throwAnim = GetComponent<VampireThrowAnimation>();
        animator = GetComponent<Animator>();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0.6f;
        if (throwAnim != null) throwAnim.Released += Release;
        BuildUI();
        BuildAimHelpers();
    }

    void OnDestroy()
    {
        if (throwAnim != null) throwAnim.Released -= Release;
        if (uiRoot != null) Destroy(uiRoot);
        if (aimRoot != null) Destroy(aimRoot);
        if (flying != null) Destroy(flying.gameObject);
    }

    /// <summary>The squad is beaten: the Bat Fang is his from now on (hook SquadOfThree.onCleared here).</summary>
    [ContextMenu("Unlock now")]
    public void Unlock()
    {
        if (unlocked) return;
        unlocked = true;
        popTime = Time.unscaledTime;
        TutorialCard.Show("NEW ABILITY", "Bat Fang", new[] {
            "A bat-winged blade he throws and catches again.",
            "<b>R</b> selects it, <b>E</b> throws it toward the cursor.",
            "It hits the first enemy in its path, stuns him for a moment and flies back. No mana; " + cooldown.ToString("0") + " s to recover.",
            "It bites through armour from any side." });
    }

    // ------------------------------------------------------------------ input

    void Update()
    {
        if (cam == null) cam = Camera.main;
        if (Time.timeScale > 0f) cooldownLeft = Mathf.Max(0f, cooldownLeft - Time.deltaTime);
        UpdateUI();

        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (!unlocked || GameState.Paused || IntroCutscene.Playing || controller.IsDead || controller.IsBusy)
        {
            if (aimMode) CancelAim();
            return;
        }

        if (aimMode)
        {
            UpdateAimLine();
            // Esc, right-click or the key again cancel (as with the other abilities)
            if ((kb != null && (kb.escapeKey.wasPressedThisFrame || kb[hotkey].wasPressedThisFrame)) || (mouse != null && mouse.rightButton.wasPressedThisFrame)) { CancelAim(); AbilitySelector.ConsumeUse(); return; }
            // a click on the world (not on the HUD) throws there
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !PointerOverUI()) { CancelAim(); TryThrow(); }
            return;
        }

        if (kb != null && kb[hotkey].wasPressedThisFrame && AbilitySelector.IsSelected(this) && !AbilitySelector.UseConsumed) { AbilitySelector.ConsumeUse(); TryThrow(); }
    }

    void LateUpdate()
    {
        // hold his facing toward the aim while he winds up (the controller would turn him back to the cursor / his run)
        if (windingUp && aimDirection.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(aimDirection);
    }

    /// <summary>Throws now if he can (also what the HUD button does).</summary>
    public void TryThrow()
    {
        if (!unlocked) return;
        bool ready = cooldownLeft <= 0f && flying == null && !windingUp;
        bool free = !controller.IsDead && !controller.IsBusy && !controller.AbilityAiming;
        if (!ready || !free)
        {
            flashUntil = shakeUntil = Time.unscaledTime + 0.35f;   // red ring and a shake: not now
            return;
        }

        aimDirection = AimDirection();
        windingUp = true;
        transform.rotation = Quaternion.LookRotation(aimDirection);
        if (throwAnim == null || !throwAnim.Play()) Release();   // no animation: it leaves his hand at once
    }

    Vector3? aimOverride;

    /// <summary>Throws at a world point instead of the mouse (tests, cutscenes).</summary>
    public void ThrowAt(Vector3 worldPoint)
    {
        aimOverride = worldPoint;
        TryThrow();
        if (!windingUp) aimOverride = null;
    }

    Vector3 AimDirection()
    {
        if (aimOverride.HasValue) { Vector3 o = aimOverride.Value - transform.position; o.y = 0f; if (o.sqrMagnitude > 0.001f) return o.normalized; }
        Vector3 dir = transform.forward;
        if (cam != null && Mouse.current != null)
        {
            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            Plane plane = new Plane(Vector3.up, transform.position + Vector3.up * flightHeight);
            if (plane.Raycast(ray, out float d)) dir = ray.GetPoint(d) - transform.position;
        }
        dir.y = 0f;
        return dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
    }

    /// <summary>His hand lets go (VampireThrowAnimation.Released): the Bat Fang flies.</summary>
    void Release()
    {
        if (!windingUp) return;   // the throw animation was played by someone else (e.g. a tester)
        windingUp = false;
        if (controller.IsDead) return;

        aimDirection = AimDirection();   // re-aim at the release, the cursor may have moved
        transform.rotation = Quaternion.LookRotation(aimDirection);
        Vector3 from = HandPoint();
        from.y = transform.position.y + flightHeight;
        from += aimDirection * 0.35f;

        GameObject go = projectilePrefab != null ? Instantiate(projectilePrefab, from, Quaternion.identity) : BuildFallbackProjectile(from);
        flying = go.GetComponent<BatFangProjectile>();
        if (flying == null) flying = go.AddComponent<BatFangProjectile>();
        flying.Launch(this, aimDirection);
        aimOverride = null;

        cooldownLeft = cooldown;
        PlayOne(throwSounds, 0.9f);
    }

    Vector3 HandPoint()
    {
        Transform hand = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        return hand != null ? hand.position : transform.position + transform.forward * 0.3f;
    }

    /// <summary>Where the returning Bat Fang aims (his chest, a little to the throwing side).</summary>
    public Vector3 CatchPoint => transform.position + Vector3.up * flightHeight + transform.right * 0.2f;

    // ------------------------------------------------------------------ called by the projectile

    public void OnHitTarget(GameObject victim, Vector3 point)
    {
        PlayOne(hitSounds, 1f);
        Sparks(point, new Color(0.75f, 0.03f, 0.06f), 18);
        controller.onHit.Invoke(victim);   // counts as a blow: a little mana, like a punch
    }

    public void OnHitWall(Vector3 point)
    {
        if (wallSound != null) { audioSource.pitch = Random.Range(1.2f, 1.4f); audioSource.PlayOneShot(wallSound, 0.6f); }
        Sparks(point, new Color(1f, 0.7f, 0.35f), 12);
    }

    public void OnCaught(BatFangProjectile projectile)
    {
        if (projectile == flying) flying = null;
        if (catchSound != null) { audioSource.pitch = Random.Range(1.3f, 1.5f); audioSource.PlayOneShot(catchSound, 0.35f); }
        Destroy(projectile.gameObject);
    }

    void PlayOne(AudioClip[] clips, float volume)
    {
        if (clips == null || clips.Length == 0) return;
        AudioClip c = clips[Random.Range(0, clips.Length)];
        if (c == null) return;
        audioSource.pitch = Random.Range(0.95f, 1.08f);
        audioSource.PlayOneShot(c, volume);
    }

    // a quick burst of sparks or blood where it strikes
    static Material sparkMaterial;

    void Sparks(Vector3 at, Color color, int count)
    {
        var go = new GameObject("BatFangImpact");
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
        main.startColor = color;
        main.gravityModifier = 1.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.05f;
        if (sparkMaterial == null) sparkMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = ThrallAbility.MakeBlobTexture(32) };
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparkMaterial;
        ps.Play();
    }

    GameObject BuildFallbackProjectile(Vector3 at)
    {
        var go = new GameObject("BatFang");
        go.transform.position = at;
        var model = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(model.GetComponent<Collider>());
        model.transform.SetParent(go.transform, false);
        model.transform.localScale = new Vector3(0.45f, 0.03f, 0.2f);
        return go;
    }

    // ------------------------------------------------------------------ HUD

    void BuildUI()
    {
        uiRoot = new GameObject("ThrowAbilityUI");
        Canvas canvas = uiRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 11;
        CanvasScaler scaler = uiRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        uiRoot.AddComponent<GraphicRaycaster>();
        uiGroup = uiRoot.AddComponent<CanvasGroup>();
        uiGroup.alpha = 0f;
        uiGroup.blocksRaycasts = false;

        Sprite disc = ThrallAbility.MakeCircleSprite(256, 0.5f, 0f);
        Sprite ring = ThrallAbility.MakeCircleSprite(256, 0.5f, 0.455f);

        GameObject button = ThrallAbility.NewUI("BatFangButton", uiRoot.transform);
        buttonRect = button.GetComponent<RectTransform>();
        buttonRect.anchorMin = buttonRect.anchorMax = buttonRect.pivot = new Vector2(1f, 0f);
        buttonRect.anchoredPosition = buttonRest = AbilityHUD.SlotPosition(3);
        buttonRect.sizeDelta = new Vector2(124f, 124f);
        buttonRect.localScale = Vector3.one * AbilityHUD.ButtonScale;
        Image bg = button.AddComponent<Image>();
        bg.sprite = disc;
        bg.color = new Color(0.05f, 0.04f, 0.09f, 0.92f);
        Button btn = button.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(ToggleAim);   // clicking the button aims; it never throws toward the button itself

        ringImage = ThrallAbility.AddChildImage(button.transform, "Ring", ring, accent, new Vector2(124f, 124f));
        iconImage = ThrallAbility.AddChildImage(button.transform, "Icon", MakeIcon(128), Color.white, new Vector2(92f, 92f));
        cooldownImage = ThrallAbility.AddChildImage(button.transform, "Cooldown", disc, new Color(0f, 0f, 0f, 0.7f), new Vector2(118f, 118f));
        cooldownImage.type = Image.Type.Filled;
        cooldownImage.fillMethod = Image.FillMethod.Radial360;
        cooldownImage.fillOrigin = (int)Image.Origin360.Top;
        cooldownImage.fillAmount = 0f;
        cooldownText = ThrallAbility.MakeText(button.transform, "CooldownText", "", 42, Color.white, TextAlignmentOptions.Center,
                                              new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 60f), 0f);

        GameObject cap = ThrallAbility.AddChildImage(button.transform, "KeyCap", disc, new Color(0.10f, 0.08f, 0.16f, 1f), new Vector2(40f, 40f)).gameObject;
        RectTransform crt = cap.GetComponent<RectTransform>();
        crt.anchorMin = crt.anchorMax = new Vector2(0f, 0f);
        crt.anchoredPosition = new Vector2(12f, 12f);
        ThrallAbility.AddChildImage(cap.transform, "KeyCapRing", ring, accent, new Vector2(40f, 40f));
        ThrallAbility.MakeText(cap.transform, "KeyText", AbilityHUD.KeyLabel(hotkey), 24, Color.white, TextAlignmentOptions.Center,
                               new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f), 0f);
    }

    /// <summary>The HUD button: start aiming (the next click in the world throws), or stop aiming.</summary>
    public void ToggleAim()
    {
        if (aimMode) { CancelAim(); return; }
        if (!unlocked || controller.IsDead || controller.IsBusy || controller.AbilityAiming || GameState.Paused) return;
        if (cooldownLeft > 0f || flying != null || windingUp) { flashUntil = shakeUntil = Time.unscaledTime + 0.35f; return; }
        aimMode = true;
        controller.AbilityAiming = true;   // no bite or punch on that click
        if (aimRoot != null) aimRoot.SetActive(true);
        UpdateAimLine();
    }

    void CancelAim()
    {
        if (!aimMode) return;
        aimMode = false;
        controller.AbilityAiming = false;
        if (aimRoot != null) aimRoot.SetActive(false);
    }

    static bool PointerOverUI() => UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();

    // a red line along the ground showing where it will fly (and how far)
    // The target beam: chevrons stream from his hand toward the cursor (any direction) and stop where the Bat Fang
    // would strike; the reticle sits there, and locks onto an officer or human in the way (bright, around his feet).
    void UpdateAimLine()
    {
        if (aimLine == null) return;
        Vector3 dir = AimDirection();
        Vector3 origin = transform.position + Vector3.up * flightHeight + dir * 0.35f;

        float reach = range;
        Transform locked = null;
        foreach (RaycastHit h in SortedHits(origin, dir))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform)) continue;
            PoliceAI officer = h.collider.GetComponentInParent<PoliceAI>();
            HumanAI human = officer == null ? h.collider.GetComponentInParent<HumanAI>() : null;
            if (officer != null && !officer.CanBeHit) continue;
            if (human != null && !human.CanBeHit) continue;
            reach = h.distance;
            if (officer != null) locked = officer.transform;
            else if (human != null) locked = human.transform;
            break;
        }

        float time = Time.unscaledTime;
        float ground = transform.position.y + 0.06f;
        Vector3 start = new Vector3(origin.x, ground, origin.z);
        Vector3 end = start + dir * Mathf.Max(0.3f, reach);

        // the beam: brighter when it has a target, chevrons running outward
        aimLine.SetPosition(0, start);
        aimLine.SetPosition(1, end);
        float length = Vector3.Distance(start, end);
        beamMaterial.SetTextureScale("_BaseMap", new Vector2(length / 0.7f, 1f));
        beamMaterial.SetTextureOffset("_BaseMap", new Vector2(-time * 2.2f, 0f));
        Color hot = locked != null ? Color.Lerp(accent, Color.white, 0.25f) : accent;
        beamMaterial.SetColor("_BaseColor", new Color(hot.r, hot.g, hot.b, locked != null ? 0.95f : 0.7f));
        aimLine.widthMultiplier = locked != null ? 0.62f : 0.5f;

        // the reticle: on the target's feet when locked, otherwise where the throw ends
        Vector3 at = locked != null ? new Vector3(locked.position.x, ground + 0.01f, locked.position.z) : end;
        reticle.position = at;
        reticle.rotation = Quaternion.Euler(90f, time * (locked != null ? 140f : 60f), 0f);
        float size = locked != null ? 1.6f + 0.15f * Mathf.Sin(time * 9f) : 1.0f;
        reticle.localScale = Vector3.one * size;
        reticleMaterial.color = locked != null ? new Color(1f, 0.22f, 0.25f, 1f) : new Color(accent.r, accent.g, accent.b, 0.7f);

        // the reach: a faint ring around him
        Vector3 c = transform.position;
        for (int i = 0; i < rangeRing.positionCount; i++)
        {
            float a = i / (float)rangeRing.positionCount * Mathf.PI * 2f;
            rangeRing.SetPosition(i, new Vector3(c.x + Mathf.Cos(a) * range, ground, c.z + Mathf.Sin(a) * range));
        }
        float pulse = 0.16f + 0.06f * Mathf.Sin(time * 3f);
        rangeRing.startColor = rangeRing.endColor = new Color(accent.r, accent.g, accent.b, pulse);
    }

    RaycastHit[] SortedHits(Vector3 origin, Vector3 dir)
    {
        RaycastHit[] hits = Physics.SphereCastAll(origin, hitRadius, dir, range, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        return hits;
    }

    void BuildAimHelpers()
    {
        aimPrompt = AbilityHUD.BuildAimPrompt(uiRoot.transform, accent, "BAT FANG", "Aim anywhere, click to throw", "Throw", hotkey);
        aimRoot = new GameObject("BatFangAim");
        Shader sprite = Shader.Find("Sprites/Default");

        // beam of chevrons (tiled along the line, scrolled outward)
        // URP Unlit (transparent): unlike Sprites/Default it honours tiling and offset, so the chevrons can repeat and run
        beamMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        beamMaterial.SetTexture("_BaseMap", MakeChevronTexture());
        beamMaterial.SetFloat("_Surface", 1f);
        beamMaterial.SetFloat("_Blend", 0f);
        beamMaterial.SetOverrideTag("RenderType", "Transparent");
        beamMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        beamMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        beamMaterial.SetInt("_ZWrite", 0);
        beamMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        beamMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        var beam = new GameObject("Beam");
        beam.transform.SetParent(aimRoot.transform, false);
        aimLine = beam.AddComponent<LineRenderer>();
        aimLine.useWorldSpace = true;
        aimLine.positionCount = 2;
        aimLine.alignment = LineAlignment.TransformZ;   // lies flat on the ground
        beam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        aimLine.textureMode = LineTextureMode.Stretch;
        aimLine.sharedMaterial = beamMaterial;
        aimLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        aimLine.receiveShadows = false;

        // reticle: a flat quad with a generated crosshair
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Reticle";
        Destroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(aimRoot.transform, false);
        reticleMaterial = new Material(sprite) { mainTexture = MakeReticleTexture(256) };
        var qr = quad.GetComponent<MeshRenderer>();
        qr.sharedMaterial = reticleMaterial;
        qr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        qr.receiveShadows = false;
        reticle = quad.transform;

        // range ring
        var ring = new GameObject("Range");
        ring.transform.SetParent(aimRoot.transform, false);
        rangeRing = ring.AddComponent<LineRenderer>();
        rangeRing.useWorldSpace = true;
        rangeRing.loop = true;
        rangeRing.positionCount = 72;
        rangeRing.widthMultiplier = 0.06f;
        rangeRing.sharedMaterial = new Material(sprite);
        rangeRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rangeRing.receiveShadows = false;

        aimRoot.SetActive(false);
    }

    // ">" chevrons, white with soft edges (tinted by the line colour); the line's length runs along u
    static Texture2D MakeChevronTexture()
    {
        const int w = 64, h = 64;
        Texture2D tex = ThrallAbility.NewTexture(w, h);
        tex.wrapMode = TextureWrapMode.Repeat;
        Color32[] px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                float tip = 0.62f - 0.42f * Mathf.Abs(v * 2f - 1f);   // the chevron's centreline
                float d = Mathf.Abs(u - tip);
                float a = Mathf.Clamp01((0.17f - d) / 0.05f);
                a *= Mathf.Clamp01((1f - Mathf.Abs(v * 2f - 1f)) / 0.12f);   // soft at the edges of the beam
                float glow = Mathf.Clamp01((0.3f - d) / 0.3f) * 0.25f;
                a = Mathf.Max(a, glow);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    // a crosshair: an outer ring broken in four, four inward ticks and a small centre dot
    static Texture2D MakeReticleTexture(int size)
    {
        Texture2D tex = ThrallAbility.NewTexture(size, size);
        Color32[] px = new Color32[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half, dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                float gapAngle = Mathf.Abs(Mathf.DeltaAngle(ang, Mathf.Round(ang / 90f) * 90f));   // 0 on the axes
                float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.86f) / 0.075f) * (gapAngle > 12f ? 1f : 0f);
                float inner = Mathf.Clamp01(1f - Mathf.Abs(r - 0.6f) / 0.025f) * 0.55f;
                bool onAxis = Mathf.Abs(dx) < 0.035f || Mathf.Abs(dy) < 0.035f;
                float ticks = onAxis && r > 0.66f && r < 0.98f ? 1f : 0f;
                float dot = Mathf.Clamp01(1f - r / 0.07f);
                float a = Mathf.Max(Mathf.Max(ring, inner), Mathf.Max(ticks, dot));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    void UpdateUI()
    {
        if (uiGroup == null) return;
        if (aimPrompt != null) aimPrompt.alpha = Mathf.MoveTowards(aimPrompt.alpha, aimMode ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        bool show = unlocked && !GameState.Paused && !IntroCutscene.Playing;
        uiGroup.alpha = Mathf.MoveTowards(uiGroup.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 3f);
        uiGroup.blocksRaycasts = show;

        bool cooling = cooldownLeft > 0f || flying != null;
        cooldownImage.fillAmount = flying != null ? 1f : cooldown > 0f ? cooldownLeft / cooldown : 0f;
        cooldownText.text = cooldownLeft > 0f && flying == null ? Mathf.CeilToInt(cooldownLeft).ToString() : "";

        // a little pop when it is unlocked
        float since = Time.unscaledTime - popTime;
        float pop = since < 0.6f ? 1f + 0.35f * Mathf.Sin(since / 0.6f * Mathf.PI) : 1f;
        buttonRect.localScale = Vector3.one * AbilityHUD.ButtonScale * pop;
        buttonRect.anchoredPosition = buttonRest + AbilityHUD.Shake(shakeUntil);

        Color ringColor = accent;
        if (cooling || controller.IsDead) ringColor = new Color(0.4f, 0.38f, 0.45f, 1f);
        if (since < 1.2f) ringColor = Color.Lerp(Color.white, accent, since / 1.2f);
        if (Time.unscaledTime < flashUntil) ringColor = new Color(1f, 0.2f, 0.25f, 1f);
        ringImage.color = ringColor;
        iconImage.color = cooling ? new Color(0.55f, 0.55f, 0.6f, 0.9f) : Color.white;
    }

    // The icon: the Bat Fang's silhouette in dark steel with a red edge, slightly tilted as if thrown.
    static readonly Vector2[] Half = {
        new Vector2(0f, 0.10f), new Vector2(0.045f, 0.10f), new Vector2(0.075f, 0.24f), new Vector2(0.115f, 0.085f),
        new Vector2(0.24f, 0.11f), new Vector2(0.50f, 0.26f), new Vector2(0.47f, 0.07f), new Vector2(0.43f, -0.01f),
        new Vector2(0.36f, 0.03f), new Vector2(0.30f, -0.10f), new Vector2(0.21f, -0.04f), new Vector2(0.13f, -0.17f),
        new Vector2(0.06f, -0.08f), new Vector2(0f, -0.20f) };

    static bool InBat(Vector2 p)
    {
        // mirror to the right half, then even-odd test against the closed half outline (x = 0 closes it)
        p.x = Mathf.Abs(p.x);
        bool inside = false;
        for (int i = 0, j = Half.Length - 1; i < Half.Length; j = i++)
        {
            Vector2 a = Half[i], b = Half[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
        }
        return inside;
    }

    static Sprite MakeIcon(int size)
    {
        Texture2D tex = ThrallAbility.NewTexture(size, size);
        Color32[] px = new Color32[size * size];
        float tilt = -18f * Mathf.Deg2Rad, cs = Mathf.Cos(tilt), sn = Mathf.Sin(tilt);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int inside = 0, rim = 0;
                for (int sy = 0; sy < 3; sy++)
                    for (int sx = 0; sx < 3; sx++)
                    {
                        float u = (x + (sx + 0.5f) / 3f) / size - 0.5f, v = (y + (sy + 0.5f) / 3f) / size - 0.5f;
                        Vector2 p = new Vector2(u * cs - v * sn, u * sn + v * cs) * 1.15f;
                        if (InBat(p)) inside++;
                        else if (InBat(p * 0.93f)) rim++;   // a thin band just outside: the glowing edge
                    }
                float body = inside / 9f, edge = rim / 9f;
                float vv = (float)y / size;
                Color steel = Color.Lerp(new Color(0.16f, 0.15f, 0.2f), new Color(0.42f, 0.40f, 0.5f), vv);
                Color red = new Color(1f, 0.16f, 0.2f);
                Color c = body > 0f ? steel : red;
                float a = Mathf.Max(body, edge);
                px[y * size + x] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(Mathf.Clamp01(a) * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
