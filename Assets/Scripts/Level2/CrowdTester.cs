using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// TEST ONLY (Sohaila): lets you see the Room 4 crowd and the panicked civilians before Ali's Turning exists.
/// Jump to the streets with F9 (vampire's debug keys), then:
///   7 = turn everyone around him (what the Turning will do)      8 = add a test crowd of followers around him
///   9 = release all followers (the test crowd is removed)         0 = the vampire walks west to the castle by himself (again = stop)
///   V = civilians panicked animations on / off                    G = print crowd numbers to the Console (spacing, speed, who is settled)
/// Delete the "Room4_AnimTest" object (or this script) before the scenes are merged.
/// </summary>
public class CrowdTester : MonoBehaviour
{
    [Tooltip("The civilian prefabs used for the test crowd (key 8).")]
    public GameObject[] civilianPrefabs;
    [Tooltip("Where the vampire walks with key 0 (the castle gate marker).")]
    public Transform marchTarget;
    public float turnRadius = 15f;
    public int testCrowdSize = 16;
    [Tooltip("Walking speed of the automatic march. The vampire's own speed is 6 (9.6 sprinting).")]
    public float marchSpeed = 5f;

    readonly List<GameObject> spawned = new List<GameObject>();
    NavMeshPath marchPath;
    int marchCorner;
    bool marching;
    Transform vampire;
    CharacterController body;

    void Start()
    {
        VampireController v = FindFirstObjectByType<VampireController>();
        if (v != null) { vampire = v.transform; body = v.GetComponent<CharacterController>(); }
    }

    void Update()
    {
        if (marching) MarchStep();

        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (kb.digit7Key.wasPressedThisFrame) TurnAround();
        if (kb.digit8Key.wasPressedThisFrame) SpawnCrowd(testCrowdSize);
        if (kb.digit9Key.wasPressedThisFrame) Clear();
        if (kb.digit0Key.wasPressedThisFrame) { if (marching) StopMarch(); else StartMarch(); }
        if (kb.vKey.wasPressedThisFrame && Room4Crowd.Instance != null)
            Room4Crowd.Instance.SetPanicked(Room4Crowd.CivilianMode != CrowdAnimationSet.Mode.Panicked);
        if (kb.gKey.wasPressedThisFrame) Debug.Log(Report());
    }

    public void TurnAround()
    {
        if (vampire == null) return;
        int n = CrowdFollower.RecruitAround(vampire.position, turnRadius);
        LevelToast.Show("Test: turned", n + " followers (" + CrowdFollower.Count + " in the crowd)");
    }

    public void SpawnCrowd(int count)
    {
        if (vampire == null || civilianPrefabs == null || civilianPrefabs.Length == 0) return;
        for (int i = 0; i < count; i++)
        {
            float angle = Random.value * Mathf.PI * 2f;
            Vector3 want = vampire.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(4f, 10f);
            if (!NavMesh.SamplePosition(want, out NavMeshHit hit, 6f, NavMesh.AllAreas)) continue;
            GameObject prefab = civilianPrefabs[i % civilianPrefabs.Length];
            GameObject g = Instantiate(prefab, hit.position, Quaternion.Euler(0f, Random.value * 360f, 0f));
            g.name = "TEST_Follower_" + prefab.name + "_" + i;
            spawned.Add(g);
            CrowdFollower.Recruit(g);
        }
    }

    public void Clear()
    {
        StopMarch();
        CrowdFollower.ReleaseAll();
        foreach (GameObject g in spawned) if (g != null) Destroy(g);
        spawned.Clear();
    }

    // ------------------------------------------------------------------ the automatic march

    public void StartMarch()
    {
        if (vampire == null || marchTarget == null) return;
        marchPath = new NavMeshPath();
        if (!NavMesh.CalculatePath(vampire.position, marchTarget.position, NavMesh.AllAreas, marchPath) || marchPath.corners.Length < 2) return;
        marchCorner = 1;
        marching = true;
    }

    public void StopMarch() { marching = false; }

    void MarchStep()
    {
        if (body == null || marchPath == null || marchCorner >= marchPath.corners.Length) { marching = false; return; }
        Vector3 to = marchPath.corners[marchCorner] - vampire.position;
        to.y = 0f;
        if (to.magnitude < 0.6f) { marchCorner++; return; }
        Vector3 dir = to.normalized;
        vampire.rotation = Quaternion.RotateTowards(vampire.rotation, Quaternion.LookRotation(dir), 540f * Time.deltaTime);
        body.Move(dir * marchSpeed * Time.deltaTime);
    }

    public bool IsMarching => marching;

    // ------------------------------------------------------------------ numbers

    public string Report()
    {
        IReadOnlyList<CrowdFollower> all = CrowdFollower.All;
        StringBuilder sb = new StringBuilder();
        int n = all.Count;
        float minGap = float.MaxValue, maxFromVampire = 0f, sumFromVampire = 0f;
        int tooClose = 0, settled = 0, offMesh = 0;
        for (int i = 0; i < n; i++)
        {
            CrowdFollower a = all[i];
            if (a.IsSettled) settled++;
            NavMeshAgent ag = a.GetComponent<NavMeshAgent>();
            if (ag != null && !ag.isOnNavMesh) offMesh++;
            if (vampire != null)
            {
                Vector3 dv = a.transform.position - vampire.position; dv.y = 0f;
                maxFromVampire = Mathf.Max(maxFromVampire, dv.magnitude);
                sumFromVampire += dv.magnitude;
            }
            for (int j = i + 1; j < n; j++)
            {
                Vector3 d = a.transform.position - all[j].transform.position; d.y = 0f;
                float g = d.magnitude;
                if (g < minGap) minGap = g;
                if (g < 0.6f) tooClose++;
            }
        }
        sb.Append("[Crowd] followers=" + n + " settled=" + settled + " offNavMesh=" + offMesh);
        if (n > 1) sb.Append(" | closest two=" + minGap.ToString("F2") + " m, pairs under 0.6 m=" + tooClose);
        if (n > 0 && vampire != null) sb.Append(" | from vampire: avg " + (sumFromVampire / n).ToString("F1") + " m, max " + maxFromVampire.ToString("F1") + " m");
        sb.Append(" | vampire speed=" + CrowdFollower.LeaderSpeed.ToString("F1") + " m/s");
        return sb.ToString();
    }
}
