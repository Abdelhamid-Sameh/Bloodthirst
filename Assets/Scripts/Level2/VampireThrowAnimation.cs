using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Room 2 (Sohaila): plays the vampire's throw animation.
///
/// The animation lives on its own upper-body layer of VampireGameplay.controller, so he can throw while
/// standing or running without his legs freezing. This script only starts it and tells you when his hand
/// lets go, so the projectile appears at the right frame.
///
/// For Ali's Throw ability:
///   throwAnim.Released += SpawnProjectile;   // once, e.g. in Awake
///   if (throwAnim.Play()) { /* spend the throw, turn towards the mouse... */ }
/// Released fires ~0.5 s after Play(): spawn the projectile there, not at the key press.
/// Nothing here deals damage or spawns anything, and it never touches VampireController.
/// </summary>
[RequireComponent(typeof(Animator))]
public class VampireThrowAnimation : MonoBehaviour
{
    [Tooltip("Seconds from Play() until his hand lets go of the projectile (the clip's release is at 0.9 s, played at 1.8x).")]
    public float releaseDelay = 0.5f;

    [Tooltip("Shortest time between two throws. The whole motion takes about 0.75 s.")]
    public float minInterval = 0.75f;

    /// <summary>Fired when the hand lets go. Spawn the projectile here.</summary>
    public event Action Released;

    /// <summary>True while a throw is playing.</summary>
    public bool IsThrowing => Time.time < busyUntil;

    static readonly int ThrowHash = Animator.StringToHash("Throw");

    Animator animator;
    VampireController vampire;
    bool hasThrowParam;
    float busyUntil;

    void Awake()
    {
        animator = GetComponent<Animator>();
        vampire = GetComponent<VampireController>();
        foreach (AnimatorControllerParameter p in animator.parameters)
            if (p.type == AnimatorControllerParameterType.Trigger && p.name == "Throw") hasThrowParam = true;
        if (!hasThrowParam)
            Debug.LogWarning("VampireThrowAnimation: the Animator controller has no \"Throw\" trigger (expected in VampireGameplay).", this);
    }

    /// <summary>Starts the throw. Returns false (and does nothing) if he is dead, already throwing, or has no Throw animation.</summary>
    public bool Play()
    {
        if (!hasThrowParam || IsThrowing) return false;
        if (vampire != null && vampire.IsDead) return false;
        animator.ResetTrigger(ThrowHash);
        animator.SetTrigger(ThrowHash);
        busyUntil = Time.time + minInterval;
        StartCoroutine(ReleaseAfterDelay());
        return true;
    }

    /// <summary>Stops a throw in progress without firing Released (use when the room resets).</summary>
    public void Cancel()
    {
        StopAllCoroutines();
        busyUntil = 0f;
        if (animator != null && hasThrowParam) animator.ResetTrigger(ThrowHash);
    }

    IEnumerator ReleaseAfterDelay()
    {
        yield return new WaitForSeconds(releaseDelay);
        if (vampire != null && vampire.IsDead) yield break;   // died during the wind-up: nothing is thrown
        Released?.Invoke();
    }

    void OnDisable()
    {
        busyUntil = 0f;
    }

    [ContextMenu("Test throw")]
    void TestThrow()
    {
        if (!Application.isPlaying) { Debug.Log("VampireThrowAnimation: enter Play mode first."); return; }
        Released -= LogRelease;
        Released += LogRelease;
        Play();
    }

    void LogRelease() { Debug.Log("VampireThrowAnimation: Released (spawn the projectile now)."); }
}
