using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Room 3: the Armoured Officer's brain (the body and its animations are Sohaila's BossBodyAnimation;
/// his health, armour and the flashlight burn are Ali's combat).
///
/// Starts on BossIntro.onFightStart. He walks slowly at the vampire, sweeping his flashlight from side to side.
///  - In shotgun range he stops and aims for a moment (the tell: dodge sideways now), then fires.
///    Point blank (closeRange) kills; the damage falls off to farDamage at farRange. Every shot is followed
///    by the pump, and after shellsPerReload shots he stops to reload (the opening).
///  - Close up he bashes with the stock: bashDamage and a knockback.
/// Hit / ArmorBreak (Ali) interrupt him: he waits until the body is free again.
/// When the boss falls (Level2Director.onBossDefeated) he dies and stops. ResetForRespawn (CP_3b_Boss.onRespawnHere)
/// puts him back where he stepped out of the garage and the fight starts over.
/// </summary>
[RequireComponent(typeof(BossBodyAnimation))]
public class ArmouredOfficerAI : MonoBehaviour
{
    [Header("Moving")]
    public float walkSpeed = 1.4f;
    [Tooltip("Degrees per second he can turn: slow and heavy, so the vampire can get round him.")]
    public float turnSpeed = 90f;
    [Tooltip("How far the flashlight sweeps either side while he walks (degrees).")]
    public float sweepAngle = 20f;
    public float sweepSpeed = 1.2f;
    [Tooltip("Where he stands when the fight starts over after the vampire died (where he stepped out of the garage).")]
    public Vector3 fightStart = new Vector3(82.5f, 0f, 15f);

    [Header("Shotgun")]
    public float fireRange = 12f;
    [Tooltip("Seconds he stands still aiming before the blast: the window to dodge.")]
    public float aimTime = 0.7f;
    public float fireInterval = 2.5f;
    public int shellsPerReload = 4;
    [Tooltip("The blast hits whatever is within this many degrees of where he points.")]
    public float spread = 12f;
    [Tooltip("Closer than this the blast kills (it takes all his blood).")]
    public float closeRange = 4f;
    public float farRange = 10f;
    [Tooltip("Damage at farRange and beyond.")]
    public float farDamage = 15f;

    [Header("Bash")]
    public float bashRange = 2.2f;
    public float bashCooldown = 3f;
    public float bashDamage = 25f;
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

    BossBodyAnimation body;
    NavMeshAgent agent;
    VampireController vampire;
    VampireBlood blood;
    AudioSource sfx, steps;
    Light flash;
    int shells;
    float nextShot, nextBash, sweepClock;
    bool aiming;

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

    /// <summary>The intro is over: the fight is on.</summary>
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

    /// <summary>For Ali's combat: the clank of a blow landing on the armour.</summary>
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
        aiming = false;
        StopAllCoroutines();
        Walk(false);
    }

    void Update()
    {
        if (!Fighting || vampire == null) return;
        if (body.IsDead) { StopAll(); return; }
        if (vampire.IsDead || body.IsBusy) { Walk(false); return; }   // he waits out a flinch, an armour break or his own attack
        if (aiming) return;

        Vector3 to = Flat(vampire.transform.position - transform.position);
        float distance = to.magnitude;
        float facing = Vector3.Angle(transform.forward, to);

        if (shells <= 0) { Walk(false); body.Reload(); return; }

        if (distance <= bashRange)
        {
            Walk(false);
            Turn(to, 0f);
            if (Time.time >= nextBash && facing < 30f && body.Bash()) nextBash = Time.time + bashCooldown;
            return;
        }

        if (distance <= fireRange && Time.time >= nextShot && facing < 30f && ClearShot())
        {
            Walk(false);
            StartCoroutine(AimAndFire());
            return;
        }

        // advance, the flashlight sweeping the yard
        sweepClock += Time.deltaTime * sweepSpeed;
        Turn(to, Mathf.Sin(sweepClock) * sweepAngle);
        Walk(true);
    }

    IEnumerator AimAndFire()
    {
        aiming = true;
        for (float t = 0f; t < aimTime; t += Time.deltaTime)
        {
            if (body.IsBusy || vampire.IsDead) { aiming = false; yield break; }   // knocked out of his aim
            Turn(Flat(vampire.transform.position - transform.position), 0f, 0.6f);
            yield return null;
        }
        if (body.Fire()) { nextShot = Time.time + fireInterval; shells--; }
        aiming = false;
    }

    void Turn(Vector3 to, float offset, float speedScale = 1f)
    {
        if (to.sqrMagnitude < 0.0001f) return;
        Quaternion want = Quaternion.LookRotation(to) * Quaternion.Euler(0f, offset, 0f);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * speedScale * Time.deltaTime);
    }

    void Walk(bool on)
    {
        body.SetSpeed(on ? walkSpeed : 0f);
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = !on;
            if (on) agent.SetDestination(vampire.transform.position);
            else agent.velocity = Vector3.zero;
        }
        else if (on) transform.position += transform.forward * walkSpeed * Time.deltaTime;   // shortcut: no NavMesh under him, walks straight
        if (on && stepsLoop != null && !steps.isPlaying) steps.Play();
        else if (!on && steps.isPlaying) steps.Stop();
    }

    // nothing solid between his gun and the vampire
    bool ClearShot()
    {
        Vector3 from = transform.position + Vector3.up * 1.4f + transform.forward * 0.8f;
        Vector3 at = vampire.transform.position + Vector3.up * 1f;
        if (!Physics.Linecast(from, at, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)) return true;
        return hit.transform.IsChildOf(vampire.transform);
    }

    void OnFired()
    {
        if (blastSound != null) sfx.PlayOneShot(blastSound, volume);
        StartCoroutine(MuzzleFlash());
        if (shells > 0 && pumpSound != null) StartCoroutine(PlayLater(pumpSound, 0.55f));

        Vector3 to = Flat(vampire.transform.position - transform.position);
        float distance = to.magnitude;
        if (vampire.IsDead || distance > fireRange || Vector3.Angle(transform.forward, to) > spread || !ClearShot()) return;
        float lethal = blood != null ? blood.maxBlood : 100f;
        Hurt(Mathf.Lerp(lethal, farDamage, Mathf.InverseLerp(closeRange, farRange, distance)));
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
        Gizmos.DrawWireSphere(transform.position, closeRange);
        Gizmos.DrawWireSphere(transform.position, bashRange);
    }
}
