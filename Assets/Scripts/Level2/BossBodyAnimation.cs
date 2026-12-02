using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Room 3 (Sohaila): the Armoured Officer's body. Plays his animations and gives the other parts of the
/// fight one place to call. It decides nothing: no damage, no AI, no health (Ahmed = AI, Ali = combat).
///
/// Walking: set the Animator float "Speed" (BossIntro does this already): 0 = idle, 1.4 = walk.
///   Fire() / Reload() / Bash()   attacks; return false while he is busy, dead, or staggered
///   Hit()                        small flinch (interrupts whatever he is doing)
///   ArmorBreak()                 the armor breaks: he stumbles backwards, falls, lies there, gets up (about 4.8 s).
///                                While it plays he cannot attack and cannot be flinched (IsStaggered).
///   Die()                        death (if he is down from an armor break he stays lying where he is);
///                                ResetBody() puts him back for a checkpoint
/// Events fire at the right moment of the clip: Fired (shotgun blast: spawn the muzzle flash and pellets),
/// BashImpact (the butt reaches the vampire: damage here), ReloadDone, Died, and for the armor break
/// ArmorBreakLanded (he hits the ground: the open window starts) and ArmorBreakRecovered (he is on his feet).
/// An interrupted attack (Hit / ArmorBreak / Die) never fires its event.
///
/// Weapons: put the shotgun on ShotgunSocket (right hand) and the flashlight on FlashlightSocket,
/// either by dragging them in the hierarchy or with AttachShotgun / AttachFlashlight.
/// </summary>
public class BossBodyAnimation : MonoBehaviour
{
    [Header("Weapon sockets")]
    [Tooltip("Right hand. Drag the shotgun in here (set its local position and rotation until it sits in the hand).")]
    public Transform shotgunSocket;
    [Tooltip("Child of the shotgun socket by default. Drag the flashlight in here (or move this to the left hand).")]
    public Transform flashlightSocket;
    [Tooltip("The shotgun's muzzle (+Z points along the barrel). Spawn the muzzle flash and the pellets here when Fired is raised.")]
    public Transform muzzle;

    [Header("Timing (seconds after the call; these match the clips at the speeds set in the Animator)")]
    public float fireDelay = 0.05f;
    public float fireDuration = 0.4f;
    public float movingFireDuration = 0.9f;
    public float reloadDuration = 3.5f;
    public float bashImpactDelay = 1.0f;
    public float bashDuration = 2.25f;
    public float hitDuration = 1.3f;
    [Tooltip("The whole armor-break sequence: stumble, fall, lie, get up, back on his feet. No attacks or flinches meanwhile.")]
    public float armorBreakDuration = 4.8f;
    [Tooltip("Seconds from ArmorBreak() until he is lying on the ground (the end of the fall).")]
    public float armorLandDelay = 1.5f;
    [Tooltip("Seconds the stumble lasts (the fall and lying part); getting up follows.")]
    public float armorStumbleDuration = 2.6f;
    public float deathDuration = 3.3f;

    public event Action Fired;
    public event Action BashImpact;
    public event Action ReloadDone;
    public event Action Died;
    public event Action ArmorBreakLanded;
    public event Action ArmorBreakRecovered;

    public bool IsDead { get; private set; }
    /// <summary>True while a Stun holds him on the ground (he can be bitten then).</summary>
    public bool IsStunned { get; private set; }
    /// <summary>Keeps a stun going past its time (set while the vampire is biting him).</summary>
    public bool HoldDown { get; set; }
    /// <summary>True for the whole armor-break sequence (falling, lying, getting up): no attacks, no flinches.</summary>
    public bool IsStaggered { get; private set; }
    /// <summary>True while an attack or a stagger is playing: he cannot start another attack.</summary>
    public bool IsBusy => Time.time < busyUntil;

    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int FireHash = Animator.StringToHash("Fire");
    static readonly int ReloadHash = Animator.StringToHash("Reload");
    static readonly int BashHash = Animator.StringToHash("Bash");
    static readonly int HitHash = Animator.StringToHash("Hit");
    static readonly int ArmorBreakHash = Animator.StringToHash("ArmorBreak");
    static readonly int DieHash = Animator.StringToHash("Die");
    static readonly int DeadHash = Animator.StringToHash("Dead");
    static readonly int DownHash = Animator.StringToHash("Down");

    Animator animator;
    float busyUntil;
    float armorStarted;

    void Awake()
    {
        animator = GetComponentInChildren<Animator>(true);
        if (animator == null) Debug.LogWarning("BossBodyAnimation: no Animator found under the boss.", this);
    }

    /// <summary>0 = idle, 1.4 = walk (same as BossIntro).</summary>
    public void SetSpeed(float speed)
    {
        if (animator != null) animator.SetFloat(SpeedHash, speed);
    }

    public bool Fire()
    {
        if (!CanAttack()) return false;
        bool moving = animator.GetFloat(SpeedHash) > 0.1f;
        Begin(FireHash, moving ? movingFireDuration : fireDuration);
        StartCoroutine(Raise(fireDelay, () => Fired?.Invoke()));
        return true;
    }

    public bool Reload()
    {
        if (!CanAttack()) return false;
        Begin(ReloadHash, reloadDuration);
        StartCoroutine(Raise(reloadDuration, () => ReloadDone?.Invoke()));
        return true;
    }

    public bool Bash()
    {
        if (!CanAttack()) return false;
        Begin(BashHash, bashDuration);
        StartCoroutine(Raise(bashImpactDelay, () => BashImpact?.Invoke()));
        return true;
    }

    /// <summary>Small flinch. Cancels an attack in progress (its event does not fire).</summary>
    public void Hit()
    {
        if (animator == null || IsDead || IsStaggered) return;
        Interrupt();
        animator.SetTrigger(HitHash);
        busyUntil = Time.time + hitDuration;
    }

    /// <summary>The armor just broke: he stumbles backwards, falls, lies there for a moment and gets up. He is open while down.</summary>
    public void ArmorBreak()
    {
        if (animator == null || IsDead || IsStaggered) return;
        Interrupt();
        IsStaggered = true;
        armorStarted = Time.time;
        animator.SetBool(DownHash, true);
        animator.SetTrigger(ArmorBreakHash);
        busyUntil = Time.time + armorBreakDuration;
        StartCoroutine(Raise(armorLandDelay, () => ArmorBreakLanded?.Invoke()));
        StartCoroutine(Raise(armorBreakDuration, Recover));
    }

    /// <summary>
    /// Knocked down and held there: he falls like an armour break, lies still (the animation is frozen) for holdSeconds or
    /// until EndStun, then gets up. Used for the phase stuns (the vampire bites him while he is down).
    /// </summary>
    public void Stun(float holdSeconds)
    {
        if (animator == null || IsDead || IsStaggered) return;
        Interrupt();
        IsStaggered = true;
        IsStunned = true;
        armorStarted = Time.time;
        animator.SetBool(DownHash, true);
        animator.SetTrigger(ArmorBreakHash);
        busyUntil = float.MaxValue;
        StartCoroutine(StunRoutine(holdSeconds));
    }

    /// <summary>Ends a stun early: he gets up now.</summary>
    public void EndStun() => IsStunned = false;

    IEnumerator StunRoutine(float hold)
    {
        float landed = armorLandDelay + 0.35f;
        yield return new WaitForSeconds(landed);
        animator.speed = 0f;   // lying still
        for (float t = 0f; (t < hold || HoldDown) && IsStunned; t += Time.deltaTime) yield return null;
        IsStunned = false;
        animator.speed = 1f;
        float rest = Mathf.Max(0.5f, armorBreakDuration - landed);
        busyUntil = Time.time + rest;
        yield return new WaitForSeconds(rest);
        Recover();
    }

    void Recover()
    {
        IsStaggered = false;
        animator.SetBool(DownHash, false);
        ArmorBreakRecovered?.Invoke();
    }

    public void Die()
    {
        if (animator == null || IsDead) return;
        bool wasDown = IsStaggered;
        Interrupt();
        IsDead = true;
        IsStaggered = false;
        animator.SetBool(DeadHash, true);
        busyUntil = float.MaxValue;
        float wait = deathDuration;
        if (wasDown)
        {
            // he is falling or lying from the armor break: the fall finishes and he stays on the ground
            // (a standing death animation would make him pop upright first). Down stays true on purpose.
            float elapsed = Time.time - armorStarted;
            wait = elapsed < armorStumbleDuration ? armorStumbleDuration - elapsed + 0.1f : 0.4f;
        }
        else animator.SetTrigger(DieHash);
        StartCoroutine(Raise(wait, () => Died?.Invoke()));
    }

    /// <summary>Back to standing idle and alive (room checkpoint).</summary>
    public void ResetBody()
    {
        StopAllCoroutines();
        IsDead = false;
        IsStaggered = false;
        IsStunned = false;
        busyUntil = 0f;
        if (animator != null) animator.speed = 1f;
        if (animator == null) return;
        ClearTriggers();
        animator.SetBool(DeadHash, false);
        animator.SetBool(DownHash, false);
        animator.SetFloat(SpeedHash, 0f);
        animator.Rebind();
        BossGunHold hold = animator.GetComponent<BossGunHold>();
        if (hold != null) hold.ResetHold();
        animator.Update(0f);
    }

    public void AttachShotgun(Transform shotgun) { Attach(shotgun, shotgunSocket); }
    public void AttachFlashlight(Transform flashlight) { Attach(flashlight, flashlightSocket); }

    static void Attach(Transform item, Transform socket)
    {
        if (item == null || socket == null) return;
        item.SetParent(socket, false);
        item.localPosition = Vector3.zero;
        item.localRotation = Quaternion.identity;
    }

    bool CanAttack()
    {
        return animator != null && !IsDead && !IsBusy;
    }

    void Begin(int trigger, float duration)
    {
        ClearTriggers();
        animator.SetTrigger(trigger);
        busyUntil = Time.time + duration;
    }

    void Interrupt()
    {
        StopAllCoroutines();
        IsStunned = false;
        if (animator != null) animator.speed = 1f;   // a stun freezes the animator
        ClearTriggers();
    }

    void ClearTriggers()
    {
        animator.ResetTrigger(FireHash);
        animator.ResetTrigger(ReloadHash);
        animator.ResetTrigger(BashHash);
        animator.ResetTrigger(HitHash);
        animator.ResetTrigger(ArmorBreakHash);
        animator.ResetTrigger(DieHash);
    }

    IEnumerator Raise(float delay, Action raise)
    {
        yield return new WaitForSeconds(delay);
        raise();
    }

    void OnDrawGizmos()
    {
        if (shotgunSocket != null) { Gizmos.color = new Color(1f, 0.3f, 0.2f); Gizmos.DrawWireSphere(shotgunSocket.position, 0.06f); }
        if (flashlightSocket != null) { Gizmos.color = new Color(1f, 0.9f, 0.3f); Gizmos.DrawWireSphere(flashlightSocket.position, 0.04f); }
        if (muzzle != null) { Gizmos.color = new Color(1f, 0.5f, 0.1f); Gizmos.DrawWireSphere(muzzle.position, 0.03f); Gizmos.DrawRay(muzzle.position, muzzle.forward * 0.3f); }
    }
}
