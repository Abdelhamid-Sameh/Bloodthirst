using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Tuning for the vampire's crowd (Room 4). Lives on the Room4Crowd object in the scene.</summary>
[Serializable]
public class CrowdSettings
{
    [Header("Formation (behind the vampire)")]
    [Tooltip("How far behind him the first row stands.")]
    public float firstRowDistance = 2.6f;
    [Tooltip("Sideways gap between two followers of the same row. Keep it above two agent radii or they bump.")]
    public float slotSpacing = 1.3f;
    [Tooltip("Gap between rows, measured along the path he walked.")]
    public float rowSpacing = 1.45f;
    [Tooltip("Most followers side by side. The crowd gets narrower by itself where the road is narrow.")]
    public int maxColumns = 5;
    [Tooltip("Each follower stands a little off his slot (fixed per follower) so the crowd does not look like a parade.")]
    public float slotJitter = 0.2f;

    [Header("Speed")]
    [Tooltip("Fastest a follower moves while the vampire is slower than this (catching up). When he walks or runs faster, they keep his pace. A follower who falls far behind out of sight jumps back to the crowd (see Teleport Distance).")]
    public float maxSpeed = 3f;
    [Tooltip("Slowest a follower walks while he is on his way to his slot.")]
    public float minMoveSpeed = 1.1f;
    [Tooltip("Extra speed per metre he is behind his slot (so stragglers catch up).")]
    public float catchUpGain = 1.2f;
    [Tooltip("Closer than this to the slot counts as being there.")]
    public float arriveRadius = 0.5f;

    [Header("Animation")]
    [Tooltip("Ground speed (m/s) at which the Obedient Walking clip plays at normal speed. The clip is a very slow shuffle (one step cycle in 3.9 s), so it is sped up to match the ground speed.")]
    public float walkReferenceSpeed = 0.9f;
    [Tooltip("Most the shuffle is sped up to match the ground speed.")]
    public float maxWalkAnimSpeed = 4f;

    [Header("Body")]
    [Tooltip("Agent radius while he follows (the prefabs use 0.5, too wide for a crowd).")]
    public float agentRadius = 0.32f;

    [Header("Falling behind")]
    [Tooltip("A follower further than this from his slot jumps to it as soon as neither he nor the slot is on screen.")]
    public float teleportDistance = 40f;

    [Header("Look")]
    public bool hideOfficerGuns = true;
    public bool tint = true;
    public Color tintColor = new Color(0.82f, 0.78f, 0.95f);
}

/// <summary>
/// Room 4 (Sohaila): a human or officer who follows the vampire as part of his crowd.
///
/// - Followers do not fight, do not expire and cannot be bitten or hit. They are obedient.
/// - They stand in rows behind him. The rows are laid along the path he actually walked (a trail of where he has been), so every
///   slot is on walkable ground, the crowd bends round corners with him, squeezes into a narrow road and spreads out in an open one.
///   Each follower has his own slot, so they do not pile up; the agents' avoidance only has to smooth the small stuff.
/// - When he stops they stop, turn to face him and stand idle. When he walks they shuffle (the Obedient Walking clip, sped up to
///   the ground speed) and keep his pace, walking or running.
/// - A follower who falls far behind out of sight jumps to his slot, so the crowd is always with him at the castle gate.
/// - When a checkpoint puts the world back (CheckpointState re-enables the human's / officer's own AI) the follower is released.
///
/// HOW TO USE (Ali's Turning calls this):
///     CrowdFollower.Recruit(someHumanOrOfficerGameObject);             // one person
///     CrowdFollower.RecruitAround(vampire.position, 12f);              // everybody (alive, not already a follower) within 12 m
///     follower.Release();                                              // he is an ordinary person again
/// </summary>
[DisallowMultipleComponent]
public class CrowdFollower : MonoBehaviour
{
    public static CrowdSettings Settings = new CrowdSettings();

    static readonly List<CrowdFollower> all = new List<CrowdFollower>();
    /// <summary>Every follower, in the order they were turned (the first ones stand nearest to him).</summary>
    public static IReadOnlyList<CrowdFollower> All => all;
    public static int Count => all.Count;
    /// <summary>Raised when somebody has been turned (the panicked civilians use it to run).</summary>
    public static event Action<CrowdFollower> Recruited;

    public bool IsSettled { get; private set; }
    public bool IsOfficer => police != null;

    HumanAI human;
    PoliceAI police;
    NavMeshAgent agent;
    Animator animator;
    bool alive;
    bool hasWalkMul;
    int slotIndex;
    float slotTimer, progressTimer, stuckSeconds;
    Vector3 slot, lastDestination, progressPoint;
    readonly List<Renderer> hiddenGun = new List<Renderer>();
    bool tinted;

    // what the agent was like before, so a released follower is exactly as he was
    float sRadius, sSpeed, sAccel, sAngular, sStop;
    int sPriority;
    ObstacleAvoidanceType sAvoidance;
    bool sBraking;

    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int WalkMulHash = Animator.StringToHash("WalkMul");

    // ------------------------------------------------------------------ turning people into followers

    /// <summary>Makes a human or an officer one of the vampire's followers. Returns null if he cannot be (dead, held, already a thrall...).</summary>
    public static CrowdFollower Recruit(GameObject who)
    {
        if (who == null) return null;
        CrowdFollower existing = who.GetComponent<CrowdFollower>();
        if (existing != null) return existing;
        if (who.GetComponent<ThrallAI>() != null) return null;

        HumanAI h = who.GetComponent<HumanAI>();
        PoliceAI p = who.GetComponent<PoliceAI>();
        if (h == null && p == null) return null;
        if (h != null && !h.CanBeBitten) return null;   // dead, grabbed by the vampire, or a thrall already
        if (p != null && !p.CanBeHit) return null;

        CrowdFollower f = who.AddComponent<CrowdFollower>();
        f.Init(h, p);
        return f;
    }

    /// <summary>Turns every living human and officer within radius (on the ground plane) of the centre. Returns how many were turned.</summary>
    public static int RecruitAround(Vector3 centre, float radius)
    {
        int turned = 0;
        LastUnreachable = 0;
        foreach (HumanAI h in FindObjectsByType<HumanAI>(FindObjectsSortMode.None))
            if (Flat(h.transform.position - centre).magnitude <= radius)
            {
                if (!CanWalkTo(h.transform.position, centre)) { LastUnreachable++; continue; }   // behind a wall: he could never reach the crowd
                if (Recruit(h.gameObject) != null) turned++;
            }
        foreach (PoliceAI p in FindObjectsByType<PoliceAI>(FindObjectsSortMode.None))
            if (Flat(p.transform.position - centre).magnitude <= radius)
            {
                if (!CanWalkTo(p.transform.position, centre)) { LastUnreachable++; continue; }
                if (Recruit(p.gameObject) != null) turned++;
            }
        return turned;
    }

    /// <summary>How many people inside the radius of the last RecruitAround were left alone because no walking path leads to the centre.</summary>
    public static int LastUnreachable { get; private set; }

    /// <summary>
    /// True when he can walk to the spot without a big detour: a complete path on the NavMesh whose length is at most
    /// maxDetour times the straight distance (plus 8 m). Someone on the other side of a building block, who would have to walk
    /// right round it, is not 'around' the vampire. A spot that is not on the NavMesh at all counts as reachable (he gets warped onto it).
    /// </summary>
    public static bool CanWalkTo(Vector3 from, Vector3 to, float maxDetour = 2f)
    {
        if (!NavMesh.SamplePosition(from, out NavMeshHit a, 3f, NavMesh.AllAreas)) return true;
        if (!NavMesh.SamplePosition(to, out NavMeshHit b, 3f, NavMesh.AllAreas)) return true;
        NavMeshPath path = new NavMeshPath();
        if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
        float length = 0f;
        for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
        return length <= Flat(a.position - b.position).magnitude * maxDetour + 8f;
    }

    public static void ReleaseAll()
    {
        foreach (CrowdFollower f in new List<CrowdFollower>(all)) if (f != null) f.Release();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        all.Clear();
        Recruited = null;
        trail.Clear();
        rows.Clear();
        leader = null;
        trailFrame = -1;
        Settings = new CrowdSettings();
        Gathering = false;
        Scripted = false;
        queue.Clear();
    }

    // ------------------------------------------------------------------ the queue into the castle (the ending)

    // He has gone into the keep. His followers stop trailing him and walk after him in single file:
    // the queue runs from the keep door back out through the gate, and whoever reaches the door goes in.
    public static bool Gathering { get; private set; }
    /// <summary>The ending moves the followers itself (the procession into the castle): they only play their walk.</summary>
    public static bool Scripted;
    static readonly List<CrowdFollower> queue = new List<CrowdFollower>();
    static Vector3 queueDoor, queueOut = Vector3.right;
    public static float QueueSpacing = 1.05f;
    public static float QueueSpeed = 4.2f;
    public static int QueueLeft => queue.Count;
    public bool IsOnScreen => OnScreen(transform.position);

    public static void QueueInto(Vector3 door, Vector3 outward)
    {
        outward.y = 0f;
        queueOut = outward.sqrMagnitude > 0.001f ? outward.normalized : Vector3.right;
        queueDoor = door;
        queue.Clear();
        foreach (CrowdFollower f in all) if (f != null && f.alive && f.gameObject.activeInHierarchy) queue.Add(f);
        // nearest the door first, so nobody has to push past anyone
        queue.Sort((a, b) => Vector3.Dot(a.transform.position - door, queueOut).CompareTo(Vector3.Dot(b.transform.position - door, queueOut)));
        foreach (CrowdFollower f in queue) { f.slotTimer = 0f; f.IsSettled = false; }
        Gathering = true;
    }

    public static void StopGathering() { Gathering = false; queue.Clear(); }

    static Vector3 QueueSlot(int k)
    {
        if (k <= 0) return queueDoor - queueOut * 0.9f;   // the first in line walks on through the door
        return queueDoor + queueOut * (0.4f + k * QueueSpacing);
    }

    void QueueStep()
    {
        int k = queue.IndexOf(this);
        if (k == 0 && Vector3.Dot(transform.position - queueDoor, queueOut) < 0.35f) EnterCastle();
    }

    // He goes in through the door (and out of the scene).
    public void EnterCastle()
    {
        queue.Remove(this);
        if (agent != null && agent.enabled && agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); }
        gameObject.SetActive(false);
    }

    void Init(HumanAI h, PoliceAI p)
    {
        human = h;
        police = p;
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();

        if (human != null)
        {
            human.StopAllCoroutines();   // no more running away
            human.IsThrall = true;       // the vampire can no longer bite or hit him
            human.currentState = HumanAI.State.Idle;
            human.enabled = false;       // from now on this script drives him
        }
        if (police != null)
        {
            police.StopAllCoroutines();
            police.IsThrall = true;
            police.currentState = PoliceAI.State.Idle;
            police.enabled = false;
            HideOfficerEffects();
        }

        if (agent != null)
        {
            sRadius = agent.radius; sSpeed = agent.speed; sAccel = agent.acceleration; sAngular = agent.angularSpeed;
            sStop = agent.stoppingDistance; sPriority = agent.avoidancePriority; sAvoidance = agent.obstacleAvoidanceType; sBraking = agent.autoBraking;

            CrowdSettings s = Settings;
            agent.enabled = true;
            agent.radius = s.agentRadius;
            agent.avoidancePriority = Mathf.Clamp(30 + (Mathf.Abs(GetInstanceID()) % 50), 1, 99);   // different priorities: they give way to each other
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            agent.acceleration = 14f;
            agent.angularSpeed = 360f;
            agent.autoBraking = true;
            agent.stoppingDistance = 0.05f;
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 4f, NavMesh.AllAreas)) agent.Warp(hit.position);
            if (agent.isOnNavMesh) { agent.isStopped = false; agent.ResetPath(); }
        }

        CrowdAnimationSet.Apply(gameObject, CrowdAnimationSet.Mode.Follower);
        if (animator != null)
        {
            hasWalkMul = HasParameter("WalkMul", AnimatorControllerParameterType.Float);
            ResetBool("Aiming"); ResetBool("Blocking"); ResetBool("BurstIn");
        }

        if (police != null && Settings.hideOfficerGuns && police.gun != null)
            foreach (Renderer r in police.gun.GetComponentsInChildren<Renderer>(true))
                if (r.enabled) { r.enabled = false; hiddenGun.Add(r); }
        if (Settings.tint) SetTinted(true);

        alive = true;
        slotTimer = UnityEngine.Random.Range(0f, 0.15f);
        progressPoint = transform.position;
        all.Add(this);
        Recruited?.Invoke(this);
    }

    // ------------------------------------------------------------------ behaviour

    void Update()
    {
        if (!alive || GameState.Paused || Scripted) return;

        // A checkpoint gave him his own mind back (it re-enables HumanAI / PoliceAI): he is an ordinary person again.
        if ((human != null && human.enabled) || (police != null && police.enabled)) { Release(false); return; }

        Transform l = FindLeader();
        if (l == null || agent == null || !agent.enabled) return;
        TrackLeader(l);

        if (!agent.isOnNavMesh)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas)) agent.Warp(hit.position);
            else return;
        }

        float dt = Time.deltaTime;
        CrowdSettings s = Settings;

        slotTimer -= dt;
        if (slotTimer <= 0f)
        {
            slotTimer = UnityEngine.Random.Range(0.12f, 0.2f);   // followers recompute at different moments
            if (!Gathering) slot = SlotFor(slotIndex);
            else { int k = queue.IndexOf(this); slot = k >= 0 ? QueueSlot(k) : transform.position; }
        }

        float d = Flat(slot - transform.position).magnitude;
        float lead = leaderSpeed;

        if (Gathering) lead = 0f;
        if (IsSettled && (d > s.arriveRadius * 1.8f || lead > 0.6f)) IsSettled = false;
        if (!IsSettled && d < s.arriveRadius && lead < 0.4f) IsSettled = true;

        if (IsSettled)
        {
            StopAgent();
            FaceLeader(dt);
        }
        else
        {
            float desired = d < s.arriveRadius ? lead : lead + (d - s.arriveRadius) * s.catchUpGain;
            // they keep his pace, walking or running, plus a little to close the gap (the queue walks, it does not run)
            desired = Mathf.Clamp(desired, s.minMoveSpeed, Gathering ? QueueSpeed : Mathf.Max(s.maxSpeed, lead * 1.25f));
            agent.isStopped = false;
            agent.speed = Mathf.MoveTowards(agent.speed, desired, 25f * dt);
            if (Flat(slot - lastDestination).magnitude > 0.3f || (!agent.hasPath && !agent.pathPending))
            {
                agent.SetDestination(slot);
                lastDestination = slot;
            }
        }

        UpdateAnimator(dt);
        if (!Gathering) CheckFallingBehind(d, dt);   // in the queue the ending brings stragglers in itself
        else QueueStep();
    }

    void StopAgent()
    {
        if (!agent.isStopped) agent.isStopped = true;
        agent.velocity = Vector3.zero;
    }

    void FaceLeader(float dt)
    {
        Vector3 to = Gathering ? -queueOut : Flat(leaderPos - transform.position);   // in the queue they face the door
        if (to.sqrMagnitude < 0.04f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 240f * dt);
    }

    void UpdateAnimator(float dt)
    {
        if (animator == null) return;
        float v = agent.velocity.magnitude;
        animator.SetFloat(SpeedHash, v, 0.08f, dt);
        if (hasWalkMul)
            animator.SetFloat(WalkMulHash, Mathf.Clamp(v / Mathf.Max(0.1f, Settings.walkReferenceSpeed), 0.5f, Settings.maxWalkAnimSpeed));
    }

    // Far behind and nobody can see him, or stuck on something for seconds: put him back with the crowd (just out of sight, he walks in from there).
    void CheckFallingBehind(float distanceToSlot, float dt)
    {
        progressTimer += dt;
        if (progressTimer >= 1f)
        {
            bool moved = Flat(transform.position - progressPoint).magnitude > 0.4f;
            stuckSeconds = (!IsSettled && distanceToSlot > 4f && !moved) ? stuckSeconds + 1f : 0f;
            progressPoint = transform.position;
            progressTimer = 0f;
        }
        if (distanceToSlot > Settings.teleportDistance || stuckSeconds >= 3f)
        {
            if (!OnScreen(transform.position))
            {
                Vector3 target = slot;
                if (OnScreen(slot))
                {
                    // his slot is in view (slots are right behind him, and the camera follows him): put the follower just out of sight
                    // behind the crowd, along the way the vampire walked, and he walks in from there
                    bool found = false;
                    for (float d = 10f + (Mathf.Abs(GetInstanceID()) % 6) * 3f; d <= 70f && !found; d += 5f)   // each follower starts at a different distance so they do not land on one spot
                    {
                        PointBehind(d, out Vector3 back, out Vector3 backDir);
                        if (NavMesh.SamplePosition(back, out NavMeshHit hit, 2f, NavMesh.AllAreas) && !OnScreen(hit.position)) { target = hit.position; found = true; }
                    }
                    if (!found) return;
                }
                if (Flat(target - slot).magnitude < distanceToSlot - 4f)   // only when it really brings him closer
                {
                    agent.Warp(target);
                    agent.ResetPath();
                    stuckSeconds = 0f;
                }
            }
        }
    }

    static bool OnScreen(Vector3 world)
    {
        Camera cam = Camera.main;
        if (cam == null) return false;
        Vector3 v = cam.WorldToViewportPoint(world + Vector3.up);
        return v.z > 0f && v.x > -0.15f && v.x < 1.15f && v.y > -0.15f && v.y < 1.15f;
    }

    // ------------------------------------------------------------------ the trail and the slots

    static Transform leader;
    static Vector3 leaderPos, lastLeaderPos, heading = Vector3.forward;
    static float leaderSpeed;
    static int trailFrame = -1;
    static readonly List<Vector3> trail = new List<Vector3>();   // where he has been, oldest first, a point every half metre

    /// <summary>How fast the vampire is moving over the ground (smoothed), in m/s.</summary>
    public static float LeaderSpeed => leaderSpeed;

    static Transform FindLeader()
    {
        if (leader != null) return leader;
        if (Level2Director.Instance != null && Level2Director.Instance.vampire != null) return Level2Director.Instance.vampire.transform;
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        return p != null ? p.transform : null;
    }

    // columns: how many stand side by side, from how wide the way is where he stands
    static int columns = 3, pendingColumns = 3;
    static float pendingSince, nextColumnCheck;

    static void TrackLeader(Transform l)
    {
        if (trailFrame == Time.frameCount) return;
        trailFrame = Time.frameCount;
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 p = l.position;

        if (leader != l)
        {
            leader = l;
            trail.Clear();
            lastLeaderPos = p;
            leaderSpeed = 0f;
            Vector3 f = Flat(l.forward);
            heading = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
        }

        Vector3 delta = Flat(p - lastLeaderPos);
        float dist = delta.magnitude;
        if (dist > 6f)
        {
            trail.Clear();   // he was moved (respawn, gate to the city): the old trail means nothing
            leaderSpeed = 0f;
            Vector3 facing = Flat(l.forward);
            if (facing.sqrMagnitude > 0.01f) heading = facing.normalized;   // the crowd gathers behind where he now faces
        }
        else
        {
            leaderSpeed = Mathf.Lerp(leaderSpeed, dist / dt, 1f - Mathf.Exp(-dt / 0.15f));
            if (dist > 0.002f && leaderSpeed > 0.4f)
                heading = Vector3.Slerp(heading, delta / dist, 1f - Mathf.Exp(-dt * 6f)).normalized;
        }
        lastLeaderPos = p;
        leaderPos = p;

        if (trail.Count == 0 || Flat(p - trail[trail.Count - 1]).magnitude >= 0.5f)
        {
            trail.Add(p);
            if (trail.Count > 240) trail.RemoveAt(0);
        }

        for (int i = 0; i < all.Count; i++) all[i].slotIndex = i;
        if (Time.time >= nextColumnCheck) { nextColumnCheck = Time.time + 0.2f; UpdateColumns(); }
    }

    static void UpdateColumns()
    {
        CrowdSettings s = Settings;
        float half = (s.maxColumns - 1) * 0.5f * s.slotSpacing + 0.7f;
        float left = half, right = half;
        Vector3 r = new Vector3(heading.z, 0f, -heading.x);
        if (NavMesh.SamplePosition(leaderPos, out NavMeshHit start, 2f, NavMesh.AllAreas))
        {
            if (NavMesh.Raycast(start.position, start.position + r * half, out NavMeshHit h, NavMesh.AllAreas)) right = h.distance;
            if (NavMesh.Raycast(start.position, start.position - r * half, out h, NavMesh.AllAreas)) left = h.distance;
        }
        int want = Mathf.Clamp(Mathf.FloorToInt((left + right - 0.7f) / s.slotSpacing) + 1, 1, Mathf.Max(1, s.maxColumns));
        if (want != pendingColumns) { pendingColumns = want; pendingSince = Time.time; }
        if (pendingColumns != columns && Time.time - pendingSince > 0.7f) columns = pendingColumns;   // only change when it stays that way
    }

    struct Row
    {
        public Vector3 pos, dir, right;
        public float left, rightWidth;
        public int frame;
    }
    static readonly Dictionary<int, Row> rows = new Dictionary<int, Row>();

    // The point on his trail 'distance' metres behind him, and the direction he was walking there.
    static void PointBehind(float distance, out Vector3 pos, out Vector3 dir)
    {
        Vector3 a = leaderPos;
        float remaining = distance;
        Vector3 lastDir = heading;
        for (int i = trail.Count - 1; i >= 0; i--)
        {
            Vector3 b = trail[i];
            float seg = Flat(a - b).magnitude;
            if (seg > 0.0001f)
            {
                lastDir = Flat(a - b) / seg;
                if (remaining <= seg) { pos = Vector3.Lerp(a, b, remaining / seg); dir = lastDir; return; }
                remaining -= seg;
            }
            a = b;
        }
        // further back than the trail goes (he has only just started walking): straight back along the way he was heading
        dir = lastDir.sqrMagnitude > 0.01f ? lastDir : heading;
        pos = a - dir * remaining;
    }

    static Row GetRow(int index)
    {
        if (rows.TryGetValue(index, out Row cached) && cached.frame == Time.frameCount) return cached;
        CrowdSettings s = Settings;
        PointBehind(s.firstRowDistance + index * s.rowSpacing, out Vector3 pos, out Vector3 dir);
        Row row = new Row { pos = pos, dir = dir, right = new Vector3(dir.z, 0f, -dir.x), frame = Time.frameCount };
        float half = (s.maxColumns - 1) * 0.5f * s.slotSpacing + 0.7f;
        row.left = row.rightWidth = half;
        if (NavMesh.SamplePosition(pos, out NavMeshHit start, 2f, NavMesh.AllAreas))
        {
            row.pos = start.position;
            if (NavMesh.Raycast(start.position, start.position + row.right * half, out NavMeshHit h, NavMesh.AllAreas)) row.rightWidth = h.distance;
            if (NavMesh.Raycast(start.position, start.position - row.right * half, out h, NavMesh.AllAreas)) row.left = h.distance;
        }
        else
        {
            row.left = row.rightWidth = 0.5f;
        }
        rows[index] = row;
        return row;
    }

    // Slot number k: rows from the front, filled from the middle outwards (0, +1, -1, +2, -2 ...). Where the way is narrower than the
    // row, the row is squeezed together evenly, so two followers never end up on the same spot.
    Vector3 SlotFor(int k)
    {
        CrowdSettings s = Settings;
        int cols = Mathf.Max(1, columns);
        int rowIndex = k / cols, j = k % cols;
        float idx;
        if (cols % 2 == 1) idx = j == 0 ? 0f : (j % 2 == 1 ? (j + 1) / 2 : -(j / 2));
        else idx = (j % 2 == 0 ? 1f : -1f) * (j / 2 + 0.5f);

        Row row = GetRow(rowIndex);
        float lateral = idx * s.slotSpacing;
        float neededHalf = Mathf.Max(0.01f, (cols - 1) * 0.5f * s.slotSpacing);
        float room = (lateral >= 0f ? row.rightWidth : row.left) - 0.45f;
        lateral *= Mathf.Clamp(room / neededHalf, 0.25f, 1f);

        int seed = GetInstanceID();
        float along = (Rand(seed, 2) * 2f - 1f) * s.slotJitter;
        float side = (Rand(seed, 1) * 2f - 1f) * s.slotJitter;
        Vector3 world = row.pos + row.dir * along + row.right * (lateral + side);
        return NavMesh.SamplePosition(world, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) ? hit.position : row.pos;
    }

    static float Rand(int seed, int salt) => Mathf.Abs(Mathf.Sin(seed * 12.9898f + salt * 78.233f) * 43758.5453f) % 1f;

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    // ------------------------------------------------------------------ release

    /// <summary>He is an ordinary person again (his own AI takes over: a civilian runs, an officer is a cop).</summary>
    public void Release() => Release(true);

    void Release(bool giveBackHisMind)
    {
        if (!alive) return;
        alive = false;
        all.Remove(this);

        if (agent != null)
        {
            agent.radius = sRadius; agent.speed = sSpeed; agent.acceleration = sAccel; agent.angularSpeed = sAngular;
            agent.stoppingDistance = sStop; agent.avoidancePriority = sPriority; agent.obstacleAvoidanceType = sAvoidance; agent.autoBraking = sBraking;
            if (agent.enabled && agent.isOnNavMesh) { agent.isStopped = false; agent.ResetPath(); }
        }
        SetTinted(false);
        foreach (Renderer r in hiddenGun) if (r != null) r.enabled = true;
        hiddenGun.Clear();

        CrowdAnimationSet.Apply(gameObject, human != null ? Room4Crowd.CivilianMode : CrowdAnimationSet.Mode.Normal);
        if (animator != null && hasWalkMul) animator.SetFloat(WalkMulHash, 1f);

        if (giveBackHisMind)
        {
            if (human != null) { human.IsThrall = false; human.currentState = HumanAI.State.Idle; human.enabled = true; }
            if (police != null) { police.IsThrall = false; police.currentState = PoliceAI.State.Idle; police.enabled = true; }
        }
        Destroy(this);
    }

    void OnDestroy() { all.Remove(this); }

    // ------------------------------------------------------------------ small helpers

    bool HasParameter(string name, AnimatorControllerParameterType type)
    {
        foreach (AnimatorControllerParameter p in animator.parameters)
            if (p.name == name && p.type == type) return true;
        return false;
    }

    void ResetBool(string name)
    {
        if (HasParameter(name, AnimatorControllerParameterType.Bool)) animator.SetBool(name, false);
    }

    // The officer's muzzle flash and tracer must not stay lit once his AI is switched off.
    void HideOfficerEffects()
    {
        foreach (LineRenderer lr in GetComponentsInChildren<LineRenderer>(true))
            if (lr.gameObject.name == "Tracer") lr.enabled = false;
        foreach (Light li in GetComponentsInChildren<Light>(true))
            if (li.gameObject.name == "MuzzleFlash") li.enabled = false;
    }

    /// <summary>Tints his clothes (a property block, so the shared materials never change) so followers are easy to tell from other people.</summary>
    void SetTinted(bool on)
    {
        if (on == tinted) return;
        tinted = on;
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                if (!on) { r.SetPropertyBlock(null, i); continue; }
                string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : (m.HasProperty("_Color") ? "_Color" : null);
                if (prop == null) continue;
                r.GetPropertyBlock(block, i);
                block.SetColor(prop, m.GetColor(prop) * Settings.tintColor);
                r.SetPropertyBlock(block, i);
            }
        }
    }
}
