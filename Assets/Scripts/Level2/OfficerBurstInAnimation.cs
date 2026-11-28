using UnityEngine;

/// <summary>
/// Room 2 (Sohaila): the officers' "burst in" animation.
///
/// While active, the officer plays a fast rifle run instead of the normal walk/run blend (Police1Animator and
/// Police2Animator have a "BurstIn" state for it). When it ends he drops into a short ready stance and then
/// returns to the normal PoliceAI animations. Hit, death and bitten animations still interrupt it as usual.
///
/// Movement and timing stay with PoliceAI / the squad logic (Ahmed). Call Begin() when the officer starts
/// running through the squad door and End() when he has arrived (or use RunFor).
/// The hit reaction needs nothing extra: PoliceAI already plays the "Hit" trigger when the projectile lands.
/// </summary>
public class OfficerBurstInAnimation : MonoBehaviour
{
    static readonly int BurstInHash = Animator.StringToHash("BurstIn");

    Animator animator;
    bool hasParam;
    Coroutine timer;

    /// <summary>True from Begin() until End().</summary>
    public bool IsBurstingIn { get; private set; }

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
            if (p.type == AnimatorControllerParameterType.Bool && p.name == "BurstIn") hasParam = true;
        if (!hasParam)
            Debug.LogWarning("OfficerBurstInAnimation: this officer's Animator has no \"BurstIn\" parameter (use Police1Animator / Police2Animator).", this);
    }

    /// <summary>Start the burst-in run.</summary>
    public void Begin()
    {
        IsBurstingIn = true;
        if (hasParam) animator.SetBool(BurstInHash, true);
    }

    /// <summary>End the run: a short ready stance, then back to normal.</summary>
    public void End()
    {
        if (timer != null) { StopCoroutine(timer); timer = null; }
        IsBurstingIn = false;
        if (hasParam) animator.SetBool(BurstInHash, false);
    }

    /// <summary>Burst-in run for a fixed time, then End().</summary>
    public void RunFor(float seconds)
    {
        Begin();
        if (timer != null) StopCoroutine(timer);
        timer = StartCoroutine(EndAfter(seconds));
    }

    System.Collections.IEnumerator EndAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        timer = null;
        End();
    }

    void OnDisable()
    {
        timer = null;
        IsBurstingIn = false;
        if (hasParam && animator != null) animator.SetBool(BurstInHash, false);
    }
}
