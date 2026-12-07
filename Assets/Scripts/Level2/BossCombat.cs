using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Room 3 (Ali): the Armoured Officer's side of the fight that the vampire plays against. Health, armour, what hurts him,
/// and his flashlight burning the vampire. (His brain is ArmouredOfficerAI, his body BossBodyAnimation.)
///
/// ARMOUR. While his armour holds, blows to his front only clank off it (a spark, no damage). Only two things wear it down:
///   - the vampire's melee from BEHIND him (behindAngle), and
///   - the Bat Fang, from any side.
/// When the armour reaches 0 it breaks: he stumbles, falls and lies there (ArmorBreak, ~4.8 s). From then on every blow
/// hurts him, and while he is down blows do double damage.
/// HEALTH. Only melee and the Bat Fang hurt him. Bites, Blood Leap and Shadow Bite cannot touch him (he is no PoliceAI/HumanAI),
/// so the vampire fights him with his fists, the Bat Fang and the Shield. A small part of every armour hit bleeds through.
/// On 0 health: Level2Director.BossDefeated() (the AI dies, the bar fades, the gate opens).
/// FLASHLIGHT. While the vampire stands inside the beam's cone (in range, no wall between) he burns: blood damage every tick,
/// smoke and the hot blood wing (LightExposure). The Shield stops the burn. The cone is drawn on the ground so it can be seen.
/// If the vampire dies in the fight everything resets with the AI (CP_3b_Boss.onRespawnHere).
/// </summary>
[DisallowMultipleComponent]
public class BossCombat : MonoBehaviour
{
    public static readonly List<BossCombat> All = new List<BossCombat>();

    [Header("Health and armour")]
    public float maxHealth = 400f;
    public float maxArmor = 150f;
    [Tooltip("A blow counts as from behind when it comes from more than this many degrees off his facing.")]
    public float behindAngle = 110f;
    [Tooltip("Part of an armour hit that also hurts his health.")]
    [Range(0f, 1f)] public float bleedThrough = 0.25f;
    [Tooltip("Damage multiplier for a melee blow on his armour from behind (fists are weak against plate).")]
    public float meleeArmorMultiplier = 1.5f;
    [Tooltip("Damage multiplier for the Bat Fang against his armour (it is made to pierce it).")]
    public float throwArmorMultiplier = 2f;
    [Tooltip("Damage multiplier while he lies on the ground after the armour breaks.")]
    public float downedMultiplier = 2f;
    [Tooltip("Collider radius used for the vampire's swing (he is wider than an officer).")]
    public float bodyRadius = 0.55f;

    [Header("Phases")]
    [Tooltip("The fight has this many phases: each time he loses 1/phases of his health he collapses, stunned.")]
    public int phases = 3;
    [Tooltip("How long he stays down at the end of a phase (the window to bite him).")]
    public float stunSeconds = 6f;
    [Tooltip("Health the bite tears out of him.")]
    public float biteDamage = 40f;
    [Tooltip("Extra blood the bite gives (on top of a normal bite).")]
    public float biteBlood = 30f;
    public float biteMana = 40f;

    [Header("Armour coming back")]
    [Tooltip("Seconds after the bite before he throws the vampire off and his armour is whole again.")]
    public float regainDelay = 0.5f;
    [Tooltip("The blast when the armour comes back: how far it reaches, how far it throws the vampire, and how much it hurts.")]
    public float regainRadius = 6f;
    public float regainKnockback = 6f;
    public float regainDamage = 10f;

    [Header("Flashlight burn")]
    [Tooltip("The beam (BeamLight under the flashlight). Found from ArmouredOfficerAI if empty.")]
    public Light beam;
    [Tooltip("Blood lost per second while he stands in the beam.")]
    public float burnPerSecond = 9f;
    [Tooltip("How often the burn is dealt (seconds).")]
    public float burnTick = 0.25f;
    [Tooltip("How far the burning part of the beam reaches (shorter than the light itself).")]
    public float burnRange = 14f;
    [Tooltip("Draw the cone on the ground so the player can see where it burns.")]
    public bool showCone = true;
    public Color coneColor = new Color(1f, 0.9f, 0.55f, 0.16f);

    public float Health { get; private set; }
    public float Armor { get; private set; }
    public bool ArmorBroken => Armor <= 0f;
    public bool IsDead => body != null && body.IsDead;
    public bool InFight => ai != null && ai.Fighting;
    public bool CanBeHit => isActiveAndEnabled && !IsDead && Health > 0f;
    /// <summary>Lying stunned at the end of a phase, and nobody biting him yet.</summary>
    public bool CanBeBitten => CanBeHit && body != null && body.IsStunned && !beingBitten;

    int phase;            // phases finished so far
    bool beingBitten, stunPending;

    BossBodyAnimation body;
    ArmouredOfficerAI ai;
    VampireController vampire;
    VampireBlood blood;
    float nextBurn;
    bool defeated;
    MeshRenderer cone;
    Material coneMaterial;
    ParticleSystem sparks;

    void Awake()
    {
        body = GetComponent<BossBodyAnimation>();
        ai = GetComponent<ArmouredOfficerAI>();
        if (beam == null && ai != null) beam = ai.beam;
        ResetCombat();
        if (body != null) body.ArmorBreakRecovered += () => { };   // (he gets up: nothing to change, the armour stays broken)
    }

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); LightExposure.externalBurnUntil = 0f; }

    void Start()
    {
        vampire = FindFirstObjectByType<VampireController>();
        blood = vampire != null ? vampire.GetComponent<VampireBlood>() : null;
        var intro = FindFirstObjectByType<BossIntro>();
        if (intro != null)
        {
            intro.bossMaxHealth = maxHealth;
            intro.onFightStart.AddListener(ShowBars);
        }
        if (showCone && beam != null) BuildCone();
    }

    /// <summary>Full health and armour again (fight start, or the vampire got up at the checkpoint).</summary>
    public void ResetCombat()
    {
        Health = maxHealth;
        Armor = maxArmor;
        defeated = false;
        phase = 0;
        beingBitten = stunPending = false;
        if (body != null) body.HoldDown = false;
        ExplosiveBarrel.ResetAll();
        if (BossBar.Visible) { BossBar.ShowArmor(maxArmor); BossBar.SetHealth(Health); BossBar.SetArmor(Armor); }
    }

    void ShowBars()
    {
        BossBar.ShowArmor(maxArmor);
        BossBar.SetHealth(Health);
        BossBar.SetArmor(Armor);
        if (!howToShown)
        {
            howToShown = true;
            TutorialCard.Show("BOSS", "Get behind him", new[] {
                "His armour stops blows from the front: hit him from <b>behind</b>, or use the <b>Bat Fang</b>. Out of his sight, he loses you.",
                "Once the armour breaks every blow lands. When he collapses, <b>F</b> bites him, but the bite wakes his armour.",
                "Cover stops his shotgun. <b>Red barrels</b> explode next to him." });
        }
    }

    bool howToShown;
    float nextBlockedToast;

    // ------------------------------------------------------------------ taking blows

    /// <summary>A vampire blow (fists). From the front it clanks off the armour.</summary>
    public void TakeMelee(float amount, Transform attacker, Vector3 point)
    {
        if (!CanBeHit) return;
        if (ai != null) ai.Alert();   // a blow gives the vampire away: he knows where he is now
        bool behind = attacker != null && IsBehind(attacker.position);
        if (!ArmorBroken && !behind)
        {
            Deflect(point);
            return;
        }
        Apply(amount, ArmorBroken ? 1f : meleeArmorMultiplier, point);
    }

    /// <summary>The Bat Fang: it bites into the armour from any side.</summary>
    public void TakeThrow(float amount, Vector3 point)
    {
        if (!CanBeHit) return;
        if (ai != null) ai.Alert();
        Apply(amount, ArmorBroken ? 1f : throwArmorMultiplier, point);
    }

    public bool IsBehind(Vector3 from)
    {
        Vector3 to = from - transform.position;
        to.y = 0f;
        return to.sqrMagnitude > 0.0001f && Vector3.Angle(transform.forward, to) >= behindAngle;
    }

    void Apply(float amount, float armorMultiplier, Vector3 point)
    {
        if (!ArmorBroken)
        {
            float toArmor = amount * armorMultiplier;
            Armor = Mathf.Max(0f, Armor - toArmor);
            Health = Mathf.Max(1f, Health - amount * bleedThrough);   // the armour never lets a blow kill him
            BossBar.SetArmor(Armor);
            BossBar.SetHealth(Health);
            Spark(point, new Color(1f, 0.8f, 0.4f), 16);
            if (ai != null) ai.PlayClank();
            if (ArmorBroken)
            {
                LevelToast.Show("His armour breaks", "Every blow lands now", 2f);
                if (body != null) body.ArmorBreak();
                CheckPhase();
                return;
            }
            if (CheckPhase()) return;
            if (body != null) body.Hit();
            return;
        }

        float dmg = amount * (body != null && body.IsStaggered ? downedMultiplier : 1f);
        Health = Mathf.Max(0f, Health - dmg);
        BossBar.SetHealth(Health);
        Spark(point, new Color(0.7f, 0.02f, 0.05f), 14);
        if (Health <= 0f) { Defeat(); return; }
        if (CheckPhase()) return;
        if (body != null && !body.IsStaggered) body.Hit();
    }

    // ------------------------------------------------------------------ phases and the bite

    /// <summary>Health crossed the next third: the phase ends, he collapses and can be bitten. True if a stun started.</summary>
    bool CheckPhase()
    {
        if (phases < 2 || phase >= phases - 1) return false;
        float threshold = maxHealth * (1f - (phase + 1f) / phases);
        if (Health > threshold) return false;
        phase++;
        BossBar.SetHealth(Health);
        if (body != null && body.IsStaggered) { stunPending = true; return true; }   // already falling (armour break): stun when he is up
        StartStun();
        return true;
    }

    void StartStun()
    {
        if (body == null || IsDead) return;
        body.Stun(stunSeconds);
        LevelToast.Show("He collapses", "Bite him now  (F)", 2.5f);
    }

    /// <summary>He throws the vampire off with a blast, his armour is whole again, and the fuel barrels are back.</summary>
    public void RegainArmour()
    {
        Armor = maxArmor;
        BossBar.SetArmor(Armor);
        BossBar.FlashArmor();
        ExplosiveBarrel.ResetAll();
        Spark(transform.position + Vector3.up * 1f, new Color(1f, 0.8f, 0.4f), 60);
        if (ai != null) { ai.PlayClank(); ai.Alert(); }
        LevelToast.Show("His armour is back", "Break it again", 2f);
        if (vampire == null || vampire.IsDead) return;
        Vector3 away = vampire.transform.position - transform.position; away.y = 0f;
        if (away.magnitude > regainRadius) return;
        if (blood != null && !vampire.IsSpawnProtected) { vampire.OnHurt(); blood.TakeDamage(regainDamage); }
        StartCoroutine(Throw(away.sqrMagnitude > 0.01f ? away.normalized : -transform.forward));
    }

    System.Collections.IEnumerator Throw(Vector3 direction)
    {
        var controller = vampire.GetComponent<CharacterController>();
        const float time = 0.35f;
        for (float t = 0f; t < time && controller != null && !vampire.IsDead; t += Time.deltaTime)
        {
            controller.Move(direction * (regainKnockback / time) * Time.deltaTime);
            yield return null;
        }
    }

    void LateUpdate()
    {
        if (stunPending && body != null && !body.IsStaggered && !IsDead) { stunPending = false; StartStun(); }
    }

    /// <summary>The vampire's teeth are in him (VampireController's bite): he stays down until it is over.</summary>
    public void OnBiteStart()
    {
        beingBitten = true;
        if (body != null) body.HoldDown = true;   // he stays down until the bite is over
        if (ai != null) ai.Alert();
    }

    public void OnBiteEnd() { beingBitten = false; if (body != null) body.HoldDown = false; }

    /// <summary>The bite lands: a deep wound, blood and mana for the vampire, and he gets up.</summary>
    public void OnBitten()
    {
        beingBitten = false;
        if (body != null) body.HoldDown = false;
        Health = Mathf.Max(0f, Health - biteDamage);
        BossBar.SetHealth(Health);
        Spark(transform.position + Vector3.up * 0.4f, new Color(0.7f, 0.02f, 0.05f), 30);
        if (blood != null) blood.Feed(biteBlood);
        if (VampireMana.Instance != null) VampireMana.Instance.Add(biteMana);
        if (Health <= 0f) { Defeat(); return; }
        if (body != null) body.EndStun();
        if (ArmorBroken) StartCoroutine(RegainAfterBite());
    }

    // the bite wakes him: he gets up, throws the vampire off and his armour is whole again
    System.Collections.IEnumerator RegainAfterBite()
    {
        yield return new WaitForSeconds(regainDelay);
        if (!IsDead && !defeated) RegainArmour();
    }

    /// <summary>A fuel barrel went off next to him: the blast hits his armour from any side, and knocks him down once it is gone.</summary>
    public void TakeExplosion(float amount, Vector3 point)
    {
        if (!CanBeHit) return;
        if (ai != null) ai.Alert();
        if (!ArmorBroken)
        {
            Armor = Mathf.Max(0f, Armor - amount);
            Health = Mathf.Max(1f, Health - amount * bleedThrough);
            BossBar.SetArmor(Armor);
            BossBar.SetHealth(Health);
            Spark(point, new Color(1f, 0.6f, 0.2f), 30);
            if (ai != null) ai.PlayClank();
            if (ArmorBroken) { LevelToast.Show("His armour breaks", "Every blow lands now", 2f); if (body != null) body.ArmorBreak(); CheckPhase(); return; }
            if (!CheckPhase() && body != null) body.Hit();
            return;
        }
        Health = Mathf.Max(0f, Health - amount);
        BossBar.SetHealth(Health);
        if (Health <= 0f) { Defeat(); return; }
        if (!CheckPhase() && body != null && !body.IsStaggered) body.ArmorBreak();   // blown off his feet
    }

    void Deflect(Vector3 point)
    {
        Spark(point, new Color(1f, 0.85f, 0.5f), 10);
        if (ai != null) ai.PlayClank();
        BossBar.FlashArmor();
        if (Time.time >= nextBlockedToast)
        {
            nextBlockedToast = Time.time + 6f;
            LevelToast.Show("Blocked by his armour", "Strike from behind, or throw the Bat Fang", 1.6f);
        }
    }

    void Defeat()
    {
        if (defeated) return;
        defeated = true;
        LightExposure.externalBurnUntil = 0f;
        if (Level2Director.Instance != null) Level2Director.Instance.BossDefeated();
        else if (body != null) body.Die();
    }

    // ------------------------------------------------------------------ the flashlight burns

    void Update()
    {
        if (cone != null) UpdateCone();
        if (vampire == null || blood == null || beam == null) return;
        bool burning = InFight && !IsDead && !(body != null && body.IsStaggered) && beam.enabled && beam.gameObject.activeInHierarchy && !vampire.IsDead
                       && !GameState.Paused && !ShieldAbility.Active && InBeam();
        if (!burning) return;
        LightExposure.externalBurnUntil = Time.time + 0.2f;   // smoke, embers and the hot blood wing
        if (Time.time >= nextBurn)
        {
            nextBurn = Time.time + burnTick;
            if (!vampire.IsSpawnProtected) blood.TakeDamage(burnPerSecond * burnTick);
        }
    }

    bool InBeam()
    {
        Vector3 chest = vampire.transform.position + Vector3.up * 1.0f;
        Vector3 from = beam.transform.position;
        Vector3 to = chest - from;
        float d = to.magnitude;
        if (d > Mathf.Min(burnRange, beam.range) || d < 0.01f) return false;
        // judge the cone on the ground plane (the beam is held at hip height and points along his aim)
        Vector3 flatTo = to; flatTo.y = 0f;
        Vector3 flatFwd = beam.transform.forward; flatFwd.y = 0f;
        if (flatFwd.sqrMagnitude < 0.0001f || Vector3.Angle(flatFwd, flatTo) > beam.spotAngle * 0.5f) return false;
        foreach (RaycastHit h in Physics.RaycastAll(from, to / d, d - 0.3f, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(vampire.transform)) continue;
            if (h.collider.GetComponentInParent<PoliceAI>() != null || h.collider.GetComponentInParent<HumanAI>() != null) continue;
            return false;   // a wall, a car or a crate shades him
        }
        return true;
    }

    // a soft fan of light on the ground showing exactly where the beam burns
    void BuildCone()
    {
        var go = new GameObject("FlashlightBurnCone");
        go.transform.SetParent(transform, false);
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = FanMesh(24);
        cone = go.AddComponent<MeshRenderer>();
        cone.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        cone.receiveShadows = false;
        coneMaterial = new Material(Shader.Find("Sprites/Default"));
        coneMaterial.mainTexture = FanTexture(128);
        cone.sharedMaterial = coneMaterial;
        cone.enabled = false;
    }

    void UpdateCone()
    {
        bool on = InFight && !IsDead && !(body != null && body.IsStaggered) && beam != null && beam.enabled && beam.gameObject.activeInHierarchy;
        cone.enabled = on;
        if (!on) return;
        Vector3 origin = beam.transform.position; origin.y = transform.position.y + 0.04f;
        Vector3 fwd = beam.transform.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = transform.forward;
        cone.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(fwd.normalized));
        float len = Mathf.Min(burnRange, beam.range);
        float half = Mathf.Tan(beam.spotAngle * 0.5f * Mathf.Deg2Rad) * len;
        cone.transform.localScale = new Vector3(1f, 1f, 1f);
        cone.transform.localScale = new Vector3(half / cone.transform.lossyScale.x * cone.transform.localScale.x,
                                                1f, len / cone.transform.lossyScale.z * cone.transform.localScale.z);
        bool hot = LightExposure.externalBurnUntil > Time.time;
        Color c = hot ? new Color(1f, 0.55f, 0.25f, coneColor.a * 1.8f) : coneColor;
        c.a *= 0.8f + 0.2f * Mathf.Sin(Time.time * 6f);
        coneMaterial.color = c;
    }

    // unit fan: tip at the origin, opening along +Z to z = 1, x from -1..1 at the far end
    static Mesh FanMesh(int segments)
    {
        var m = new Mesh { name = "BurnFan" };
        var v = new List<Vector3> { Vector3.zero };
        var uv = new List<Vector2> { new Vector2(0.5f, 0f) };
        var tri = new List<int>();
        for (int i = 0; i <= segments; i++)
        {
            float s = Mathf.Lerp(-1f, 1f, i / (float)segments);
            v.Add(new Vector3(s, 0f, 1f));
            uv.Add(new Vector2((s + 1f) * 0.5f, 1f));
            if (i > 0) { tri.Add(0); tri.Add(i); tri.Add(i + 1); }
        }
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    // bright near the lamp, fading out along the beam and toward its edges
    static Texture2D FanTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size, along = (y + 0.5f) / size;
                float edge = Mathf.Clamp01((1f - Mathf.Abs(u * 2f - 1f)) / 0.35f);
                float a = edge * Mathf.Lerp(1f, 0.25f, along) * Mathf.Clamp01((1f - along) / 0.15f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    // ------------------------------------------------------------------ sparks

    static Material sparkMaterial;

    void Spark(Vector3 at, Color color, int count)
    {
        if (at == Vector3.zero) at = transform.position + Vector3.up * 1.3f;
        var go = new GameObject("BossHitSpark");
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.2f; main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
        main.startColor = color;
        main.gravityModifier = 1.5f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.06f;
        if (sparkMaterial == null) sparkMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = ThrallAbility.MakeBlobTexture(32) };
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparkMaterial;
        ps.Play();
    }
}
