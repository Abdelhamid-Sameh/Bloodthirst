using System.Collections;
using UnityEngine;

/// <summary>
/// Room 4: the police line waiting outside the station. Ordinary PoliceAI officers behind their cars, guns up and
/// aimed at the vampire, holding fire (their holdFireWhileVampireInside is this object's zone) until Release().
/// The cars' sirens loop, and the megaphone line plays once when he reaches the street (the Streets stage).
///
/// For Ali's Turning: Officers is the line; turn them as you like. Release() (if ever wanted) lets them open fire.
/// [DefaultExecutionOrder] so the aim pose is set after PoliceAI's own LateUpdate (which lowers the gun while calm).
/// </summary>
[DefaultExecutionOrder(100)]
public class StandoffLine : MonoBehaviour
{
    public static StandoffLine Instance { get; private set; }

    public PoliceAI[] officers;
    [Tooltip("While the vampire is inside this box the line holds fire (each officer's holdFireWhileVampireInside).")]
    public BoxCollider holdFireZone;
    public AudioClip megaphoneLine;
    [Tooltip("Where the megaphone voice comes from (the officer in charge).")]
    public Transform megaphoneAt;
    public float megaphoneDelay = 1.5f;
    [Range(0f, 1f)] public float megaphoneVolume = 1f;
    [Tooltip("Looping sirens on the police cars.")]
    public AudioSource[] sirens;

    public PoliceAI[] Officers => officers;
    public bool Holding => holdFireZone != null && holdFireZone.enabled;

    static readonly int AimingHash = Animator.StringToHash("Aiming");
    Transform vampire;
    bool spoke;

    void Awake() => Instance = this;

    void Start()
    {
        var director = Level2Director.Instance;
        if (director == null) return;
        vampire = director.vampire != null ? director.vampire.transform : null;
        director.onStageChanged.AddListener(s => { if (s == Level2Director.Stage.Streets && !spoke) StartCoroutine(Speak()); });
        foreach (var s in sirens) if (s != null) { s.loop = true; s.Play(); }
    }

    IEnumerator Speak()
    {
        spoke = true;
        yield return new WaitForSeconds(megaphoneDelay);
        // Room 4's news report plays first: the megaphone shouts the moment the picture comes back (Ali)
        if (StreetBroadcast.Playing)
        {
            while (StreetBroadcast.Playing) yield return null;
            yield return new WaitForSeconds(0.5f);
        }

        if (megaphoneLine == null) yield break;
        var src = new GameObject("Megaphone").AddComponent<AudioSource>();
        src.transform.position = megaphoneAt != null ? megaphoneAt.position : transform.position;
        src.spatialBlend = 0.6f;   // mostly heard everywhere, still placed on the line
        src.minDistance = 15f;
        src.maxDistance = 90f;
        src.PlayOneShot(megaphoneLine, megaphoneVolume);
        Destroy(src.gameObject, megaphoneLine.length + 0.5f);
    }

    /// <summary>The line stops holding: they fight like any officer.</summary>
    public void Release()
    {
        if (holdFireZone != null) holdFireZone.enabled = false;
    }

    void LateUpdate()
    {
        if (!Holding || vampire == null) return;
        foreach (var officer in officers)
        {
            if (officer == null || !officer.IsAlive || officer.IsThrall || officer.currentState == PoliceAI.State.Captured) continue;
            Vector3 to = vampire.position - officer.transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
                officer.transform.rotation = Quaternion.RotateTowards(officer.transform.rotation, Quaternion.LookRotation(to), 240f * Time.deltaTime);
            var animator = officer.GetComponentInChildren<Animator>();
            if (animator != null) animator.SetBool(AimingHash, true);
        }
    }
}
