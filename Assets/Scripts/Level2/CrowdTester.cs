using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// TEST ONLY (Sohaila): lets you see the Room 4 crowd and the panicked civilians before Ali's Turning exists.
/// On Play it skips the cells and puts the vampire in the middle of the city street, with extra people duplicated
/// into it and everybody behaving normally. Then press the on-screen button (or 7) to turn everyone around him into
/// obedient followers. (Untick Start In City to play the level from the beginning and use F9 instead.)
///   7 or the button = turn everyone around him (what the Turning will do)
///                                                                  8 = add a test crowd of followers around him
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
    [Tooltip("Everybody within this distance of the vampire is turned (the real Turning will use its own radius).")]
    public float turnRadius = 70f;
    public int testCrowdSize = 16;

    [Header("Start of the test")]
    [Tooltip("On Play: skip the cells, stand in the city street and let everybody behave normally until you turn them.")]
    public bool startInCity = true;
    [Tooltip("Where the vampire stands and where the extra people are put (the CiviliansToTurn marker).")]
    public Transform startPoint;
    [Tooltip("People duplicated into the street so it looks like a real crowd (on top of the 8 already there).")]
    public int extraPeople = 45;
    [Tooltip("The extra people are spread over this distance around the start point.")]
    public float populateRadius = 38f;
    public bool showButtons = true;
    [Tooltip("Walking speed of the automatic march. The vampire's own speed is 6 (9.6 sprinting).")]
    public float marchSpeed = 5f;

    readonly List<GameObject> spawned = new List<GameObject>();
    readonly List<GameObject> population = new List<GameObject>();
    int humanCount;
    float countTimer;
    NavMeshPath marchPath;
    int marchCorner;
    bool marching;
    Transform vampire;
    CharacterController body;

    void Start()
    {
        VampireController v = FindFirstObjectByType<VampireController>();
        if (v != null) { vampire = v.transform; body = v.GetComponent<CharacterController>(); }
        if (startInCity) StartCoroutine(BeginInCity());
    }

    IEnumerator BeginInCity()
    {
        // let Level2Director and the wake-up start first, then take over
        for (int i = 0; i < 4; i++) yield return null;
        if (vampire == null) yield break;
        VampireWakeUp wake = FindFirstObjectByType<VampireWakeUp>();
        if (wake != null) wake.SkipToAwake();
        Level2Director dir = Level2Director.Instance;
        if (dir != null)
        {
            RoomCheckpoint streets = null;
            foreach (RoomCheckpoint c in dir.checkpoints) if (c != null && c.stage == Level2Director.Stage.Streets) streets = c;
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            if (streets != null)
            {
                System.Reflection.MethodInfo place = typeof(Level2Director).GetMethod("Place", any);
                System.Reflection.MethodInfo setStage = typeof(Level2Director).GetMethod("SetStage", any);
                if (place != null) place.Invoke(dir, new object[] { streets });
                streets.Reach();
                if (setStage != null) setStage.Invoke(dir, new object[] { streets.stage });
            }
        }
        yield return null;
        // everybody normal until the button is pressed (the Streets stage would otherwise start them panicked)
        if (Room4Crowd.Instance != null) Room4Crowd.Instance.SetPanicked(false);
        Vector3 at = startPoint != null ? startPoint.position : vampire.position;
        if (NavMesh.SamplePosition(at, out NavMeshHit hit, 8f, NavMesh.AllAreas)) at = hit.position;
        if (body != null) body.enabled = false;
        vampire.position = at;
        vampire.rotation = Quaternion.LookRotation(Vector3.left);
        if (body != null) body.enabled = true;
        Populate();
    }

    void Update()
    {
        if (marching) MarchStep();
        countTimer -= Time.deltaTime;
        if (countTimer <= 0f) { countTimer = 0.5f; CountHumans(); }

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
        LevelToast.Show("Test: turned", n + " followers (" + CrowdFollower.Count + " in the crowd)" + (CrowdFollower.LastUnreachable > 0 ? ", " + CrowdFollower.LastUnreachable + " unreachable behind walls" : ""));
    }

    /// <summary>Duplicates the civilian prefabs into the street around the start point so it looks like a real crowd.</summary>
    public void Populate()
    {
        if (civilianPrefabs == null || civilianPrefabs.Length == 0 || extraPeople <= 0) return;
        Vector3 centre = startPoint != null ? startPoint.position : (vampire != null ? vampire.position : Vector3.zero);
        List<Vector3> taken = new List<Vector3>();
        foreach (HumanAI h in FindObjectsByType<HumanAI>(FindObjectsSortMode.None)) taken.Add(h.transform.position);
        if (vampire != null) taken.Add(vampire.position);
        int made = 0;
        for (int tries = 0; tries < extraPeople * 40 && made < extraPeople; tries++)
        {
            Vector2 r = Random.insideUnitCircle * populateRadius;
            Vector3 want = centre + new Vector3(r.x, 0f, r.y);
            if (!NavMesh.SamplePosition(want, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
            bool crowded = false;
            foreach (Vector3 t in taken) if ((t - hit.position).sqrMagnitude < 1.5f * 1.5f) { crowded = true; break; }
            if (crowded) continue;
            if (!CrowdFollower.CanWalkTo(hit.position, centre)) continue;   // not behind a building: only where they can walk to the street
            GameObject prefab = civilianPrefabs[made % civilianPrefabs.Length];
            GameObject g = Instantiate(prefab, hit.position, Quaternion.Euler(0f, Random.value * 360f, 0f));
            g.name = "CROWD_" + prefab.name + "_" + made;
            population.Add(g);
            taken.Add(hit.position);
            made++;
        }
        CountHumans();
    }

    void CountHumans()
    {
        int n = 0;
        foreach (HumanAI h in FindObjectsByType<HumanAI>(FindObjectsSortMode.None)) if (h.IsAlive && h.GetComponent<CrowdFollower>() == null) n++;
        humanCount = n;
    }

    void OnGUI()
    {
        if (!showButtons) return;
        float k = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
        GUILayout.BeginArea(new Rect(10f, 10f, 300f, 200f), GUI.skin.box);
        GUILayout.Label("Room 4 crowd test");
        GUILayout.Label("Normal people: " + humanCount + "     Followers: " + CrowdFollower.Count);
        if (GUILayout.Button("Turn everyone around me into followers  (7)")) TurnAround();
        if (GUILayout.Button(marching ? "Stop walking  (0)" : "Walk west to the castle  (0)")) { if (marching) StopMarch(); else StartMarch(); }
        if (GUILayout.Button("Release followers  (9)")) Clear();
        GUILayout.EndArea();
        GUI.matrix = old;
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
