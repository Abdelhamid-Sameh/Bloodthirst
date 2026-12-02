using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Room 3: the Armoured Officer's brain (the body and its animations are BossBodyAnimation; health, armour, phases and the
/// flashlight burn are BossCombat).
///
/// He only knows where the vampire is when he SEES him: inside his field of view (viewAngle), in range, with nothing solid
/// in between, or very close behind him (hearRange). Hitting him also gives the vampire away (Alert).
///  - Seeing him: he turns toward him (slowly, turnSpeed) and walks at him. In shotgun range, with a clear line, he stops
///    and aims for aimTime (the tell: move sideways), then fires. Close up he bashes with the stock (bashDamage, knockback).
///    After shellsPerReload shots he reloads (the opening).
///  - Lost him (out of sight for loseSightAfter seconds): he walks to where he last saw him and looks around there,
///    sweeping his flashlight, until he sees him again. That is the moment to get behind him.
/// The shotgun is stopped by anything solid between them (a bin, a crate, sandbags): it is aimed at the vampire's waist.
/// A flinch, an armour break or a stun (BossBodyAnimation busy) interrupts him. When the boss falls (onBossDefeated) he
/// dies and stops. ResetForRespawn (CP_3b_Boss.onRespawnHere) puts him back at the garage and the fight starts over.
/// </summary>
[RequireComponent(typeof(BossBodyAnimation))]
public class ArmouredOfficerAI : MonoBehaviour
{
    [Header("Moving")]
    public float walkSpeed = 1.4f;
    [Tooltip("Degrees per second he can turn: slow and heavy, so the vampire can get round him.")]
    public float turnSpeed = 75f;
    [Tooltip("Where he stands when the fight starts over after the vampire died (where he stepped out of the garage).")]
    public Vector3 fightStart = new Vector3(82.5f, 0f, 15f);

    [Header("Seeing")]
    [Tooltip("Width of his field of view (degrees). Outside it he does not see the vampire.")]
    public float viewAngle = 120f;
    public float sightRange = 30f;
    [Tooltip("He notices the vampire this close whatever the direction (footsteps, breath).")]
    public float hearRange = 1.6f;
    [Tooltip("Seconds out of sight before he loses him and goes looking.")]
    public float loseSightAfter = 2f;
    [Tooltip("How far he sweeps his flashlight either side while searching (degrees).")]
    public float searchSweep = 70f;

    [Header("Shotgun")]
    public float fireRange = 12f;
    [Tooltip("Seconds he stands still aiming before the blast: the window to dodge.")]
    public float aimTime = 0.7f;
    public float fireInterval = 2.5f;
    public int shellsPerReload = 4;
    [Tooltip("The blast hits whatever is within this many degrees of where he points.")]
    public float spread = 12f;
    [Tooltip("Closer than this the blast does closeDamage.")]
    public float closeRange = 4f;
    [Tooltip("Damage point blank (the vampire has 100 blood).")]
    public float closeDamage = 40f;
    public float farRange = 10f;
    [Tooltip("Damage at farRange and beyond.")]
    public float farDamage = 10f;
    [Tooltip("Height on the vampire the shot is aimed at: cover taller than this (bins, crates, sandbags) stops it.")]
    public float aimHeight = 0.8f;

    [Header("Bash")]
    public float bashRange = 2.2f;
    public float bashCooldown = 3f;
    public float bashDamage = 15f;
    public float knockback = 3f;

    [Header("Sounds")]
    public AudioClip blastSound;
    public AudioClip pumpSound;
    public AudioClip flashlightClick;
    public AudioClip armourClank;
    public AudioClip stepsLoop;
    [Range(0f, 1f)] public float volume = 0.9f;

    [Header("Flashlight")]
    [Tooltip("The beam (BeamLight under the flashlight). Off until the fight starts, then clicked on.")]
    public Light beam;

    public bool Fighting { get; private set; }
    /// <summary>He can see the vampire right now (or lost him less than loseSightAfter ago).</summary>
    public bool Tracking { get; private set; }

    BossBodyAnimation body;
    NavMeshAgent agent;
    VampireController vampire;
    VampireBlood blood;
    AudioSource sfx, steps;
    Light flash;
    int shells;
    float nextShot, nextBash, lastSeenTime = -99f, searchClock;
    Vector3 lastSeenAt;
    bool aiming, hasLastSeen;

    void Awake()
    {
        body = GetComponent<BossBodyAnimation>();
        agent = GetComponent<NavMeshAgent>();
        if (agent != null) { agent.updateRotation = false; agent.speed = walkSpeed; agent.enabled = false; }
        sfx = MakeSource(false);
        steps = MakeSource(true);
        steps.clip = stepsLoop;
        shells = shellsPerReload;
        body.Fired += OnFired;
        body.BashImpact += OnBashImpact;
        body.ReloadDone += OnReloadDone;
        if (beam != null) beam.enabled = false;
    }

    void Start()
    {
        var director = Level2Director.Instance;
        if (director == null) return;
        vampire = director.vampire;
        blood = vampire != null ? vampire.GetComponent<VampireBlood>() : null;
        director.onBossDefeated.AddListener(OnDefeated);
        var intro = FindFirstObjectByType<BossIntro>();
        if (intro != null) intro.onFightStart.AddListener(Begin);
    }

    AudioSource MakeSource(bool loop)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = loop;
        s.spatialBlend = 1f;
        s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = 8f;
        s.maxDistance = 60f;
        s.volume = volume;
        return s;
    }

    /// <summary>The intro is over: the fight is on (he has just seen the vampire).</summary>
    public void Begin()
    {
        if (Fighting || body.IsDead) return;
        Fighting = true;
        shells = shellsPerReload;
        nextShot = Time.time + 1.5f;   // a breath before the first shot
        nextBash = Time.time;
        if (agent != null) { agent.enabled = true; agent.Warp(transform.position); }
        if (flashlightClick != null) sfx.PlayOneShot(flashlightClick, volume);
        if (beam != null) beam.enabled = true;
        if (vampire != null) Spot();
    }

    /// <summary>The vampire died in the fight and gets up at CP_3b_Boss: back to the start of the fight.</summary>
    public void ResetForRespawn()
    {
        if (body.IsDead) return;
        StopAll();
        body.ResetBody();
        if (agent != null) agent.enabled = false;
        transform.position = fightStart;
        if (vampire != null) transform.rotation = Quaternion.LookRotation(Flat(vampire.transform.position - fightStart));
        var intro = FindFirstObjectByType<BossIntro>();
        if (intro != null) BossBar.Show(intro.bossName, intro.bossMaxHealth);
        StartCoroutine(BeginAfter(1.5f));
    }

    IEnumerator BeginAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        Begin();
    }

    /// <summary>Something gave the vampire away (a blow, a bite, an explosion): he knows where he is now.</summary>
    public void Alert()
    {
        if (vampire != null && Fighting) Spot();
    }

    /// <summary>For BossCombat: the clank of a blow landing on the armour.</summary>
    public void PlayClank()
    {
        if (armourClank != null) sfx.PlayOneShot(armourClank, volume);
    }

    void OnDefeated()
    {
        StopAll();
        if (beam != null) beam.enabled = false;
        body.Die();
    }

    void StopAll()
    {
        Fighting = false;
        Tracking = false;
        aiming = false;
        hasLastSeen = false;
        StopAllCoroutines();
        Walk(false, transform.position);
    }

    // ------------------------------------------------------------------ seeing

    void Spot()
    {
        lastSeenAt = vampire.transform.position;
        lastSeenTime = Time.time;
        hasLastSeen = true;
    }

    /// <summary>Is the vampire in front of him, in range, with nothing solid between his eyes and the vampire?</summary>
    bool CanSee()
    {
        Vector3 to = Flat(vampire.transform.position - transform.position);
        float d = to.magnitude;
        if (d <= hearRange) return true;
        if (d > sightRange || Vector3.Angle(transform.forward, to) > viewAngle * 0.5f) return false;
        return Clear(transform.position + Vector3.up * 1.7f, vampire.transform.position + Vector3.up * 1.2f);
    }

    // nothing solid between two points (people and the two of them do not count)
    bool Clear(Vector3 from, Vector3 to)
    {
        Vector3 dir = to - from;
        float d = dir.magnitude;
        if (d < 0.01f) return true;
        foreach (RaycastHit h in Physics.RaycastAll(from, dir / d, d, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(vampire.transform)) continue;
            if (h.collider.GetComponentInParent<PoliceAI>() != null || h.collider.GetComponentInParent<HumanAI>() != null) continue;
            return false;
        }
        return true;
    }

    /// <summary>A clear shot: from his gun to the vampire's waist, so cover he stands behind stops it.</summary>
    bool ClearShot()
    {
        return Clear(transform.position + Vector3.up * 1.4f + transform.forward * 0.6f, vampire.transform.position + Vector3.up * aimHeight);
    }

    // ------------------------------------------------------------------ thinking

    void Update()
    {
        if (!Fighting || vampire == null) return;
        if (body.IsDead) { StopAll(); return; }
        if (vampire.IsDead || body.IsBusy) { Walk(false, transform.position); return; }   // a flinch, an armour break, a stun, or his own attack
        if (aiming) return;

        bool sees = CanSee();
        if (sees) Spot();
        Tracking = hasLastSeen && Time.time - lastSeenTime < loseSightAfter;

        if (Tracking) Hunt(sees);
        else Search();
    }

    void Hunt(bool sees)
    {
        if (shells <= 0) { Walk(false, transform.position); body.Reload(); return; }

        Vector3 to = Flat(vampire.transform.position - transform.position);
        float distance = to.magnitude;
        float facing = Vector3.Angle(transform.forward, to);

        if (sees && distance <= bashRange)
        {
            Walk(false, transform.position);
            Turn(to);
            if (Time.time >= nextBash && facing < 30f && body.Bash()) nextBash = Time.time + bashCooldown;
            return;
        }

        if (sees && distance <= fireRange && Time.time >= nextShot && facing < 25f && ClearShot())
        {
            Walk(false, transform.position);
            StartCoroutine(AimAndFire());
            return;
        }

        // close in on him (or on where he just vanished), turning toward him as he goes
        Walk(distance > bashRange * 0.8f, sees ? vampire.transform.position : lastSeenAt);
        Turn(sees ? to : Flat(lastSeenAt - transform.position));
    }

    // lost him: walk to where he was last seen, then stand there sweeping the flashlight
    void Search()
    {
        if (!hasLastSeen) { Walk(false, transform.position); LookAround(); return; }
        Vector3 to = Flat(lastSeenAt - transform.position);
        if (to.magnitude > 1.2f)
        {
            Walk(true, lastSeenAt);
            FaceWalk();
            return;
        }
        Walk(false, transform.position);
        LookAround();
    }

    // turns slowly left and right around where he stands
    void LookAround()
    {
        searchClock += Time.deltaTime;
        float yawSpeed = Mathf.Cos(searchClock * 0.9f) * searchSweep * 0.9f;   // degrees per second: a slow sweep of about +-searchSweep
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y + Mathf.Clamp(yawSpeed, -turnSpeed, turnSpeed) * Time.deltaTime, 0f);
    }

    IEnumerator AimAndFire()
    {
        aiming = true;
        for (float t = 0f; t < aimTime; t += Time.deltaTime)
        {
            if (body.IsBusy || vampire.IsDead) { aiming = false; yield break; }   // knocked out of his aim
            if (CanSee()) { Spot(); Turn(Flat(vampire.transform.position - transform.position), 0.6f); }
            yield return null;
        }
        if (body.Fire()) { nextShot = Time.time + fireInterval; shells--; }
        aiming = false;
    }

    void Turn(Vector3 to, float speedScale = 1f)
    {
        if (to.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * speedScale * Time.deltaTime);
    }

    // face the way he is walking (searching: he looks ahead, not back over his shoulder)
    void FaceWalk()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh && agent.desiredVelocity.sqrMagnitude > 0.01f) Turn(Flat(agent.desiredVelocity));
    }

    void Walk(bool on, Vector3 destination)
    {
        body.SetSpeed(on ? walkSpeed : 0f);
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = !on;
            if (on) agent.SetDestination(destination);
            else agent.velocity = Vector3.zero;
        }
        else if (on) transform.position += Flat(destination - transform.position).normalized * walkSpeed * Time.deltaTime;   // shortcut: no NavMesh under him, walks straight
        if (on && stepsLoop != null && !steps.isPlaying) steps.Play();
        else if (!on && steps.isPlaying) steps.Stop();
    }

    // ------------------------------------------------------------------ hurting the vampire

    void OnFired()
    {
        if (blastSound != null) sfx.PlayOneShot(blastSound, volume);
        StartCoroutine(MuzzleFlash());
        if (shells > 0 && pumpSound != null) StartCoroutine(PlayLater(pumpSound, 0.55f));

        Vector3 to = Flat(vampire.transform.position - transform.position);
        float distance = to.magnitude;
        if (vampire.IsDead || distance > fireRange || Vector3.Angle(transform.forward, to) > spread || !ClearShot()) return;   // missed, or the cover took it
        Hurt(Mathf.Lerp(closeDamage, farDamage, Mathf.InverseLerp(closeRange, farRange, distance)));
    }

    void OnBashImpact()
    {
        Vector3 to = Flat(vampire.transform.position - transform.position);
        if (vampire.IsDead || to.magnitude > bashRange + 0.6f || Vector3.Angle(transform.forward, to) > 60f) return;
        if (armourClank != null) sfx.PlayOneShot(armourClank, volume * 0.6f);
        if (Hurt(bashDamage)) StartCoroutine(KnockBack(to.normalized));
    }

    void OnReloadDone()
    {
        shells = shellsPerReload;
        if (pumpSound != null) sfx.PlayOneShot(pumpSound, volume);
    }

    // true if the hit counted (house rule: no damage while he is committed to an action or just got up)
    bool Hurt(float amount)
    {
        if (vampire.IsBusy || vampire.IsSpawnProtected) return false;
        vampire.OnHurt();
        if (blood != null) blood.TakeDamage(amount);
        else
        {
            var health = vampire.GetComponent<VampireHealth>();
            if (health != null) health.TakeDamage(amount);
        }
        return true;
    }

    IEnumerator KnockBack(Vector3 direction)
    {
        var controller = vampire.GetComponent<CharacterController>();
        const float time = 0.25f;
        for (float t = 0f; t < time && controller != null && !vampire.IsDead; t += Time.deltaTime)
        {
            controller.Move(direction * (knockback / time) * Time.deltaTime);
            yield return null;
        }
    }

    IEnumerator MuzzleFlash()
    {
        if (flash == null)
        {
            Transform at = body.muzzle != null ? body.muzzle : transform;
            flash = new GameObject("MuzzleFlash").AddComponent<Light>();
            flash.transform.SetParent(at, false);
            flash.type = LightType.Point;
            flash.color = new Color(1f, 0.75f, 0.4f);
            flash.range = 9f;
            flash.intensity = 6f;
        }
        flash.enabled = true;
        yield return new WaitForSeconds(0.07f);
        flash.enabled = false;
    }

    IEnumerator PlayLater(AudioClip clip, float delay)
    {
        yield return new WaitForSeconds(delay);
        sfx.PlayOneShot(clip, volume);
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.4f, 0.2f);
        Gizmos.DrawWireSphere(transform.position, fireRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, bashRange);
        Gizmos.color = Color.yellow;
        Vector3 l = Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * transform.forward, r = Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * transform.forward;
        Gizmos.DrawRay(transform.position + Vector3.up, l * sightRange);
        Gizmos.DrawRay(transform.position + Vector3.up, r * sightRange);
        if (hasLastSeen) Gizmos.DrawWireSphere(lastSeenAt, 0.5f);
    }
}
