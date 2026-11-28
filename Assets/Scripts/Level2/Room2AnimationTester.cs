using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// TEST ONLY (Sohaila): lets you see the Room 2 animations before Ali's Throw and Ahmed's squad exist.
/// Jump to the corridor with F6 (vampire's debug keys), then:
///   T = vampire throw animation        B = spawn two officers at the squad door, they burst in
///   H = hit reaction on those officers  C = remove them
/// Delete the "Room2_AnimTest" object (or this script) before the scenes are merged.
/// </summary>
public class Room2AnimationTester : MonoBehaviour
{
    public VampireThrowAnimation throwAnimation;
    [Tooltip("Where the squad comes in (the SquadOfThree marker).")]
    public Transform squadDoor;
    public GameObject[] officerPrefabs;
    public float burstSeconds = 3f;

    readonly List<GameObject> spawned = new List<GameObject>();

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.tKey.wasPressedThisFrame && throwAnimation != null)
        {
            throwAnimation.Released -= OnReleased;
            throwAnimation.Released += OnReleased;
            throwAnimation.Play();
        }
        if (kb.bKey.wasPressedThisFrame) SpawnSquad();
        if (kb.hKey.wasPressedThisFrame) HitAll();
        if (kb.cKey.wasPressedThisFrame) Clear();
    }

    void OnReleased() { Debug.Log("[Room2AnimationTester] hand let go: the projectile would spawn now."); }

    void SpawnSquad()
    {
        if (squadDoor == null || officerPrefabs == null || officerPrefabs.Length == 0) return;
        Clear();
        for (int i = 0; i < 2; i++)
        {
            Vector3 want = squadDoor.position + new Vector3(0f, 0f, (i == 0 ? -1.2f : 1.2f));
            if (NavMesh.SamplePosition(want, out NavMeshHit hit, 4f, NavMesh.AllAreas)) want = hit.position;
            GameObject prefab = officerPrefabs[i % officerPrefabs.Length];
            GameObject o = Instantiate(prefab, want, Quaternion.Euler(0f, -90f, 0f));   // facing down the corridor, towards the vampire
            o.name = "TEST_" + prefab.name + "_" + i;
            OfficerBurstInAnimation burst = o.GetComponent<OfficerBurstInAnimation>();
            if (burst != null) burst.RunFor(burstSeconds);
            spawned.Add(o);
        }
    }

    void HitAll()
    {
        foreach (GameObject o in spawned)
        {
            if (o == null) continue;
            Animator a = o.GetComponentInChildren<Animator>();
            if (a != null) { a.ResetTrigger("Hit"); a.SetTrigger("Hit"); }
        }
    }

    void Clear()
    {
        foreach (GameObject o in spawned) if (o != null) Destroy(o);
        spawned.Clear();
    }
}
