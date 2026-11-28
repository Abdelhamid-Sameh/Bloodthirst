using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// TEST ONLY (Sohaila): play the Armoured Officer's animations on their own, before the boss AI and combat exist.
/// Jump to the boss area with F8 (vampire's debug keys), then:
///   N = show / hide the boss      M = walk / stand        U = fire      J = reload     I = bash
///   L = hit flinch                O = armor break         Y = die       X = reset him
/// Delete the "Boss_AnimTest" object (or this script) before the scenes are merged.
/// </summary>
public class BossAnimationTester : MonoBehaviour
{
    public BossBodyAnimation boss;
    public float walkSpeed = 1.4f;

    bool walking;

    void Start()
    {
        if (boss != null)
        {
            boss.Fired += () => Debug.Log("[BossAnimationTester] Fired: shotgun blast (muzzle flash + pellets spawn here)");
            boss.BashImpact += () => Debug.Log("[BossAnimationTester] BashImpact: the butt lands (damage here)");
            boss.ReloadDone += () => Debug.Log("[BossAnimationTester] ReloadDone");
            boss.Died += () => Debug.Log("[BossAnimationTester] Died");
        }
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || boss == null) return;

        if (kb.nKey.wasPressedThisFrame) boss.gameObject.SetActive(!boss.gameObject.activeSelf);
        if (!boss.gameObject.activeInHierarchy) return;

        if (kb.mKey.wasPressedThisFrame) { walking = !walking; boss.SetSpeed(walking ? walkSpeed : 0f); }
        if (kb.uKey.wasPressedThisFrame) boss.Fire();
        if (kb.jKey.wasPressedThisFrame) boss.Reload();
        if (kb.iKey.wasPressedThisFrame) boss.Bash();
        if (kb.lKey.wasPressedThisFrame) boss.Hit();
        if (kb.oKey.wasPressedThisFrame) boss.ArmorBreak();
        if (kb.yKey.wasPressedThisFrame) boss.Die();
        if (kb.xKey.wasPressedThisFrame) { walking = false; boss.ResetBody(); }
    }
}
