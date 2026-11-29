using UnityEngine;

/// <summary>
/// Room 3 (Sohaila): keeps the Armoured Officer holding his shotgun properly. Lives on the object with the Animator.
///
/// Why it exists: the walk clip has his arms hanging down (he would drag the shotgun on the ground), and the idle
/// is a pistol pose with his hands only 12 cm apart (the shotgun's fore-end is 38 cm from the grip).
/// So while he is standing or walking (the Locomotion state):
///   1. the "UpperBody" layer plays the gun-ready pose over the walk, so the legs walk and the arms hold the gun;
///   2. the left hand is pulled onto the fore-end (leftHandGrip, a child of the shotgun).
/// In every other state (fire, reload, bash, hit, armor break, death) both fade out and the clip's own arms play.
/// </summary>
[RequireComponent(typeof(Animator))]
public class BossGunHold : MonoBehaviour
{
    [Tooltip("Empty object on the shotgun's fore-end (the underside where the left hand goes).")]
    public Transform leftHandGrip;
    [Range(0f, 1f)] public float leftHandStrength = 1f;
    [Tooltip("How fast the gun-ready pose fades in and out (per second).")]
    public float blendSpeed = 8f;

    Animator animator;
    int upperLayer = -1;
    float weight;

    void Awake()
    {
        animator = GetComponent<Animator>();
        upperLayer = animator.GetLayerIndex("UpperBody");
    }

    void Update()
    {
        if (animator == null || upperLayer < 0) return;
        AnimatorStateInfo now = animator.GetCurrentAnimatorStateInfo(0);
        bool inTransition = animator.IsInTransition(0);
        bool locomotion = inTransition
            ? animator.GetNextAnimatorStateInfo(0).IsName("Locomotion")   // arriving in Locomotion: fade in
            : now.IsName("Locomotion");
        float target = locomotion ? 1f : 0f;
        weight = Mathf.MoveTowards(weight, target, blendSpeed * Time.deltaTime);
        animator.SetLayerWeight(upperLayer, weight);
    }

    void OnAnimatorIK(int layerIndex)
    {
        if (leftHandGrip == null) return;
        float w = weight * leftHandStrength;
        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, w);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
        if (w > 0f) animator.SetIKPosition(AvatarIKGoal.LeftHand, leftHandGrip.position);
    }

    /// <summary>Drop the blend (use after ResetBody / Rebind).</summary>
    public void ResetHold()
    {
        weight = 0f;
        if (animator != null && upperLayer >= 0) animator.SetLayerWeight(upperLayer, 0f);
    }
}
