using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Level 2, Room 4 (Ali): the Turning. The serum H-7 has failed in him, and what it held back breaks out all at once.
///
/// Used once, at the start of Room 4, and never again: it turns everybody in the street, civilians and the police line,
/// into his silent followers (Sohaila's CrowdFollower), who walk with him to the castle.
/// StreetBroadcast.Awaken starts it when the news picture dies: a pool of blood-red shadow (the Shadow Bite's creeping pool)
/// spreads under him with his heartbeat, the card explains it,
/// then he must hold E. While E is held he gathers the power (the "Turning" animation, Mixamo's Standing 2H Magic Area
/// Attack); letting go early lets it fade. When it is full, his hands come down: a red shockwave sweeps the street,
/// everyone it reaches is turned as it passes them, the pool bursts outward and fades, and the police sirens die.
/// He stays locked (no damage, no other ability) from the broadcast to the end of the animation: the police only shout.
/// If he dies later and gets up in Room 4, the checkpoint frees the followers; they are turned again at once, quietly.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(VampireController))]
public class TurningAbility : MonoBehaviour
{
    public static TurningAbility Instance { get; private set; }

    [Header("The Turning")]
    public Key hotkey = Key.E;
    [Tooltip("Seconds E must be held. The animation is timed so his hands come down at the end of the hold.")]
    public float chargeTime = 1.5f;
    [Tooltip("The Animator state that plays the Turning animation (VampireGameplay.controller).")]
    public string animationState = "Turning";
    [Tooltip("Where in the animation the power is released (0..1 of the clip): the moment the hands come down.")]
    [Range(0.1f, 0.95f)] public float releaseAt = 0.5f;
    [Tooltip("Everyone this close is turned (metres). Large: the whole city answers him.")]
    public float radius = 400f;
    [Tooltip("How fast the shockwave travels (metres per second); people are turned as it reaches them.")]
    public float waveSpeed = 32f;
    [Tooltip("The farthest people are turned no later than this (seconds after the release).")]
    public float maxWaveDelay = 2.5f;
    [Tooltip("How far the visible ring spreads before it fades (metres).")]
    public float ringRadius = 45f;
    public Color accent = new Color(0.85f, 0.05f, 0.08f);

    [Header("Look and sound")]
    [Tooltip("The pool's colour (the Shadow Bite's is violet, the Blood Leap's red).")]
    public Color poolGlow = new Color(0.85f, 0.06f, 0.08f);
    [Tooltip("How wide the pool spreads under him while the power waits (metres), and while he gathers it.")]
    public float poolRadius = 3.5f;
    public float poolRadiusCharged = 6.5f;
    public AudioClip heartbeat;
    [Tooltip("turning_charge: rises while E is held.")]
    public AudioClip chargeSound;
    [Tooltip("turning_release: the boom when his hands come down.")]
    public AudioClip releaseSound;
    [Tooltip("turned_whisper: plays on each person as the wave reaches them.")]
    public AudioClip turnedSound;
    [Tooltip("Optional: police line sirens that die after the Turning (StandoffLine's are used if empty).")]
    public AudioSource[] sirens;
    [Tooltip("Testing only: acts as if E were held.")]
    [HideInInspector] public bool holdForTesting;

    /// <summary>True once the power has woken (the prompt is up or it was used).</summary>
    public bool IsAwake { get; private set; }
    /// <summary>True once he has used it: everybody follows him.</summary>
    public bool Used { get; private set; }

    VampireController controller;
    Animator animator;
    AudioSource chargeSource, oneShots;
    GameObject pool, pool2;
    Material poolMat, pool2Mat;
    AudioSource heart;
    float poolSize, poolTarget, poolAlpha = 1f;
    CanvasGroup prompt;
    Image promptFill;
    Light glow;
    ParticleSystem gather;
    static Material ringMaterial, burstMaterial;

    static readonly int SpeedHash = Animator.StringToHash("Speed");

    void Awake()
    {
        Instance = this;
        controller = GetComponent<VampireController>();
        animator = GetComponent<Animator>();
        chargeSource = gameObject.AddComponent<AudioSource>();
        chargeSource.playOnAwake = false;
        chargeSource.loop = false;
        chargeSource.spatialBlend = 0f;
        oneShots = gameObject.AddComponent<AudioSource>();
        oneShots.playOnAwake = false;
        oneShots.spatialBlend = 0f;
    }

    void OnEnable() { if (controller != null) controller.onRespawn.AddListener(OnRespawn); }
    void OnDisable() { if (controller != null) controller.onRespawn.RemoveListener(OnRespawn); }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (prompt != null) Destroy(prompt.gameObject);
    }

    /// <summary>The news picture has died: the power wakes and waits for E. (StreetBroadcast calls this.)</summary>
    [ContextMenu("Awaken now")]
    public void Awaken()
    {
        if (IsAwake) return;
        IsAwake = true;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        if (!controller.IsBusy) controller.BeginAbility();
        BuildPool();
        poolTarget = poolRadius;
        yield return new WaitForSecondsRealtime(1.8f);

        TutorialCard.Show("NEW ABILITY", "The Turning", new[] {
            "The serum failed. His power has woken.",
            "<b>Hold " + AbilityHUD.KeyLabel(hotkey) + "</b> to turn everyone in the street into his followers.",
            "It happens only once." });
        // the card pauses the game while it is open
        for (float t = 0f; t < 1.5f && !GameState.Paused; t += Time.unscaledDeltaTime) yield return null;
        while (GameState.Paused) yield return null;

        BuildPrompt();
        BuildGather();
        float charge = 0f;
        bool animating = false;
        float clipLength = ClipLength();
        while (charge < 1f)
        {
            if (!controller.IsBusy) controller.BeginAbility();   // the police only shout: he stays out of the fight until it is done
            bool held = !GameState.Paused && (holdForTesting || (Keyboard.current != null && Keyboard.current[hotkey].isPressed));
            if (held)
            {
                if (!animating)
                {
                    animating = true;
                    if (animator != null && clipLength > 0f)
                    {
                        animator.SetFloat(SpeedHash, 0f);
                        animator.speed = (releaseAt * clipLength) / chargeTime;   // the hands come down as the hold completes
                        animator.CrossFadeInFixedTime(animationState, 0.15f, 0, 0f);
                    }
                    if (chargeSound != null) { chargeSource.clip = chargeSound; chargeSource.time = 0f; chargeSource.Play(); }
                }
                charge = Mathf.Min(1f, charge + Time.deltaTime / chargeTime);
            }
            else if (charge > 0f)
            {
                charge = Mathf.Max(0f, charge - Time.deltaTime * 2f / chargeTime);
                if (animating && charge <= 0f)
                {
                    animating = false;
                    if (animator != null) { animator.speed = 1f; animator.CrossFadeInFixedTime("Idle", 0.25f, 0); }
                    chargeSource.Stop();
                }
            }
            chargeSource.volume = Mathf.Clamp01(charge * 1.3f);
            poolTarget = Mathf.Lerp(poolRadius, poolRadiusCharged, charge);
            if (heart != null) heart.pitch = Mathf.Lerp(1f, 1.7f, charge);
            promptFill.fillAmount = charge;
            prompt.alpha = Mathf.MoveTowards(prompt.alpha, GameState.Paused ? 0f : 1f, Time.unscaledDeltaTime * 4f);
            glow.intensity = 14f * charge;
            var em = gather.emission;
            em.rateOverTime = 70f * charge;
            yield return null;
        }

        // the release
        Used = true;
        prompt.alpha = 0f;
        var gem = gather.emission;
        gem.rateOverTime = 0f;
        chargeSource.Stop();
        if (releaseSound != null) oneShots.PlayOneShot(releaseSound, 1f);
        StartCoroutine(PoolBurst());
        StartCoroutine(Shockwave(transform.position));
        StartCoroutine(Flash());
        int turned = TurnEveryone(transform.position, true);
        StartCoroutine(SilenceSirens());

        // the rest of the animation at normal speed, then he is free
        if (animator != null) animator.speed = 1f;
        float rest = clipLength > 0f ? (1f - releaseAt) * clipLength : 1f;
        yield return new WaitForSeconds(Mathf.Max(0.5f, rest - 0.2f));
        LevelToast.Show("They're yours now", turned > 0 ? turned + " follow him" : "", 2.8f);
        controller.EndAbility();
        Destroy(prompt.gameObject, 0.1f);
        Destroy(gather.gameObject, 3f);
    }

    float ClipLength()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return 0f;
        foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips)
            if (c != null && c.name == animationState) return c.length;
        return 0f;
    }

    // ------------------------------------------------------------------ turning people

    /// <summary>
    /// Turns every living human and officer within the radius who can walk to him. With the wave, each is turned when the
    /// ring reaches him (nearest first, so the nearest stand nearest in the crowd); without it, all at once.
    /// </summary>
    int TurnEveryone(Vector3 centre, bool withWave)
    {
        var people = new List<GameObject>();
        if (StandoffLine.Instance != null)
            foreach (PoliceAI o in StandoffLine.Instance.Officers) if (o != null && o.CanBeHit) people.Add(o.gameObject);   // the line, even behind its cars
        foreach (HumanAI h in FindObjectsByType<HumanAI>(FindObjectsSortMode.None))
            if (h.CanBeBitten && Flat(h.transform.position - centre) <= radius && !people.Contains(h.gameObject) && CrowdFollower.CanWalkTo(h.transform.position, centre)) people.Add(h.gameObject);
        foreach (PoliceAI p in FindObjectsByType<PoliceAI>(FindObjectsSortMode.None))
            if (p.CanBeHit && Flat(p.transform.position - centre) <= radius && !people.Contains(p.gameObject) && CrowdFollower.CanWalkTo(p.transform.position, centre)) people.Add(p.gameObject);
        people.Sort((a, b) => Flat(a.transform.position - centre).CompareTo(Flat(b.transform.position - centre)));

        if (!withWave)
        {
            foreach (GameObject g in people) CrowdFollower.Recruit(g);
            return people.Count;
        }
        StartCoroutine(TurnAsTheWavePasses(people, centre));
        return people.Count;
    }

    IEnumerator TurnAsTheWavePasses(List<GameObject> people, Vector3 centre)
    {
        float start = Time.time;
        foreach (GameObject g in people)
        {
            if (g == null) continue;
            float due = Mathf.Min(Flat(g.transform.position - centre) / Mathf.Max(1f, waveSpeed), maxWaveDelay);
            while (Time.time - start < due) yield return null;
            if (CrowdFollower.Recruit(g) != null)
            {
                Burst(g.transform.position + Vector3.up * 1.2f);
                if (turnedSound != null) AudioSource.PlayClipAtPoint(turnedSound, g.transform.position, 0.8f);
            }
        }
    }

    void OnRespawn()
    {
        // a checkpoint in Room 4 put the world back and freed them: they are his again, no show this time
        if (!Used) return;
        RoomCheckpoint cp = RoomCheckpoint.Current;
        if (cp == null || cp.stage < Level2Director.Stage.Streets) return;
        StartCoroutine(ReturnFollowers());
    }

    IEnumerator ReturnFollowers()
    {
        yield return new WaitForSeconds(0.2f);   // after CheckpointState has restored everyone
        TurnEveryone(transform.position, false);
        foreach (AudioSource s in Sirens()) if (s != null) s.Stop();
    }

    IEnumerator SilenceSirens()
    {
        var list = Sirens();
        var from = new List<float>();
        foreach (AudioSource s in list) from.Add(s != null ? s.volume : 0f);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 2.5f)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] != null) list[i].volume = Mathf.Lerp(from[i], 0f, t);
            yield return null;
        }
        for (int i = 0; i < list.Count; i++) if (list[i] != null) { list[i].Stop(); list[i].volume = from[i]; }
    }

    List<AudioSource> Sirens()
    {
        var list = new List<AudioSource>();
        if (sirens != null && sirens.Length > 0) list.AddRange(sirens);
        else if (StandoffLine.Instance != null && StandoffLine.Instance.sirens != null) list.AddRange(StandoffLine.Instance.sirens);
        return list;
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    // ------------------------------------------------------------------ effects


    // ------------------------------------------------------------------ the pool (the Shadow Bite's look, in blood red)

    void BuildPool()
    {
        Shader sprite = Shader.Find("Sprites/Default");
        pool = MakeDisc("TurningPool", sprite, ThrallAbility.MakeShadowPoolTexture(384, 11f, poolGlow), out poolMat);
        pool2 = MakeDisc("TurningPool2", sprite, ThrallAbility.MakeShadowPoolTexture(384, 53f, poolGlow), out pool2Mat);
        heart = gameObject.AddComponent<AudioSource>();
        heart.clip = heartbeat;
        heart.loop = true;
        heart.playOnAwake = false;
        heart.spatialBlend = 0f;
        heart.ignoreListenerPause = true;
        heart.volume = 0.8f;
        if (heartbeat != null) heart.Play();
    }

    static GameObject MakeDisc(string objectName, Shader shader, Texture2D texture, out Material material)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = objectName;
        Destroy(go.GetComponent<Collider>());
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // lies flat on the ground
        material = new Material(shader) { mainTexture = texture };
        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.transform.localScale = Vector3.zero;
        return go;
    }

    void LateUpdate()
    {
        if (pool == null) return;
        float dt = Time.unscaledDeltaTime;   // it keeps creeping behind the card, which pauses the game
        poolSize = Mathf.MoveTowards(poolSize, poolTarget, Mathf.Max(1.5f, Mathf.Abs(poolTarget - poolSize) * 1.5f) * dt);
        Vector3 ground = transform.position + Vector3.up * 0.04f;
        float beat = heart != null && heart.isPlaying ? 0.04f * Mathf.Sin(Time.unscaledTime * 6.9f * heart.pitch) : 0f;
        pool.transform.position = ground;
        pool2.transform.position = ground + Vector3.up * 0.01f;
        pool.transform.localScale = new Vector3(poolSize * 2f * (1f + beat), poolSize * 2f * (1f + beat), 1f);
        pool2.transform.localScale = new Vector3(poolSize * 1.7f, poolSize * 1.7f, 1f);
        pool.transform.Rotate(Vector3.up, 7f * dt, Space.World);   // the two layers turn against each other, as the Shadow Bite's do
        pool2.transform.Rotate(Vector3.up, -11f * dt, Space.World);
        poolMat.color = new Color(1f, 1f, 1f, poolAlpha);
        pool2Mat.color = new Color(1f, 1f, 1f, poolAlpha * 0.7f);
    }

    // on the release the pool rushes outward with the wave and fades; the heartbeat stops
    IEnumerator PoolBurst()
    {
        float from = poolSize, fromVol = heart != null ? heart.volume : 0f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 1.2f)
        {
            poolTarget = poolSize = Mathf.Lerp(from, ringRadius * 0.6f, 1f - (1f - t) * (1f - t));
            poolAlpha = 1f - t;
            if (heart != null) heart.volume = Mathf.Lerp(fromVol, 0f, t);
            yield return null;
        }
        if (heart != null) heart.Stop();
        Destroy(pool); Destroy(pool2);
        pool = pool2 = null;
    }

    // a red light at his feet and red motes drawn in toward him while he gathers the power
    void BuildGather()
    {
        var go = new GameObject("TurningGather");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * 0.2f;
        glow = go.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = accent;
        glow.range = 9f;
        glow.intensity = 0f;
        glow.shadows = LightShadows.None;

        var psGo = new GameObject("Motes");
        psGo.transform.SetParent(go.transform, false);
        psGo.transform.localPosition = Vector3.up * 0.8f;
        gather = psGo.AddComponent<ParticleSystem>();
        gather.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = gather.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 0.9f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.15f, 0.12f), new Color(0.55f, 0f, 0.04f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = gather.emission;
        em.rateOverTime = 0f;
        var shape = gather.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 3.2f;
        shape.radiusThickness = 0.15f;
        var vel = gather.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.radial = new ParticleSystem.MinMaxCurve(-4.5f);
        var col = gather.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        gather.GetComponent<ParticleSystemRenderer>().sharedMaterial = BurstMaterial();
        gather.Play();
    }

    IEnumerator Flash()
    {
        if (glow == null) yield break;
        glow.range = 30f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.9f)
        {
            glow.intensity = Mathf.Lerp(45f, 0f, t * t);
            yield return null;
        }
        glow.intensity = 0f;
    }

    // two red rings sweeping out along the ground from his feet
    IEnumerator Shockwave(Vector3 centre)
    {
        var rings = new[] { MakeRing(centre, 1f), MakeRing(centre, 0.6f) };
        float duration = ringRadius / Mathf.Max(1f, waveSpeed);
        for (float t = 0f; t < duration + 0.35f; t += Time.deltaTime)
        {
            for (int i = 0; i < rings.Length; i++)
            {
                float k = Mathf.Clamp01((t - i * 0.18f) / duration);
                float r = Mathf.Lerp(0.5f, ringRadius, 1f - (1f - k) * (1f - k));
                rings[i].transform.localScale = new Vector3(r, 1f, r);
                rings[i].GetComponent<MeshRenderer>().material.SetColor("_BaseColor", new Color(accent.r * 1.4f, accent.g * 1.4f, accent.b * 1.4f, (1f - k) * (i == 0 ? 0.9f : 0.55f)));
            }
            yield return null;
        }
        foreach (GameObject r in rings) Destroy(r);
    }

    GameObject MakeRing(Vector3 centre, float width)
    {
        var go = new GameObject("TurningWave");
        go.transform.position = centre + Vector3.up * 0.08f;
        go.AddComponent<MeshFilter>().sharedMesh = RingMesh(64, 1f - 0.08f * width, 1f);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = RingMaterial();
        mr.material = new Material(RingMaterial());
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go;
    }

    static Mesh ringMesh;
    static Mesh RingMesh(int segments, float inner, float outer)
    {
        var m = new Mesh { name = "TurningRing" };
        var v = new Vector3[(segments + 1) * 2];
        var uv = new Vector2[v.Length];
        var tri = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v[i * 2] = d * inner; v[i * 2 + 1] = d * outer;
            uv[i * 2] = new Vector2((float)i / segments, 0f); uv[i * 2 + 1] = new Vector2((float)i / segments, 1f);
            if (i < segments)
            {
                int k = i * 6, b = i * 2;
                tri[k] = b; tri[k + 1] = b + 1; tri[k + 2] = b + 2;
                tri[k + 3] = b + 1; tri[k + 4] = b + 3; tri[k + 5] = b + 2;
            }
        }
        m.vertices = v; m.uv = uv; m.triangles = tri;
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    static Material RingMaterial()
    {
        if (ringMaterial != null) return ringMaterial;
        ringMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        // a soft band: bright at the outer edge, fading inward
        var tex = new Texture2D(4, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[4 * 64];
        for (int y = 0; y < 64; y++)
        {
            float v = y / 63f;
            float a = Mathf.Pow(v, 2.2f) * Mathf.Clamp01((1f - v) * 12f);
            for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        ringMaterial.SetTexture("_BaseMap", tex);
        ringMaterial.SetFloat("_Surface", 1f);
        ringMaterial.SetFloat("_Blend", 0f);
        ringMaterial.SetOverrideTag("RenderType", "Transparent");
        ringMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        ringMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);   // additive: it glows on the street
        ringMaterial.SetInt("_ZWrite", 0);
        ringMaterial.SetFloat("_Cull", 0f);
        ringMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        ringMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return ringMaterial;
    }

    static Material BurstMaterial()
    {
        if (burstMaterial == null) burstMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = ThrallAbility.MakeBlobTexture(32) };
        return burstMaterial;
    }

    // a quick red flare on someone as the wave turns him
    static void Burst(Vector3 at)
    {
        var go = new GameObject("TurnedBurst");
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.3f; main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.15f, 0.12f), new Color(0.5f, 0f, 0.05f));
        main.gravityModifier = -0.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)24) });
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.35f;
        ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = BurstMaterial();
        ps.Play();

        var light = new GameObject("Flare").AddComponent<Light>();
        light.transform.SetParent(go.transform, false);
        light.type = LightType.Point;
        light.color = new Color(1f, 0.1f, 0.08f);
        light.range = 4f;
        light.intensity = 6f;
        Destroy(light.gameObject, 0.25f);
    }

    // "E  Hold to unleash THE TURNING", with a bar that fills while it is held
    void BuildPrompt()
    {
        var root = new GameObject("TurningPrompt");
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 34;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        prompt = root.AddComponent<CanvasGroup>();
        prompt.alpha = 0f;
        prompt.blocksRaycasts = prompt.interactable = false;

        GameObject line = ThrallAbility.NewUI("Line", root.transform);
        var lr = line.GetComponent<RectTransform>();
        lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0.5f, 0f);
        lr.anchoredPosition = new Vector2(0f, 190f);
        lr.sizeDelta = new Vector2(900f, 48f);
        var row = line.AddComponent<HorizontalLayoutGroup>();
        row.childAlignment = TextAnchor.MiddleCenter;
        row.spacing = 12f;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = false;
        AbilityHUD.Label(line.transform, "Hold", 26f, new Color(1f, 1f, 1f, 0.85f), 1f);
        AbilityHUD.KeyCap(line.transform, AbilityHUD.KeyLabel(hotkey));
        AbilityHUD.Label(line.transform, "to unleash", 26f, new Color(1f, 1f, 1f, 0.85f), 1f);
        AbilityHUD.Label(line.transform, "THE TURNING", 30f, new Color(1f, 0.32f, 0.3f), 6f);

        GameObject bar = ThrallAbility.NewUI("Bar", root.transform);
        var br = bar.GetComponent<RectTransform>();
        br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 0f);
        br.anchoredPosition = new Vector2(0f, 168f);
        br.sizeDelta = new Vector2(420f, 8f);
        var back = bar.AddComponent<Image>();
        back.color = new Color(0f, 0f, 0f, 0.6f);
        back.raycastTarget = false;
        GameObject fill = ThrallAbility.NewUI("Fill", bar.transform);
        var fr = fill.GetComponent<RectTransform>();
        fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one; fr.offsetMin = fr.offsetMax = Vector2.zero;
        promptFill = fill.AddComponent<Image>();
        promptFill.color = accent * 1.3f;
        promptFill.raycastTarget = false;
        promptFill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
        promptFill.type = Image.Type.Filled;
        promptFill.fillMethod = Image.FillMethod.Horizontal;
        promptFill.fillAmount = 0f;
    }
}
