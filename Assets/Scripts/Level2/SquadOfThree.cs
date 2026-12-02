using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Level 2, Room 2 (the corridor): the squad of three.
///
/// Begin() (hooked to CP_2_Corridor.onReached): after a short delay the alarm goes off, the squad door slides open
/// and three officers burst in and go for the vampire. When all three are down (bitten or beaten to death, or turned
/// into his thralls), the alarm stops and onCleared fires (Ali hooks the Throw ability to it).
///
/// Rearm() (hooked to CP_2_Corridor.onRespawnHere): the vampire died in the corridor, so the squad is put back behind
/// the closed door and bursts in again.
///
/// The officers are ordinary PoliceAI prefabs, switched off until they burst in, so the checkpoint save
/// (CheckpointState) never sees them before the fight.
/// </summary>
public class SquadOfThree : MonoBehaviour
{
    [Header("The squad (switched off in the scene until they burst in)")]
    public PoliceAI[] officers = new PoliceAI[3];
    [Tooltip("Where each officer appears, one per officer: just behind the squad door, facing the corridor.")]
    public Transform[] spawnPoints = new Transform[3];

    [Header("The way in")]
    [Tooltip("The squad door (Door_Corridor_SquadEntry). It opens as they burst in.")]
    public Door squadDoor;
    [Tooltip("The corridor alarm (CorridorAlarm). Runs only while the squad is alive.")]
    public Alarm alarm;

    [Header("Timing")]
    [Tooltip("Seconds between begin and the burst: the siren goes off first.")]
    public float burstDelay = 2f;
    [Tooltip("Seconds the door needs to slide open before the first officer comes through.")]
    public float doorOpenWait = 0.7f;
    [Tooltip("Seconds between one officer and the next coming through the door.")]
    public float officerGap = 0.35f;
    [Tooltip("How fast the officers run in (a normal officer walks at 3.5).")]
    public float burstSpeed = 4.5f;
    [Tooltip("The rifle-run animation never lasts longer than this, even if the officer has not reached the vampire.")]
    public float burstRunSeconds = 5f;

    [Header("Events")]
    [Tooltip("The squad has burst in.")]
    public UnityEvent onBurst = new UnityEvent();
    [Tooltip("All three officers are down. Hook the Throw ability unlock here.")]
    public UnityEvent onCleared = new UnityEvent();
    [Tooltip("If the vampire dies and the fight starts again, onCleared fires only the first time it is won.")]
    public bool fireClearedOnlyOnce = true;

    /// <summary>The squad has burst in and at least one officer is still up.</summary>
    public bool Fighting { get; private set; }
    /// <summary>All three officers are down (in the current run of the fight).</summary>
    public bool Cleared { get; private set; }

    bool begun;
    bool clearedEventFired;

    /// <summary>Starts the encounter (once): the alarm, the door, the burst.</summary>
    public void Begin()
    {
        if (begun) return;
        begun = true;
        StartCoroutine(BurstRoutine());
    }

    /// <summary>The vampire died here: put the squad back behind the closed door, then start again.</summary>
    public void Rearm()
    {
        StartCoroutine(RearmRoutine());
    }

    IEnumerator RearmRoutine()
    {
        yield return new WaitForSecondsRealtime(0.35f);   // let the checkpoint's fade to black cover the reset
        ResetSquad();
        Begin();
    }

    /// <summary>Back to how the corridor was before the squad arrived (the door is shut, the officers are away).</summary>
    public void ResetSquad()
    {
        StopAllCoroutines();
        begun = false;
        Fighting = false;
        Cleared = false;
        if (alarm != null) alarm.Stop();
        if (squadDoor != null) squadDoor.Close();

        for (int i = 0; i < officers.Length; i++)
        {
            PoliceAI officer = officers[i];
            if (officer == null) continue;
            if (officer.gameObject.activeSelf)
            {
                Transform spawn = SpawnFor(i);
                officer.RestoreFromCheckpoint(spawn.position, spawn.rotation, -1f);   // alive again, calm, full health
                officer.gameObject.SetActive(false);
            }
        }
    }

    [Tooltip("How far past the door (into the room) each officer walks before he starts fighting.")]
    public float exitDistance = 3f;

    /// <summary>Just outside the door on the room side, keeping each officer's spread so they do not bunch up.</summary>
    Vector3 ExitPoint(Transform spawn)
    {
        Vector3 forward = spawn.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
        Vector3 door = squadDoor != null ? squadDoor.transform.position : spawn.position;
        door.y = spawn.position.y;
        Vector3 side = spawn.position - door;
        side -= Vector3.Project(side, forward);
        Vector3 point = door + side * 0.8f + forward * exitDistance;
        if (UnityEngine.AI.NavMesh.SamplePosition(point, out UnityEngine.AI.NavMeshHit hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) point = hit.position;
        return point;
    }

    Transform SpawnFor(int i) => spawnPoints != null && i < spawnPoints.Length && spawnPoints[i] != null ? spawnPoints[i] : transform;

    IEnumerator BurstRoutine()
    {
        yield return new WaitForSeconds(burstDelay);

        if (alarm != null) alarm.Trigger();
        if (squadDoor != null) squadDoor.Open();
        yield return new WaitForSeconds(doorOpenWait);

        for (int i = 0; i < officers.Length; i++)
        {
            PoliceAI officer = officers[i];
            if (officer == null) continue;
            Transform spawn = SpawnFor(i);
            officer.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            officer.moveSpeed = burstSpeed;
            officer.gameObject.SetActive(true);
            officer.Engage();   // he does not wait to see the vampire move: he is already after him
            officer.ExitThrough(ExitPoint(spawn));   // out through the door first: no shooting from behind it
            StartCoroutine(BurstRun(officer));
            yield return new WaitForSeconds(officerGap);
        }

        Fighting = true;
        onBurst.Invoke();
    }

    // The rifle-run animation (Sohaila's OfficerBurstInAnimation) lasts until the officer has arrived and is fighting.
    IEnumerator BurstRun(PoliceAI officer)
    {
        OfficerBurstInAnimation burst = officer.GetComponent<OfficerBurstInAnimation>();
        if (burst == null) yield break;
        burst.Begin();
        float until = Time.time + burstRunSeconds;
        while (Time.time < until && officer != null && officer.IsAlive
               && officer.currentState != PoliceAI.State.Shooting && officer.currentState != PoliceAI.State.Melee)
            yield return null;
        if (burst != null) burst.End();
    }

    void Update()
    {
        if (!Fighting) return;
        foreach (PoliceAI officer in officers)
            if (officer != null && officer.IsAlive && !officer.IsThrall) return;   // someone is still up

        Fighting = false;
        Cleared = true;
        if (alarm != null) alarm.Stop();
        if (clearedEventFired && fireClearedOnlyOnce) return;
        clearedEventFired = true;
        onCleared.Invoke();
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.2f);
        if (spawnPoints == null) return;
        foreach (Transform s in spawnPoints)
        {
            if (s == null) continue;
            Gizmos.DrawWireSphere(s.position + Vector3.up, 0.5f);
            Gizmos.DrawRay(s.position + Vector3.up, s.forward * 1.5f);
        }
    }
}
