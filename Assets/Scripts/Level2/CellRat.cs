using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Level 2, Room 1 (Ali): the rat in cell 1 that gives the vampire his mana back.
///
/// 1. Hidden until the vampire has woken up (VampireWakeUp.onWoke), then after appearDelay it scurries out of a dark corner,
///    squeaking (a toast tells the player to catch it).
/// 2. It wanders the cell floor, stopping to sniff. When the vampire comes close it freezes in fear for a moment (the window
///    to catch it), then darts away.
/// 3. Within reach the HUD shows "F  Catch the rat" (Interactable). Pressing F plays Gathering Objects (he crouches and grabs it),
///    then Eating (he brings it to his mouth). The rat is eaten, and his mana is filled completely.
///
/// The model (Blender, Assets/Level2/Rat) is made of separate parts (Body, Head, Leg_FL/FR/BL/BR, Tail_1..7, Ear_L/R);
/// this script animates them procedurally: legs trot, the body bobs, the tail whips, the head sniffs.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class CellRat : MonoBehaviour
{
    public enum Phase { Hidden, Emerging, Wandering, Frozen, Fleeing, Caught, Eaten }

    [Header("Scene")]
    public VampireController vampire;
    [Tooltip("Starts the rat once he has woken up. Empty = the rat starts appearDelay seconds after the level starts.")]
    public VampireWakeUp wakeUp;
    [Tooltip("The floor the rat may run on (a box; only its X/Z extent is used).")]
    public BoxCollider area;
    [Tooltip("Dark corners the rat comes out of (one is picked at random).")]
    public Transform[] spawnPoints = new Transform[0];
    [Tooltip("The visual model (rotated so the rat faces this object's +Z).")]
    public Transform model;

    [Tooltip("An animated rat (idle / walk / run blend on a Speed parameter). Found in the model if empty; when there is none, the parts are animated in code.")]
    public Animator ratAnimator;

    [Header("Timing")]
    [Tooltip("Seconds after he wakes before the rat appears.")]
    public float appearDelay = 3f;

    [Header("Movement")]
    public float runSpeed = 1.6f;
    public float sneakSpeed = 0.55f;
    public float turnSpeed = 540f;
    [Tooltip("The rat freezes in fear when the vampire comes this close.")]
    public float fearRadius = 2.2f;
    [Tooltip("How long it stays frozen: the moment to catch it.")]
    public float freezeTime = 2.5f;
    [Tooltip("After darting away it will not freeze again for this long.")]
    public float fearCooldown = 2.5f;

    [Header("Feeding")]
    [Tooltip("Mana given when he eats it. Below 0 = fill the pool completely.")]
    public float manaGain = -1f;
    [Tooltip("Gathering Objects: normalized time when his hand closes on the rat.")]
    [Range(0, 1)] public float grabAt = 0.31f;
    [Tooltip("Gathering Objects: normalized time when he moves on to eating (before the clip puts it away behind his back).")]
    [Range(0, 1)] public float gatherEndAt = 0.49f;
    [Tooltip("Eating: normalized time of the first bite.")]
    [Range(0, 1)] public float firstBiteAt = 0.38f;
    [Tooltip("Eating: normalized time the rat is gone and the mana is given.")]
    [Range(0, 1)] public float eatenAt = 0.56f;
    [Tooltip("Eating: normalized time he goes back to idle (the clip is long).")]
    [Range(0, 1)] public float eatEndAt = 0.66f;
    [Tooltip("Where the rat sits in his left hand (hand space, metres).")]
    public Vector3 holdOffset = new Vector3(0f, -0.04f, 0.06f);
    public Vector3 holdEuler = new Vector3(0f, 90f, 80f);

    [Header("Sound")]
    public AudioClip squeak;
    [Range(0, 1)] public float squeakVolume = 0.8f;

    [Header("Events")]
    public UnityEvent onAppear = new UnityEvent();
    public UnityEvent onEaten = new UnityEvent();

    public Phase Current { get; private set; } = Phase.Hidden;

    Interactable interactable;
    AudioSource audioSource;
    Animator vampireAnimator;
    Vector3 destination;
    float pauseUntil, phaseUntil, noFearUntil, nextSqueak;
    float gait, moveAmount;   // leg cycle and how much the legs move (0 still, 1 running)
    float struggle;           // 0..1, legs flail while it is held

    // procedural animation rig
    Transform body, head, earL, earR;
    Transform[] legs = new Transform[4];   // FL, FR, BL, BR
    Transform[] tail;
    Quaternion[] legRest = new Quaternion[4], tailRest;
    Quaternion bodyRest, headRest, earLRest, earRRest;
    Vector3 bodyRestPos;
    Vector3[] legAxis = new Vector3[4], tailAxisUp;
    Vector3 headAxisSide, headAxisUp, earAxis;

    static readonly int SpeedParam = Animator.StringToHash("Speed");
    static readonly int GatheringState = Animator.StringToHash("Base Layer.Gathering");
    static readonly int EatingState = Animator.StringToHash("Base Layer.Eating");

    void Awake()
    {
        interactable = GetComponent<Interactable>();
        interactable.label = "Catch the rat";
        interactable.range = 1.35f;
        interactable.oneShot = true;
        interactable.onInteract.AddListener(OnCatch);
        interactable.enabled = false;

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.minDistance = 4f;
        audioSource.maxDistance = 30f;

        if (model == null && transform.childCount > 0) model = transform.GetChild(0);
        if (ratAnimator == null && model != null) ratAnimator = model.GetComponentInChildren<Animator>();
        FindRig();
        SetVisible(false);
    }

    void Start()
    {
        if (vampire == null) vampire = FindFirstObjectByType<VampireController>();
        if (vampire != null) vampireAnimator = vampire.GetComponent<Animator>();
        if (wakeUp == null) wakeUp = FindFirstObjectByType<VampireWakeUp>();
        if (wakeUp != null && !wakeUp.HasWoken) wakeUp.onWoke.AddListener(OnWoke);
        else OnWoke();
    }

    void OnDestroy()
    {
        if (wakeUp != null) wakeUp.onWoke.RemoveListener(OnWoke);
    }

    void OnWoke()
    {
        if (Current == Phase.Hidden) StartCoroutine(AppearLater());
    }

    IEnumerator AppearLater()
    {
        yield return new WaitForSeconds(appearDelay);
        Appear();
    }

    /// <summary>The rat scurries out of a corner now (also: right-click the component, "Appear now").</summary>
    [ContextMenu("Appear now")]
    public void Appear()
    {
        if (Current != Phase.Hidden) return;
        Transform from = spawnPoints.Length > 0 ? spawnPoints[Random.Range(0, spawnPoints.Length)] : null;
        Vector3 start = from != null ? from.position : RandomPoint();
        start.y = FloorY;
        transform.position = start;
        destination = RandomPoint();
        FaceInstant(destination - start);
        SetVisible(true);
        interactable.enabled = true;
        Current = Phase.Emerging;
        Squeak(1f);
        LevelToast.Show("Something squeaks in the corner", "Catch the rat (F) to feed");
        onAppear.Invoke();
    }

    // ------------------------------------------------------------------ behaviour

    void Update()
    {
        switch (Current)
        {
            case Phase.Emerging:
            case Phase.Fleeing:
                if (Current == Phase.Fleeing && Time.time >= phaseUntil) Current = Phase.Wandering;
                if (MoveTowards(destination, runSpeed)) { Current = Phase.Wandering; pauseUntil = Time.time + Random.Range(0.4f, 1.2f); }
                CheckFear();
                break;

            case Phase.Wandering:
                if (Time.time < pauseUntil) moveAmount = Mathf.MoveTowards(moveAmount, 0f, Time.deltaTime * 4f);
                else if (MoveTowards(destination, sneakSpeed))
                {
                    destination = RandomPoint();
                    pauseUntil = Time.time + Random.Range(0.6f, 1.8f);   // stops to sniff
                }
                CheckFear();
                if (Time.time >= nextSqueak) Squeak(0.5f);
                break;

            case Phase.Frozen:
                moveAmount = Mathf.MoveTowards(moveAmount, 0f, Time.deltaTime * 8f);
                if (vampire != null) TurnTowards(vampire.transform.position - transform.position);   // stares at him, trembling
                if (Time.time >= phaseUntil) Flee();
                break;
        }
        Animate();
    }

    void CheckFear()
    {
        if (vampire == null || vampire.IsBusy || Time.time < noFearUntil) return;
        if (FlatDistance(vampire.transform.position, transform.position) > fearRadius) return;
        Current = Phase.Frozen;
        phaseUntil = Time.time + freezeTime;
        Squeak(1f);
    }

    void Flee()
    {
        // the free spot furthest from the vampire (a few random tries)
        Vector3 best = RandomPoint();
        float bestD = -1f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 p = RandomPoint();
            float d = vampire != null ? FlatDistance(p, vampire.transform.position) : 0f;
            if (d > bestD) { bestD = d; best = p; }
        }
        destination = best;
        Current = Phase.Fleeing;
        phaseUntil = Time.time + 2f;
        noFearUntil = Time.time + fearCooldown;
        Squeak(0.9f);
    }

    /// <summary>Moves on the floor; true once there.</summary>
    bool MoveTowards(Vector3 target, float speed)
    {
        Vector3 to = target - transform.position;
        to.y = 0f;
        if (to.magnitude < 0.08f) return true;
        TurnTowards(to);
        // only run once roughly facing the way (rats pivot, then dash)
        float facing = Vector3.Dot(transform.forward, to.normalized);
        float step = speed * Mathf.Clamp01((facing - 0.2f) / 0.6f) * Time.deltaTime;
        Vector3 p = transform.position + transform.forward * Mathf.Min(step, to.magnitude);
        p = ClampToArea(p);
        p.y = FloorY;
        transform.position = p;
        moveAmount = Mathf.MoveTowards(moveAmount, Mathf.Clamp01(speed / runSpeed), Time.deltaTime * 6f);
        gait += Time.deltaTime * (6f + 16f * speed / runSpeed) * Mathf.Max(0.3f, step / Mathf.Max(0.0001f, speed * Time.deltaTime));
        return false;
    }

    void TurnTowards(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
    }

    void FaceInstant(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(dir);
    }

    float FloorY => area != null ? area.bounds.min.y + 0.005f : transform.position.y;

    Vector3 RandomPoint()
    {
        if (area == null) return transform.position;
        Bounds b = area.bounds;
        return new Vector3(Random.Range(b.min.x, b.max.x), FloorY, Random.Range(b.min.z, b.max.z));
    }

    Vector3 ClampToArea(Vector3 p)
    {
        if (area == null) return p;
        Bounds b = area.bounds;
        // the spawn corners may sit outside the open floor: let it run in from there
        if (Current == Phase.Emerging) return p;
        p.x = Mathf.Clamp(p.x, b.min.x, b.max.x);
        p.z = Mathf.Clamp(p.z, b.min.z, b.max.z);
        return p;
    }

    void Squeak(float chance)
    {
        nextSqueak = Time.time + Random.Range(4f, 9f);
        if (squeak == null || Random.value > chance) return;
        audioSource.pitch = Random.Range(0.92f, 1.12f);
        audioSource.PlayOneShot(squeak, squeakVolume);
    }

    // ------------------------------------------------------------------ caught and eaten

    void OnCatch()
    {
        if (Current == Phase.Hidden || Current == Phase.Caught || Current == Phase.Eaten || vampire == null) return;
        StartCoroutine(EatRoutine());
    }

    IEnumerator EatRoutine()
    {
        Current = Phase.Caught;
        interactable.enabled = false;
        vampire.BeginAbility();   // no controls while he feeds

        // he turns to it; it cowers right in front of him, where his hands reach the floor
        Vector3 to = transform.position - vampire.transform.position;
        to.y = 0f;
        if (to.sqrMagnitude < 0.0001f) to = vampire.transform.forward;
        vampire.transform.rotation = Quaternion.LookRotation(to);
        Vector3 spot = vampire.transform.position + vampire.transform.forward * 0.45f;
        spot.y = FloorY;
        transform.position = spot;
        FaceInstant(-to);
        moveAmount = 0f;
        Squeak(1f);

        vampireAnimator.CrossFadeInFixedTime("Gathering", 0.25f, 0);
        Transform hand = vampireAnimator.GetBoneTransform(HumanBodyBones.LeftHand);

        // crouch and grab
        yield return WaitForNormalized(GatheringState, grabAt, 4f);
        if (hand != null)
        {
            // the hand bone sits in a hierarchy scaled hundreds of times: place it in world units, then attach keeping that pose
            transform.SetPositionAndRotation(hand.position + hand.rotation * holdOffset, hand.rotation * Quaternion.Euler(holdEuler));
            transform.SetParent(hand, true);
        }
        struggle = 1f;
        Squeak(1f);

        // stands with it, then eats
        yield return WaitForNormalized(GatheringState, gatherEndAt, 4f);
        vampireAnimator.CrossFadeInFixedTime("Eating", 0.6f, 0);
        yield return WaitForNormalized(EatingState, firstBiteAt, 8f);

        // bites: a few squeaks and spurts of blood while it shrinks away
        float from = NormalizedTime(EatingState), span = Mathf.Max(0.01f, eatenAt - firstBiteAt);
        float nextBite = 0f;
        Vector3 startScale = transform.localScale;
        while (IsIn(EatingState) && NormalizedTime(EatingState) < eatenAt)
        {
            float k = Mathf.Clamp01((NormalizedTime(EatingState) - firstBiteAt) / span);
            transform.localScale = startScale * Mathf.Lerp(1f, 0.25f, k * k);
            struggle = 1f - k;
            if (Time.time >= nextBite)
            {
                nextBite = Time.time + 0.45f;
                BloodSpurt(transform.position);
                if (k < 0.6f) Squeak(0.8f);
            }
            yield return null;
        }

        // gone: the mana floods back
        Current = Phase.Eaten;
        BloodSpurt(transform.position);
        SetVisible(false);
        var mana = VampireMana.Instance;
        if (mana != null) mana.Restore(manaGain < 0f ? mana.maxMana : mana.Current + manaGain);
        LevelToast.Show("Mana restored", "Now get through those bars");
        onEaten.Invoke();

        yield return WaitForNormalized(EatingState, eatEndAt, 6f);
        vampireAnimator.CrossFadeInFixedTime("Idle", 0.4f, 0);
        yield return new WaitForSeconds(0.4f);
        vampire.EndAbility();
        transform.SetParent(null, true);
        gameObject.SetActive(false);
    }

    IEnumerator WaitForNormalized(int stateHash, float normalized, float timeout)
    {
        float t = 0f;
        while (t < timeout)
        {
            if (IsIn(stateHash) && NormalizedTime(stateHash) >= normalized) yield break;
            t += Time.deltaTime;
            yield return null;
        }
    }

    bool IsIn(int stateHash)
    {
        AnimatorStateInfo now = vampireAnimator.GetCurrentAnimatorStateInfo(0);
        if (now.fullPathHash == stateHash) return true;
        return vampireAnimator.IsInTransition(0) && vampireAnimator.GetNextAnimatorStateInfo(0).fullPathHash == stateHash;
    }

    float NormalizedTime(int stateHash)
    {
        AnimatorStateInfo now = vampireAnimator.GetCurrentAnimatorStateInfo(0);
        if (now.fullPathHash == stateHash) return now.normalizedTime;
        AnimatorStateInfo next = vampireAnimator.GetNextAnimatorStateInfo(0);
        return next.fullPathHash == stateHash ? next.normalizedTime : 0f;
    }

    void SetVisible(bool visible)
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
    }

    // a small burst of dark blood droplets
    void BloodSpurt(Vector3 at)
    {
        var go = new GameObject("RatBlood");
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.3f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.45f, 0f, 0.02f), new Color(0.75f, 0.02f, 0.05f));
        main.gravityModifier = 1.6f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)14, (short)22) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.04f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = BloodMaterial();
        ps.Play();
    }

    static Material bloodMaterial;

    /// <summary>Round, soft droplets (one material shared by every spurt).</summary>
    static Material BloodMaterial()
    {
        if (bloodMaterial != null) return bloodMaterial;
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                float a = Mathf.Clamp01((1f - d) * 3f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        // Sprites/Default: alpha-blended, tinted by the particle colour, and always in the build (the abilities use it too)
        bloodMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
        return bloodMaterial;
    }


    // ------------------------------------------------------------------ procedural animation

    void FindRig()
    {
        if (model == null) return;
        body = Deep(model, "Body");
        head = Deep(model, "Head");
        earL = Deep(model, "Ear_L");
        earR = Deep(model, "Ear_R");
        string[] legNames = { "Leg_FL", "Leg_FR", "Leg_BL", "Leg_BR" };
        for (int i = 0; i < 4; i++) legs[i] = Deep(model, legNames[i]);
        var t = new System.Collections.Generic.List<Transform>();
        for (int i = 1; i <= 12; i++) { Transform s = Deep(model, "Tail_" + i); if (s == null) break; t.Add(s); }
        tail = t.ToArray();

        // rest poses and rotation axes (expressed in each part's own space, from this object's right / up)
        Vector3 side = transform.right, up = transform.up;
        if (body != null) { bodyRest = body.localRotation; bodyRestPos = body.localPosition; }
        if (head != null) { headRest = head.localRotation; headAxisSide = head.InverseTransformDirection(side); headAxisUp = head.InverseTransformDirection(up); }
        if (earL != null) { earLRest = earL.localRotation; earAxis = earL.InverseTransformDirection(side); }
        if (earR != null) earRRest = earR.localRotation;
        for (int i = 0; i < 4; i++)
            if (legs[i] != null) { legRest[i] = legs[i].localRotation; legAxis[i] = legs[i].InverseTransformDirection(side); }
        tailRest = new Quaternion[tail.Length];
        tailAxisUp = new Vector3[tail.Length];
        for (int i = 0; i < tail.Length; i++) { tailRest[i] = tail[i].localRotation; tailAxisUp[i] = tail[i].InverseTransformDirection(up); }
    }

    static Transform Deep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    void Animate()
    {
        if (ratAnimator != null)
        {
            // the animated rat: idle (sniffing) -> walk -> run on Speed; frozen = barely breathing; held = legs racing in the air
            bool caught = Current == Phase.Caught;
            float target = caught ? 1f : moveAmount;
            ratAnimator.SetFloat(SpeedParam, target, 0.12f, Time.deltaTime);
            ratAnimator.speed = caught ? 1.6f : Current == Phase.Frozen ? 0.35f : 1f;
            return;
        }

        float time = Time.time;
        bool held = Current == Phase.Caught;
        float frozen = Current == Phase.Frozen ? 1f : 0f;

        // legs: diagonal pairs trot; flail when held
        float swing = held ? 50f * struggle : 38f * moveAmount;
        float legPhase = held ? time * 22f : gait;
        float[] offsets = { 0f, Mathf.PI, Mathf.PI, 0f };   // FL+BR together, FR+BL together
        for (int i = 0; i < 4; i++)
        {
            if (legs[i] == null) continue;
            float a = Mathf.Sin(legPhase + offsets[i] + (held ? i * 1.3f : 0f)) * swing;
            legs[i].localRotation = legRest[i] * Quaternion.AngleAxis(a, legAxis[i]);
        }

        // body: bobs while running, trembles when frozen
        if (body != null)
        {
            float bob = Mathf.Abs(Mathf.Sin(gait)) * 0.012f * moveAmount;
            float tremble = frozen * Mathf.Sin(time * 70f) * 0.0025f;
            body.localPosition = bodyRestPos + body.parent.InverseTransformDirection(transform.up) * (bob + tremble);
        }

        // head: sniffs (quick small nods and turns) when still, steady when running
        if (head != null)
        {
            float still = 1f - moveAmount;
            float nod = (Mathf.PerlinNoise(time * 3f, 1.7f) - 0.5f) * 30f * still + (held ? Mathf.Sin(time * 15f) * 20f * struggle : 0f);
            float turn = (Mathf.PerlinNoise(time * 1.3f, 5.1f) - 0.5f) * 50f * still * (1f - frozen);
            float sniff = Mathf.Sin(time * 28f) * 3f * still;
            head.localRotation = headRest * Quaternion.AngleAxis(turn, headAxisUp) * Quaternion.AngleAxis(nod + sniff, headAxisSide);
        }
        if (earL != null) earL.localRotation = earLRest * Quaternion.AngleAxis(Mathf.Max(0f, Mathf.Sin(time * 9f + 1f)) * 12f + frozen * -20f, earAxis);
        if (earR != null) earR.localRotation = earRRest * Quaternion.AngleAxis(Mathf.Max(0f, Mathf.Sin(time * 8f)) * 12f + frozen * -20f, earAxis);

        // tail: a lazy wave, a fast whip when running or struggling
        float speedW = held ? 14f : Mathf.Lerp(3f, 11f, moveAmount);
        float amp = held ? 35f * struggle + 10f : Mathf.Lerp(14f, 9f, moveAmount);
        for (int i = 0; i < tail.Length; i++)
        {
            float a = Mathf.Sin(time * speedW - i * 0.7f) * amp * (0.5f + i * 0.12f) / tail.Length * 2f;
            tail[i].localRotation = tailRest[i] * Quaternion.AngleAxis(a, tailAxisUp[i]);
        }
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
