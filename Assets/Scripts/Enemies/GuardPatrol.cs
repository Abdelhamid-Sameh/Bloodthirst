using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A calm officer walks back and forth between patrol points (Level 2: the watch officer pacing in front of the cells).
/// He patrols only while his PoliceAI is idle and not engaged. The moment he starts fighting, is grabbed, held for a fight
/// or dies, PoliceAI is in charge again. At each end he stops for a moment and turns to look at the cell (lookAt).
/// Runs after PoliceAI so its own stops win (DefaultExecutionOrder).
/// </summary>
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(PoliceAI))]
public class GuardPatrol : MonoBehaviour
{
    [Tooltip("The points he walks between, in order (then back to the first).")]
    public Transform[] points = new Transform[0];
    [Tooltip("Walking pace while patrolling (slower than his fighting speed).")]
    public float walkSpeed = 1.4f;
    [Tooltip("Seconds he stands at each end.")]
    public float pauseTime = 2f;
    [Tooltip("What he turns to watch while he pauses (the cell). Empty = keeps facing the way he walked.")]
    public Transform lookAt;
    public float turnSpeed = 180f;

    PoliceAI police;
    NavMeshAgent agent;
    int index;
    float pauseUntil;
    bool patrolling, waiting;
    float fightSpeed;

    void Awake()
    {
        police = GetComponent<PoliceAI>();
        agent = GetComponent<NavMeshAgent>();
        fightSpeed = police.moveSpeed;
    }

    bool CanPatrol =>
        police.enabled && points.Length > 1 && agent.enabled && agent.isOnNavMesh &&
        police.currentState == PoliceAI.State.Idle && !police.IsEngaged && !police.IsThrall && !police.IsHeld;

    void Update()
    {
        if (!CanPatrol)
        {
            if (patrolling)
            {
                // hand over to PoliceAI: give him his fighting pace back
                patrolling = false;
                agent.speed = fightSpeed;
            }
            return;
        }

        if (!patrolling)
        {
            patrolling = true;
            waiting = false;
            index = Nearest();
            GoTo(index);
        }

        agent.speed = walkSpeed;
        if (waiting)
        {
            agent.isStopped = true;
            if (lookAt != null) Face(lookAt.position);
            if (Time.time >= pauseUntil)
            {
                waiting = false;
                index = (index + 1) % points.Length;
                GoTo(index);
            }
            return;
        }

        agent.isStopped = false;
        if (!agent.hasPath && !agent.pathPending) GoTo(index);   // PoliceAI cleared it (StopMoving)
        if (!agent.pathPending && agent.hasPath && agent.remainingDistance <= agent.stoppingDistance + 0.15f)
        {
            waiting = true;
            pauseUntil = Time.time + pauseTime;
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }

    void GoTo(int i)
    {
        if (points[i] == null) return;
        agent.isStopped = false;
        agent.SetDestination(points[i].position);
    }

    int Nearest()
    {
        int best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < points.Length; i++)
        {
            if (points[i] == null) continue;
            float d = (points[i].position - transform.position).sqrMagnitude;
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    void Face(Vector3 target)
    {
        Vector3 to = target - transform.position;
        to.y = 0f;
        if (to.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * Time.deltaTime);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        for (int i = 0; i < points.Length; i++)
        {
            if (points[i] == null) continue;
            Gizmos.DrawWireSphere(points[i].position + Vector3.up * 0.1f, 0.25f);
            Transform next = points[(i + 1) % points.Length];
            if (next != null) Gizmos.DrawLine(points[i].position + Vector3.up * 0.1f, next.position + Vector3.up * 0.1f);
        }
    }
}
