using UnityEngine;

/// <summary>
/// Room 4 (Ali): a civilian who has gathered to watch the standoff outside the station.
/// He stays where he stands and keeps facing the vampire (turning to follow him as he walks), until he runs,
/// is caught, dies, or is turned by the Turning (then Sohaila's CrowdFollower takes over and this does nothing).
/// [DefaultExecutionOrder] so the facing is set after HumanAI and the NavMeshAgent have moved him.
/// </summary>
[DefaultExecutionOrder(150)]
[DisallowMultipleComponent]
public class Onlooker : MonoBehaviour
{
    [Tooltip("Degrees per second he turns to keep the vampire in front of him.")]
    public float turnSpeed = 160f;
    [Tooltip("Each onlooker looks a little to the side of the vampire, so the crowd does not stare in perfect unison.")]
    public float lookSpread = 10f;

    HumanAI human;
    Transform vampire;
    float offset;

    void Awake()
    {
        human = GetComponent<HumanAI>();
        offset = Random.Range(-lookSpread, lookSpread);
        if (human != null) human.wanderRadius = 0f;   // they hold their place in the crowd
    }

    void LateUpdate()
    {
        if (vampire == null)
        {
            var v = Level2Director.Instance != null ? Level2Director.Instance.vampire : null;
            if (v == null) return;
            vampire = v.transform;
        }
        if (human == null || !human.enabled || GetComponent<CrowdFollower>() != null) return;
        if (human.currentState == HumanAI.State.Fleeing || human.currentState == HumanAI.State.Captured || human.currentState == HumanAI.State.Dead) return;

        Vector3 to = vampire.position - transform.position;
        to.y = 0f;
        if (to.sqrMagnitude < 0.01f) return;
        Quaternion want = Quaternion.LookRotation(to) * Quaternion.Euler(0f, offset, 0f);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
    }
}
