using UnityEngine;

/// <summary>
/// Room 4 (Sohaila): the crowd and the panicked civilians. One of these sits in the scene (object "Room4_Crowd").
///
/// - Holds the animation set (follower / panicked controllers of every character) and the crowd's tuning.
/// - From the Streets stage on, ordinary civilians use their panicked animations: the nervous look-around instead of the idle, and
///   the scared run when they flee. (Level 1's own animations are untouched: before the Streets stage nothing changes.)
/// - When somebody is turned (CrowdFollower.Recruited), every civilian within scareRadius who has not been turned is terrified and runs.
///   So the Turning leaves the street half a crowd and half empty, with the rest running for their lives.
///
/// Ali's Turning only has to call CrowdFollower.RecruitAround(...) or CrowdFollower.Recruit(...); nothing else is needed.
/// </summary>
public class Room4Crowd : MonoBehaviour
{
    public static Room4Crowd Instance { get; private set; }

    /// <summary>The animations ordinary civilians use right now (Normal until the Streets stage).</summary>
    public static CrowdAnimationSet.Mode CivilianMode { get; private set; } = CrowdAnimationSet.Mode.Normal;

    [Tooltip("Follower / panicked version of every character's Animator Controller.")]
    public CrowdAnimationSet animations;
    public CrowdSettings settings = new CrowdSettings();

    [Header("Panicked civilians")]
    public bool panickedCivilians = true;
    [Tooltip("Civilians use their panicked animations from this stage on.")]
    public Level2Director.Stage panicFromStage = Level2Director.Stage.Streets;
    [Tooltip("When somebody is turned, the civilians nearby (not turned) panic and run.")]
    public bool scareWhenSomeoneIsTurned = true;
    public float scareRadius = 35f;

    bool scareDue;
    float scareAt, nextSweep;
    Level2Director director;

    void Awake()
    {
        Instance = this;
        CivilianMode = CrowdAnimationSet.Mode.Normal;
        CrowdAnimationSet.Current = animations;
        CrowdFollower.Settings = settings;
    }

    void OnEnable() { CrowdFollower.Recruited += OnRecruited; }
    void OnDisable() { CrowdFollower.Recruited -= OnRecruited; }

    void Start()
    {
        director = Level2Director.Instance;
        if (director != null)
        {
            director.onStageChanged.AddListener(OnStage);
            OnStage(director.Current);
        }
    }

    void OnDestroy()
    {
        if (director != null) director.onStageChanged.RemoveListener(OnStage);
        if (Instance == this)
        {
            Instance = null;
            CivilianMode = CrowdAnimationSet.Mode.Normal;
        }
    }

    void OnStage(Level2Director.Stage stage)
    {
        CivilianMode = panickedCivilians && stage >= panicFromStage ? CrowdAnimationSet.Mode.Panicked : CrowdAnimationSet.Mode.Normal;
        ApplyToCivilians();
    }

    /// <summary>Turns the panicked animations on or off for the civilians (the tester uses it).</summary>
    public void SetPanicked(bool on)
    {
        CivilianMode = on ? CrowdAnimationSet.Mode.Panicked : CrowdAnimationSet.Mode.Normal;
        ApplyToCivilians();
    }

    void ApplyToCivilians()
    {
        foreach (HumanAI h in FindObjectsByType<HumanAI>(FindObjectsSortMode.None))
        {
            if (!h.IsAlive || h.GetComponent<CrowdFollower>() != null) continue;
            CrowdAnimationSet.Apply(h.gameObject, CivilianMode);
        }
    }

    void OnRecruited(CrowdFollower follower)
    {
        if (!scareWhenSomeoneIsTurned) return;
        scareDue = true;
        scareAt = Time.time + 0.35f;   // the whole Turning happens in one frame: scare the rest once it is over
    }

    void Update()
    {
        if (GameState.Paused) return;

        if (Time.time >= nextSweep)
        {
            nextSweep = Time.time + 1.5f;   // anyone who appeared since (a restored or spawned human)
            ApplyToCivilians();
        }

        if (scareDue && Time.time >= scareAt)
        {
            scareDue = false;
            ScareTheRest();
        }
    }

    void ScareTheRest()
    {
        Transform vampire = director != null && director.vampire != null ? director.vampire.transform : null;
        if (vampire == null) return;
        foreach (HumanAI h in FindObjectsByType<HumanAI>(FindObjectsSortMode.None))
        {
            if (!h.IsAlive || !h.enabled || h.IsThrall || h.GetComponent<CrowdFollower>() != null) continue;
            if (h.currentState != HumanAI.State.Idle && h.currentState != HumanAI.State.Walking) continue;
            Vector3 d = h.transform.position - vampire.position;
            d.y = 0f;
            if (d.magnitude > scareRadius) continue;
            h.FreezeInFear(Random.Range(0.2f, 0.7f));   // a moment of terror, then he runs (the scared run)
        }
    }
}
