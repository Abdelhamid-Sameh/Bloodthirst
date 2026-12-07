using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Police officer for the Enemies_pathfinding scene.
///
/// 1. Stands still until the vampire moves.
/// 2. Once the vampire moves, walks (NavMesh) to a spot close to him that has a clear line of fire.
/// 3. Stops there, turns to face him and shoots at him with its gun.
/// 4. If the vampire runs away, gets too close, or ducks behind something, it picks a new spot.
/// 5. Dies when the vampire bites it (see VampireBite).
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class PoliceAI : MonoBehaviour
{
    public enum State { Idle, Moving, Shooting, Captured, Dead, Melee }

    [Header("Current State (read only)")]
    public State currentState = State.Idle;

    [Header("Target")]
    [Tooltip("The vampire. Empty = the object tagged Player.")]
    public Transform vampire;
    [Tooltip("Officers further away than this do not react to the vampire moving. They also need a clear line of sight to him.")]
    public float reactionDistance = 22f;
    [Tooltip("How fast the vampire must move (units per second) to wake the officer up.")]
    public float movementThreshold = 0.3f;
    [Tooltip("Seconds the officer keeps fighting after the vampire stops moving. 0 = never stands down.")]
    public float standDownTime = 0f;
    [Tooltip("Optional. While the vampire is inside this volume (Level 2: locked in his cell behind the bars) the officer watches but never reacts or shoots. Empty = always reacts.")]
    public Collider holdFireWhileVampireInside;
    [Tooltip("Blood Leap may pick this officer as its target (normally it reaches humans only). Level 2: the watch officer outside cell 1.")]
    public bool bloodLeapTarget;

    [Header("Movement")]
    public float moveSpeed = 3.5f;
    [Tooltip("If the vampire is closer than this, the officer backs off to a better spot.")]
    public float tooCloseDistance = 2f;
    [Tooltip("Preferred distance range from the vampire when shooting.")]
    public float minCombatDistance = 4f;
    public float maxCombatDistance = 8f;
    [Tooltip("When the vampire moves this far away from the spot the officer chose, the officer picks a new spot.")]
    public float repositionDistance = 3f;

    [Header("Health (melee fights)")]
    [Tooltip("The officer's health. The vampire's fight attacks wear it down and can kill him, but only a bite gives the vampire blood.")]
    public float maxHealth = 70f;
    [Tooltip("The vampire can only bite this officer once his health is at or below this fraction of maxHealth (0.4 = 40%). Weaken him with the fight first. 1 = can always be bitten.")]
    [Range(0f, 1f)] public float biteHealthFraction = 0.4f;
    [Tooltip("Level 2 watch officer: the vampire can bite him even at full health (normally only officers at or below the health fraction above can be bitten).")]
    public bool bitableAtFullHealth = false;
    [Tooltip("Seconds the officer cannot shoot after being hit.")]
    public float hitStaggerTime = 0.6f;
    [Tooltip("How far a hit pushes the officer back.")]
    public float knockbackDistance = 0.05f;
    [Tooltip("Minimum seconds between two hit-reaction animations, so a fast combo does not restart the reaction on every blow.")]
    public float hitRetriggerDelay = 1.0f;

    [Header("Melee & shield")]
    [Tooltip("Turn on to let this officer punch the vampire when he gets close and raise his shield (body block) when the vampire attacks him.")]
    public bool enableMelee = false;
    [Tooltip("If the vampire is closer than this, the officer fights him with his fists instead of backing off to shoot.")]
    public float meleeRange = 2f;
    [Tooltip("Damage of one punch.")]
    public float meleeDamage = 8f;
    [Tooltip("Seconds between two punches.")]
    public float meleeInterval = 1.4f;
    [Tooltip("Seconds into the punch animation when the fist lands.")]
    public float punchHitTime = 0.32f;
    [Tooltip("How long one punch keeps him busy (the length of the punch animation).")]
    public float punchDuration = 1f;
    [Tooltip("Chance (0-1) that he decides to raise his shield when the vampire starts an attack on him. 1 = every attack, 0 = never. (When he actually raises it is random: see Block Reaction Min / Max.)")]
    [Range(0f, 1f)] public float blockChance = 0.6f;
    [Tooltip("The longest the shield stays up (seconds). Each time it is a random length between Block Duration Min and this. The body block animation lasts 3.4 s.")]
    public float blockDuration = 3f;
    [Tooltip("The shortest wait (seconds) after lowering the shield before he can raise it again. Each time it is a random wait between this and Block Cooldown Max.")]
    public float blockCooldown = 2f;
    [Tooltip("He does not raise the shield the instant the vampire attacks. After deciding to, he reacts after a random time between Block Reaction Min and Max (seconds), so sometimes the first blows land before the shield is up.")]
    public float blockReactionMin = 0.1f;
    public float blockReactionMax = 1.0f;
    [Tooltip("The shortest the shield stays up (seconds). The longest is Block Duration.")]
    public float blockDurationMin = 1.2f;
    [Tooltip("The longest wait (seconds) after lowering the shield before he can raise it again. The shortest is Block Cooldown.")]
    public float blockCooldownMax = 4f;
    [Tooltip("Chance (0-1) that an officer who is not guarding raises his shield after a blow lands on him. 0 = he only guards when the vampire starts an attack.")]
    [Range(0f, 1f)] public float blockWhenHitChance = 0.25f;

    [Tooltip("While the shield is up, blows only do this fraction of their damage and do not make him flinch.")]
    [Range(0f, 1f)] public float blockedDamageMultiplier = 0.25f;

    [Header("Shooting")]
    [Tooltip("Where shots come from. Empty = the child called Gun.")]
    public Transform gun;
    public float fireInterval = 1.2f;
    public float damage = 10f;
    [Tooltip("Chance (0-1) that a shot hits the vampire.")]
    [Range(0f, 1f)] public float hitChance = 0.6f;
    public float aimTurnSpeed = 360f;
    [Tooltip("Optional gunshot sound.")]
    public AudioClip shotSound;
    [Range(0f, 1f)] public float shotVolume = 0.8f;

    static readonly List<PoliceAI> all = new List<PoliceAI>();

    // Fairness: at most maxShooters officers fire at the vampire at once, each for a few seconds, then they hand over.
    // The rest keep aiming and repositioning, so a crowd of police is a threat without being a wall of bullets.
    public static int maxShooters = 2;
    static readonly List<PoliceAI> shooters = new List<PoliceAI>();
    float tokenUntil, tokenCooldownUntil;

    bool TryHoldFireToken()
    {
        if (shooters.Contains(this))
        {
            if (Time.time <= tokenUntil) return true;
            ReleaseFireToken();
            tokenCooldownUntil = Time.time + 1.5f;
            return false;
        }
        if (Time.time < tokenCooldownUntil) return false;
        shooters.RemoveAll(s => s == null || !s.isActiveAndEnabled || s.currentState == State.Dead || s.currentState == State.Captured);
        if (shooters.Count >= maxShooters) return false;
        shooters.Add(this);
        tokenUntil = Time.time + 4f;
        return true;
    }

    void ReleaseFireToken() => shooters.Remove(this);

    /// <summary>False once the officer is dead.</summary>
    public bool IsAlive => currentState != State.Dead;
    public bool IsEngaged => engaged;
    /// <summary>Held still for a moment (staggered by a hit, or HoldForFight while the vampire closes in).</summary>
    public bool IsHeld => Time.time < staggerUntil;
    /// <summary>True if the vampire can hit this officer in a fight: not dead and not already grabbed.</summary>
    /// <summary>True once the vampire has turned this officer into his thrall (see ThrallAbility): he fights for the vampire and can no longer be hit or bitten by him.</summary>
    public bool IsThrall { get; set; }
    public bool CanBeHit => currentState != State.Captured && currentState != State.Dead && !IsThrall;
    /// <summary>Health as a fraction of maxHealth (1 = untouched).</summary>
    public float HealthFraction => health < 0f ? 1f : Mathf.Clamp01(health / Mathf.Max(maxHealth, 0.01f));
    /// <summary>True once the fight has worn him down far enough for a bite to finish him.</summary>
    public bool IsWeakEnoughToBite => HealthFraction <= biteHealthFraction;
    /// <summary>True if the vampire is allowed to grab and bite this officer: not dead, not grabbed, and weakened enough.</summary>
    public bool CanBeBitten => CanBeHit && (IsWeakEnoughToBite || bitableAtFullHealth);

    NavMeshAgent agent;
    Collider[] ownColliders;
    VampireHealth vampireHealth;
    VampireBlood vampireBlood;
    Collider vampireCollider;
    LineRenderer tracer;
    Light muzzleFlash;
    Animator animator;
    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int AimingHash = Animator.StringToHash("Aiming");
    static readonly int ShootHash = Animator.StringToHash("Shoot");
    static readonly int DieHash = Animator.StringToHash("Die");
    static readonly int HitHash = Animator.StringToHash("Hit");
    static readonly int PunchHash = Animator.StringToHash("Punch");
    static readonly int BlockingHash = Animator.StringToHash("Blocking");
    bool hasPunchAnim, hasBlockAnim;
    bool isPunching, wasVampireBusy;
    float punchEndTime, nextMeleeTime, blockUntil, nextBlockTime;
    float pendingBlockAt, nextBlockRollTime;   // pendingBlockAt: when the shield goes up (0 = no guard planned)

    bool hasHitAnim;
    float nextHitAnimTime;
    float staggerUntil;
    bool wasStaggered;
    float tracerHideTime;

    bool engaged;
    Vector3 lastVampirePos;
    float lastMoveTime;
    float nextFireTime;
    bool hasSpot;
    Vector3 spot;
    Vector3 spotVampirePos;
    float repathTimer;
    bool warnedNoHealth;
    float health = -1f; // -1 = not set yet, becomes maxHealth on the first hit
    VampireController vampireController;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.speed = moveSpeed;
        currentState = State.Idle; // always start calm, whatever was saved in the scene
        ownColliders = GetComponentsInChildren<Collider>(true);
        if (gun == null) gun = transform.Find("Gun");
        BuildEffects();
        animator = GetComponentInChildren<Animator>();
        if (animator != null)
            foreach (AnimatorControllerParameter p in animator.parameters)
                if (p.type == AnimatorControllerParameterType.Trigger && p.name == "Hit") hasHitAnim = true;
                else if (p.type == AnimatorControllerParameterType.Trigger && p.name == "Punch") hasPunchAnim = true;
                else if (p.type == AnimatorControllerParameterType.Bool && p.name == "Blocking") hasBlockAnim = true;
    }

    // Feeds the animator: how fast the officer walks, and whether he is aiming his gun.
    void LateUpdate()
    {
        if (animator == null || currentState == State.Dead) return;
        float speed = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh) speed = agent.velocity.magnitude;
        animator.SetFloat(SpeedHash, speed, 0.1f, Time.deltaTime);
        animator.SetBool(AimingHash, currentState == State.Shooting);
        if (hasBlockAnim) animator.SetBool(BlockingHash, enableMelee && Time.time < blockUntil && currentState != State.Captured);
    }

    void OnEnable() { all.Add(this); }
    void OnDisable() { all.Remove(this); ReleaseFireToken(); }

    void Start()
    {
        if (vampire == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) vampire = player.transform;
        }
        if (vampire != null)
        {
            vampireHealth = vampire.GetComponent<VampireHealth>();
            vampireBlood = vampire.GetComponent<VampireBlood>();
            vampireCollider = vampire.GetComponent<Collider>();
            vampireController = vampire.GetComponent<VampireController>();
            lastVampirePos = vampire.position;
        }

        if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            agent.Warp(hit.position);
        if (!agent.isOnNavMesh)
            Debug.LogWarning(name + ": is not standing on the NavMesh, so it cannot walk. Bake the NavMesh again.", this);

        StopMoving();
    }

    void Update()
    {
        if (currentState == State.Dead || currentState == State.Captured || vampire == null) return;

        // A planned guard goes up after the officer's reaction time (this runs even while he is held still for the fight).
        if (pendingBlockAt > 0f && Time.time >= pendingBlockAt)
        {
            pendingBlockAt = 0f;
            if (enableMelee) StartBlock();
        }


        if (tracer.enabled && Time.time >= tracerHideTime)
        {
            tracer.enabled = false;
            muzzleFlash.enabled = false;
        }

        // Staggered by a hit: he stands still and cannot shoot until his hit reaction has finished.
        if (Time.time < staggerUntil || IsInHitReaction())
        {
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
            if (enableMelee && Time.time < blockUntil) FaceVampire();
            wasStaggered = true;
            return;
        }
        if (wasStaggered)
        {
            wasStaggered = false;
            hasSpot = false; // pick a fresh spot now that he can move again
            if (agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
        }

        if (vampireHealth != null && vampireHealth.IsDead)
        {
            // The vampire is down: stop fighting.
            engaged = false;
            StopMoving();
            currentState = State.Idle;
            lastVampirePos = vampire.position;
            return;
        }

        // Bursting in through a door: he walks right out of it first and only fights once he is out in the open,
        // so nobody shoots from the dark behind a gate (SquadOfThree.ExitThrough).
        if (exiting)
        {
            if (Time.time >= exitUntil || FlatDistance(transform.position, exitPoint) < 0.8f || !agent.enabled || !agent.isOnNavMesh) exiting = false;
            else
            {
                ReleaseFireToken();
                currentState = State.Moving;
                agent.isStopped = false;
                if (!agent.hasPath || (agent.destination - exitPoint).sqrMagnitude > 0.25f) agent.SetDestination(exitPoint);
                lastVampirePos = vampire.position;
                return;
            }
        }

        // Locked in his cell: the watch officer keeps calm and holds fire until the vampire is out.
        if (VampireInHoldFireZone())
        {
            if (engaged || currentState != State.Idle) { engaged = false; StopMoving(); currentState = State.Idle; }
            ReleaseFireToken();
            lastVampirePos = vampire.position;
            return;
        }

        WatchVampire();
        if (!engaged) return;
        if (enableMelee && HandleMelee()) return;
        if (TryFightThrall()) return; // THRALL: shoot at the vampire's thralls too (Shadow Bite ability)


        Vector3 aim = AimPoint();
        float distance = FlatDistance(transform.position, vampire.position);
        bool goodDistance = distance >= tooCloseDistance && distance <= maxCombatDistance + 1f;
        bool canShoot = goodDistance && ClearShot(GunPosition(), aim);

        if (canShoot)
        {
            if (currentState != State.Shooting)
            {
                StopMoving();
                currentState = State.Shooting;
                hasSpot = false;
            }
            FaceVampire();
            if (Time.time >= nextFireTime && !VampireProtected && TryHoldFireToken()) Fire(aim);   // hold fire while he climbs out of a coffin
        }
        else
        {
            ReleaseFireToken();
            currentState = State.Moving;
            MoveToCombatSpot();
        }
    }

    // ------------------------------------------------------------ reacting to the vampire

    /// <summary>Level 2's watch officer while the vampire is still locked in his cell: no bite or blow reaches him through the bars, only Blood Leap.</summary>
    public bool VampireBehindBars => bloodLeapTarget && VampireInHoldFireZone();

    /// <summary>True while the vampire stands inside holdFireWhileVampireInside (e.g. his cell).</summary>
    public bool VampireInHoldFireZone()
    {
        if (holdFireWhileVampireInside == null || vampire == null || !holdFireWhileVampireInside.enabled) return false;
        return holdFireWhileVampireInside.bounds.Contains(vampire.position + Vector3.up * 0.5f);
    }

    /// <summary>Wakes the officer up when the vampire moves.</summary>
    void WatchVampire()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 flatDelta = vampire.position - lastVampirePos;
        flatDelta.y = 0f;
        lastVampirePos = vampire.position;

        bool vampireMoving = flatDelta.magnitude / dt > movementThreshold;
        if (vampireMoving && !engaged && FlatDistance(transform.position, vampire.position) <= reactionDistance
            && ClearShot(transform.position + Vector3.up * 1.6f, AimPoint()))   // he has to actually see him
        {
            engaged = true;
            lastMoveTime = Time.time;
        }

        if (engaged && standDownTime > 0f && Time.time - lastMoveTime > standDownTime)
        {
            engaged = false;
            StopMoving();
            currentState = State.Idle;
        }
    }

    // ------------------------------------------------------------ walking

    void MoveToCombatSpot()
    {
        if (!agent.enabled || !agent.isOnNavMesh) return;

        repathTimer -= Time.deltaTime;
        bool arrived = hasSpot && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.2f;
        bool vampireMovedAway = hasSpot && FlatDistance(vampire.position, spotVampirePos) > repositionDistance;
        if (hasSpot && !arrived && !vampireMovedAway) return; // keep walking to the current spot
        if (repathTimer > 0f) return;
        repathTimer = 0.5f;

        agent.isStopped = false;
        agent.speed = moveSpeed;

        if (TryPickCombatSpot(out Vector3 newSpot, out NavMeshPath path))
        {
            spot = newSpot;
            spotVampirePos = vampire.position;
            hasSpot = true;
            agent.SetPath(path);
        }
        else if (NavMesh.SamplePosition(vampire.position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
        {
            // No perfect spot found: just walk toward the vampire.
            spot = hit.position;
            spotVampirePos = vampire.position;
            hasSpot = true;
            agent.SetDestination(hit.position);
        }
    }

    /// <summary>Looks around the vampire for a reachable spot with a clear line of fire.</summary>
    bool TryPickCombatSpot(out Vector3 result, out NavMeshPath path)
    {
        result = default;
        path = new NavMeshPath();

        // Start on the side of the vampire the officer is already on, then fan out left and right.
        Vector3 fromVampire = transform.position - vampire.position;
        fromVampire.y = 0f;
        float baseAngle = Mathf.Atan2(fromVampire.x, fromVampire.z) * Mathf.Rad2Deg;

        for (int i = 0; i < 13; i++)
        {
            float step = ((i + 1) / 2) * 25f * (i % 2 == 0 ? 1f : -1f);
            float distance = Random.Range(minCombatDistance, maxCombatDistance);
            Vector3 candidate = vampire.position + Quaternion.Euler(0f, baseAngle + step, 0f) * Vector3.forward * distance;

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;
            if (FlatDistance(hit.position, vampire.position) < tooCloseDistance) continue;
            if (FlatDistance(hit.position, vampire.position) > maxCombatDistance + 1f) continue;
            if (IsSpotTakenByOtherOfficer(hit.position)) continue;
            if (!ClearShot(hit.position + Vector3.up * 1.3f, AimPoint())) continue;
            if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;

            result = hit.position;
            return true;
        }
        return false;
    }

    bool IsSpotTakenByOtherOfficer(Vector3 position)
    {
        foreach (PoliceAI other in all)
        {
            if (other == this || !other.hasSpot) continue;
            if (FlatDistance(other.spot, position) < 2.5f) return true;
        }
        return false;
    }

    void StopMoving()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            agent.ResetPath();
        }
    }

    void FaceVampire()
    {
        Vector3 look = vampire.position - transform.position;
        look.y = 0f;
        if (look.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), aimTurnSpeed * Time.deltaTime);
    }

    // ------------------------------------------------------------ thralls (added for the Shadow Bite ability)

    /// <summary>
    /// If one of the vampire's thralls is closer than the vampire (or the vampire is out of sight), the officer shoots at the thrall instead.
    /// Returns true while he is busy with a thrall, so the normal logic (which only knows the vampire) skips this frame.
    /// </summary>
    bool TryFightThrall()
    {
        ThrallAI thrall = ThrallAI.NearestTo(transform.position, maxCombatDistance + 3f);
        if (thrall == null) return false;

        float dThrall = FlatDistance(transform.position, thrall.transform.position);
        float dVampire = FlatDistance(transform.position, vampire.position);
        bool vampireInSight = dVampire <= maxCombatDistance + 1f && ClearShot(GunPosition(), AimPoint());
        if (vampireInSight && dVampire <= dThrall) return false;   // the vampire is the nearer target: normal behaviour

        Vector3 aim = thrall.AimPoint;
        Vector3 look = thrall.transform.position - transform.position;
        look.y = 0f;
        bool canShoot = dThrall <= maxCombatDistance + 1f && ClearShotIgnoring(GunPosition(), aim, thrall.transform);
        if (canShoot)
        {
            if (currentState != State.Shooting) { StopMoving(); currentState = State.Shooting; hasSpot = false; }
            if (look.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), aimTurnSpeed * Time.deltaTime);
            if (Time.time >= nextFireTime && TryHoldFireToken()) FireAtThrall(thrall, aim);
        }
        else
        {
            ReleaseFireToken();
            currentState = State.Moving;
            if (agent.enabled && agent.isOnNavMesh)
            {
                repathTimer -= Time.deltaTime;
                if (repathTimer <= 0f)
                {
                    repathTimer = 0.4f;
                    agent.isStopped = false;
                    agent.speed = moveSpeed;
                    agent.SetDestination(thrall.transform.position);
                    hasSpot = false;
                }
            }
        }
        return true;
    }

    void FireAtThrall(ThrallAI thrall, Vector3 aim)
    {
        nextFireTime = Time.time + fireInterval;
        bool hit = Random.value <= hitChance;
        Vector3 end = hit ? aim : aim + Random.onUnitSphere * 0.8f;
        if (hit) thrall.TakeDamage(damage, transform);
        ShowShot(GunPosition(), end);
        if (shotSound != null) PlayShot();
    }

    /// <summary>Like ClearShot, but the thrall being shot at does not count as an obstacle.</summary>
    bool ClearShotIgnoring(Vector3 from, Vector3 to, Transform ignore)
    {
        Vector3 direction = to - from;
        float distance = direction.magnitude;
        if (distance < 0.01f) return true;
        foreach (RaycastHit h in Physics.RaycastAll(from, direction / distance, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(vampire) || t.IsChildOf(ignore)) continue;
            return false;
        }
        return true;
    }

    
// ------------------------------------------------------------ shooting

    Vector3 GunPosition()
    {
        return gun != null ? gun.position : transform.position + Vector3.up * 1.3f;
    }

    Vector3 AimPoint()
    {
        return vampireCollider != null ? vampireCollider.bounds.center : vampire.position + Vector3.up * 0.5f;
    }

    /// <summary>True if nothing (walls, cars, other officers) is between the two points.</summary>
    bool ClearShot(Vector3 from, Vector3 to)
    {
        Vector3 direction = to - from;
        float distance = direction.magnitude;
        if (distance < 0.01f) return true;

        RaycastHit[] hits = Physics.RaycastAll(from, direction / distance, distance, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in hits)
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(vampire)) continue;
            return false;
        }
        return true;
    }

    AudioSource shotSource;

    // Gunshots must carry across the street; PlayClipAtPoint's default log rolloff made them near-silent beyond ~15 m.
    void PlayShot()
    {
        if (shotSource == null)
        {
            shotSource = gameObject.AddComponent<AudioSource>();
            shotSource.playOnAwake = false;
            shotSource.spatialBlend = 1f;
            shotSource.rolloffMode = AudioRolloffMode.Linear;
            shotSource.minDistance = 10f;
            shotSource.maxDistance = 120f;
        }
        shotSource.pitch = Random.Range(0.94f, 1.06f);
        shotSource.PlayOneShot(shotSound, shotVolume);
    }

    void Fire(Vector3 aim)
    {
        nextFireTime = Time.time + fireInterval;
        Vector3 origin = GunPosition();
        // Harder to hit from further away, and a sprinting vampire is twice as hard to hit.
        float chance = hitChance * Mathf.Lerp(1f, 0.5f, Mathf.InverseLerp(4f, maxCombatDistance + 6f, FlatDistance(transform.position, vampire.position)));
        if (vampireController != null && vampireController.IsSprinting) chance *= 0.5f;
        bool hit = Random.value <= chance;
        Vector3 end = aim;

        if (hit)
        {
            // The vampire flinches when a bullet lands (the controller decides if the reaction plays).
            if (vampireController != null) vampireController.OnHurt();
            if (vampireBlood != null) vampireBlood.TakeDamage(damage);
            else if (vampireHealth != null) vampireHealth.TakeDamage(damage);
            else if (!warnedNoHealth)
            {
                warnedNoHealth = true;
                Debug.LogWarning("The vampire has no VampireBlood or VampireHealth component, so shots do no damage.", this);
            }
        }
        else
        {
            // A miss flies past him.
            Vector3 missPoint = aim + Random.onUnitSphere * 0.8f;
            Vector3 dir = (missPoint - origin).normalized;
            end = origin + dir * (Vector3.Distance(origin, aim) + 3f);
        }

        ShowShot(origin, end);
        if (shotSound != null) PlayShot();
    }

    void BuildEffects()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

        GameObject tracerObject = new GameObject("Tracer");
        tracerObject.transform.SetParent(transform, false);
        tracer = tracerObject.AddComponent<LineRenderer>();
        tracer.useWorldSpace = true;
        tracer.positionCount = 2;
        tracer.startWidth = 0.04f;
        tracer.endWidth = 0.02f;
        tracer.material = new Material(shader);
        tracer.startColor = new Color(1f, 0.9f, 0.5f, 1f);
        tracer.endColor = new Color(1f, 0.6f, 0.2f, 0.4f);
        tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tracer.receiveShadows = false;
        tracer.enabled = false;

        GameObject flashObject = new GameObject("MuzzleFlash");
        flashObject.transform.SetParent(gun != null ? gun : transform, false);
        muzzleFlash = flashObject.AddComponent<Light>();
        muzzleFlash.type = LightType.Point;
        muzzleFlash.color = new Color(1f, 0.8f, 0.4f);
        muzzleFlash.range = 5f;
        muzzleFlash.intensity = 4f;
        muzzleFlash.shadows = LightShadows.None;
        muzzleFlash.enabled = false;
    }

    void ShowShot(Vector3 from, Vector3 to)
    {
        tracer.SetPosition(0, from);
        tracer.SetPosition(1, to);
        tracer.enabled = true;
        muzzleFlash.transform.position = from;
        muzzleFlash.enabled = true;
        tracerHideTime = Time.time + 0.07f;

        if (animator != null)
        {
            animator.ResetTrigger(ShootHash);
            animator.SetTrigger(ShootHash);
        }
    }

    // ------------------------------------------------------------ bitten / killed

    /// <summary>Called by the vampire when he grabs this officer. The officer stops, faces him and cannot shoot.</summary>
    public void OnCaptured(Transform biter)
    {
        StopAllCoroutines();
        blockUntil = 0f;
        isPunching = false;
        currentState = State.Captured;
        StopMoving();
        if (agent.enabled) agent.enabled = false;
        SetCollidersEnabled(false);
        HideShot();
        PlayBitten();

        Vector3 look = biter.position - transform.position;
        look.y = 0f;
        if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look);
    }

    /// <summary>Struggles in the vampire's grip (if the controller has a Bitten state); the bite's kill then hands over to Death.</summary>
    void PlayBitten()
    {
        if (animator == null) return;
        bool hasBitten = false;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == "Bitten" && p.type == AnimatorControllerParameterType.Trigger) hasBitten = true;
            else if (p.name == "Aiming" && p.type == AnimatorControllerParameterType.Bool) animator.SetBool("Aiming", false);
            else if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float) animator.SetFloat("Speed", 0f);
        }
        if (!hasBitten) return;
        if (hasHitAnim) animator.ResetTrigger(HitHash);   // a queued hit reaction must not cut the struggle short
        if (hasBlockAnim) animator.SetBool(BlockingHash, false);
        animator.SetTrigger("Bitten");
    }

    /// <summary>Called if the vampire lets go before the bite finishes (for example he is shot dead).</summary>
    public void OnReleased()
    {
        if (currentState != State.Captured) return;
        SetCollidersEnabled(true);
        agent.enabled = true;
        engaged = true;
        currentState = agent.isOnNavMesh ? State.Moving : State.Idle;
        hasSpot = false;
    }

/// <summary>True while his shield is up (he took the guard stance when the vampire attacked). See OfficerGuardFeedback.</summary>
    public bool IsBlocking => enableMelee && Time.time < blockUntil;
    /// <summary>Fires when a blow lands on his raised shield. The argument is the damage that got through.</summary>
    public event System.Action<float> BlockedHit;

/// <summary>The raw health value (-1 = never hit). Saved by CheckpointState.</summary>
    public float HealthRaw => health;

    /// <summary>
    /// Puts this officer back to a saved state (used by CheckpointState when the vampire respawns): alive, calm and unalerted,
    /// at the given place, with the given health. Also brings back an officer who died since.
    /// </summary>
    public void RestoreFromCheckpoint(Vector3 position, Quaternion rotation, float savedHealth)
    {
        exiting = false;
        StopAllCoroutines();
        IsThrall = false;
        enabled = true;
        blockUntil = 0f;
        nextBlockTime = 0f;
        pendingBlockAt = 0f;
        nextBlockRollTime = 0f;
        isPunching = false;
        staggerUntil = 0f;
        wasStaggered = false;
        engaged = false;
        hasSpot = false;
        health = savedHealth;
        ReleaseFireToken();
        HideShot();

        transform.SetPositionAndRotation(position, rotation);
        SetCollidersEnabled(true);
        agent.enabled = true;
        if (NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, NavMesh.AllAreas)) agent.Warp(hit.position);

        if (animator != null)
        {
            animator.enabled = true;
            animator.Rebind();   // back to the first state: a death pose is gone
            animator.SetFloat(SpeedHash, 0f);
            animator.SetBool(AimingHash, false);
            if (hasBlockAnim) animator.SetBool(BlockingHash, false);
            if (hasHitAnim) animator.ResetTrigger(HitHash);
            animator.ResetTrigger(DieHash);
        }

        currentState = State.Idle;
        lastMoveTime = Time.time;
        if (vampire != null) lastVampirePos = vampire.position;
        StopMoving();
    }

    
/// <summary>Called when the vampire hits this officer in a fight. Wears his health down (enough blows kill him), staggers him and shoves him back.</summary>
public void TakeHit(float amount, Transform attacker) => TakeHit(amount, attacker, false);

    /// <summary>A blow. breaksGuard: it goes straight through a raised shield and knocks the guard down (a thrall's blows).</summary>
    public void TakeHit(float amount, Transform attacker, bool breaksGuard)
    {
        if (currentState == State.Dead || currentState == State.Captured) return;
        if (health < 0f) health = maxHealth;

        // Enough blows kill him - but a beaten corpse gives no blood, only a bite does.
        if (breaksGuard) blockUntil = 0f;   // the guard is smashed aside
        if (enableMelee && Time.time < blockUntil)
        {
            amount *= blockedDamageMultiplier;   // the shield soaks most of the blow
            BlockedHit?.Invoke(amount);          // so the player can see it was blocked
        }
        // A blow only kills an officer who was already weak enough to bite, so a fight always leaves a moment to bite.
        bool lastLegs = IsWeakEnoughToBite;
        health = Mathf.Max(lastLegs ? 0f : Mathf.Min(1f, maxHealth), health - amount);
        if (health <= 0f) { Die(); return; }

        // Being hit makes the officer notice the vampire even if he was standing still.
        engaged = true;
        lastMoveTime = Time.time;
        if (enableMelee && Time.time >= blockUntil) ConsiderBlock(blockWhenHitChance);   // hit without a guard: he may raise it now (after his reaction time)
        
if (enableMelee && Time.time < blockUntil) return; // guard up: the blow does not make him flinch
        isPunching = false;

        // Stagger: no shooting or walking while the hit reaction plays, and a small push away from the attacker.
        nextFireTime = Mathf.Max(nextFireTime, Time.time + hitStaggerTime);
        staggerUntil = Time.time + 0.3f; // bridges the frames before the reaction state begins
        PlayHitAnimation();
        if (attacker != null && knockbackDistance > 0f && agent != null && agent.enabled && agent.isOnNavMesh)
        {
            Vector3 push = transform.position - attacker.position;
            push.y = 0f;
            if (push.sqrMagnitude > 0.001f) StartCoroutine(Knockback(push.normalized * knockbackDistance));
        }
    }

    IEnumerator Knockback(Vector3 total)
    {
        const float duration = 0.15f;
        float t = 0f;
        while (t < duration && agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.Move(total * (Time.deltaTime / duration));
            t += Time.deltaTime;
            yield return null;
        }
    }

/// <summary>Plays the officer's "taking a punch" animation, not more often than hitRetriggerDelay.</summary>
    void PlayHitAnimation()
    {
        if (animator == null || !hasHitAnim || Time.time < nextHitAnimTime) return;
        nextHitAnimTime = Time.time + hitRetriggerDelay;
        animator.ResetTrigger(HitHash);
        animator.SetTrigger(HitHash);
    }

    /// <summary>True while the hit reaction is playing (or about to).</summary>
    bool IsInHitReaction()
    {
        if (animator == null || !hasHitAnim) return false;
        if (animator.GetCurrentAnimatorStateInfo(0).IsName("Hit")) return true;
        return animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("Hit");
    }



    /// <summary>Called when the bite (or a final blow) kills this officer.</summary>
    public void Die()
    {
        if (currentState == State.Dead) return;
        StopAllCoroutines();
        blockUntil = 0f;
        isPunching = false;
        if (animator != null && hasBlockAnim) animator.SetBool(BlockingHash, false);
        currentState = State.Dead;
        StopMoving();
        if (agent.enabled) agent.enabled = false;
        SetCollidersEnabled(false);
        HideShot();
        if (animator != null && hasHitAnim) animator.ResetTrigger(HitHash); // a stale hit reaction must never play over the corpse
        if (animator != null) animator.SetTrigger(DieHash);
        else StartCoroutine(Collapse());
    }

    // Placeholder until the officers get a death animation: tip the body over backwards.
    IEnumerator Collapse()
    {
        Quaternion start = transform.rotation;
        Quaternion end = start * Quaternion.Euler(-90f, 0f, 0f);
        Vector3 startPos = transform.position;
        Vector3 endPos = startPos + Vector3.up * 0.12f;
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / 0.6f;
            float k = Mathf.Clamp01(t);
            k *= k; // accelerate like a fall
            transform.SetPositionAndRotation(Vector3.Lerp(startPos, endPos, k), Quaternion.Slerp(start, end, k));
            yield return null;
        }
    }

    void SetCollidersEnabled(bool value)
    {
        foreach (Collider c in ownColliders)
            if (c != null) c.enabled = value;
    }

    void HideShot()
    {
        if (tracer != null) tracer.enabled = false;
        if (muzzleFlash != null) muzzleFlash.enabled = false;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }


    /// <summary>Makes the officer fight the vampire right now, without waiting to see him move (a squad bursting through a door does not wait).</summary>
    bool exiting;
    Vector3 exitPoint;
    float exitUntil;

    /// <summary>True while he is still walking out through the door he came in by (he does not shoot yet).</summary>
    public bool IsExiting => exiting;

    /// <summary>Walk out to this point first (through a door) and only then fight. Gives up after timeout seconds.</summary>
    public void ExitThrough(Vector3 point, float timeout = 6f)
    {
        exiting = true;
        exitPoint = point;
        exitUntil = Time.time + timeout;
    }

    public void Engage()
    {
        engaged = true;
        lastMoveTime = Time.time;
    }

/// <summary>The vampire is closing in to fight: stand still (no walking, no shooting) for a moment so he can reach you.</summary>
    public void HoldForFight(float seconds)
    {
        staggerUntil = Mathf.Max(staggerUntil, Time.time + seconds);
        if (enableMelee) ConsiderBlock(blockChance); // the vampire is about to attack him: maybe plan to raise the shield
    }
    // ------------------------------------------------------------ melee & shield

    /// <summary>
    /// Fists and shield (only when enableMelee is on). Returns true while the officer is busy fighting, so the shooting logic skips this frame.
    /// </summary>
    bool HandleMelee()
    {
        // Every new action of the vampire (a swing, a bite...) may make the officer raise his guard.
        bool vampireBusy = vampireController != null && vampireController.IsBusy && !vampireController.IsDead;
        bool inReach = FlatDistance(transform.position, vampire.position) <= meleeRange;
        if (vampireBusy && !wasVampireBusy && inReach) ConsiderBlock(blockChance);
        wasVampireBusy = vampireBusy;

        if (Time.time < blockUntil)
        {
            // Guard up: he stands his ground, facing the vampire.
            StopMoving();
            FaceVampire();
            currentState = State.Melee;
            return true;
        }

        if (isPunching && Time.time < punchEndTime)
        {
            FaceVampire();
            return true;
        }
        isPunching = false;

        if (!inReach || (vampireController != null && vampireController.IsDead)) return false;

        // The vampire is right in his face: fight with fists instead of backing off.
        currentState = State.Melee;
        hasSpot = false;
        StopMoving();
        FaceVampire();
        if (Time.time >= nextMeleeTime) Punch();
        return true;
    }

    void Punch()
    {
        nextMeleeTime = Time.time + meleeInterval;
        isPunching = true;
        punchEndTime = Time.time + punchDuration;
        if (animator != null && hasPunchAnim)
        {
            animator.ResetTrigger(PunchHash);
            animator.SetTrigger(PunchHash);
        }
        StartCoroutine(PunchLands());
    }

    // The fist lands a moment into the punch animation, unless the officer was hit, shielded or killed first.
    IEnumerator PunchLands()
    {
        yield return new WaitForSeconds(punchHitTime);
        if (currentState == State.Dead || currentState == State.Captured) yield break;
        if (!isPunching || Time.time < blockUntil || Time.time < staggerUntil || IsInHitReaction()) yield break;
        if (vampire == null || FlatDistance(transform.position, vampire.position) > meleeRange + 0.5f) yield break;
        if (vampireController != null && vampireController.IsDead) yield break;
        DamageVampire(meleeDamage);
    }

    /// <summary>Hurts the vampire the same way a bullet does: he flinches and loses blood (or health).</summary>
    bool VampireProtected => vampireController != null && vampireController.IsSpawnProtected;

    void DamageVampire(float amount)
    {
        if (VampireProtected) return;
        if (vampireController != null) vampireController.OnHurt();
        if (vampireBlood != null) vampireBlood.TakeDamage(amount);
        else if (vampireHealth != null) vampireHealth.TakeDamage(amount);
        else if (!warnedNoHealth)
        {
            warnedNoHealth = true;
            Debug.LogWarning("The vampire has no VampireBlood or VampireHealth component, so punches and shots do no damage.", this);
        }
    }

    /// <summary>Rolls the dice: with the given chance the officer plans to raise his shield. He reacts after a random delay (pendingBlockAt), the shield stays up for a random time, and he has to wait a random time before the next one.</summary>
void ConsiderBlock(float chance)
    {
        // One decision per moment: the vampire's attack makes several calls at once and they must not each roll the dice.
        if (Time.time < nextBlockRollTime) return;
        if (Time.time < nextBlockTime || Time.time < blockUntil || pendingBlockAt > 0f) return;
        nextBlockRollTime = Time.time + 1f;
        if (Random.value > chance) return;

        // He decided to guard, but it takes him a random moment to react.
        pendingBlockAt = Time.time + Random.Range(blockReactionMin, Mathf.Max(blockReactionMin, blockReactionMax));
    }

void StartBlock()
    {
        if (currentState == State.Dead || currentState == State.Captured) return;
        // Each guard lasts a random time, and he has to wait a random time before he can guard again.
        blockUntil = Time.time + Random.Range(Mathf.Min(blockDurationMin, blockDuration), blockDuration);
        nextBlockTime = blockUntil + Random.Range(blockCooldown, Mathf.Max(blockCooldown, blockCooldownMax));
        isPunching = false;
        StopMoving();
    }
}