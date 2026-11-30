using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Room 4 (Sohaila): which animations a character uses as an ordinary person, as a panicked civilian and as one of the
/// vampire's followers.
///
/// Each entry maps a character's normal Animator Controller (e.g. AJ.controller) to two copies of it:
///   follower  = same states and parameters, but the walk is the "Obedient Walking" shuffle (see WalkMul)
///   panicked  = same states and parameters, but the run is the scared run and the idle is the nervous look-around
/// Because the copies have the same states and parameters, hit / die / bitten and everything else keeps working.
/// Nothing is changed on the Level 1 prefabs: the controller is swapped on the Animator at runtime, and swapped back after.
/// </summary>
[CreateAssetMenu(fileName = "CrowdAnimationSet", menuName = "Bloodthirst/Level 2/Crowd Animation Set")]
public class CrowdAnimationSet : ScriptableObject
{
    public enum Mode { Normal, Panicked, Follower }

    [Serializable]
    public class Entry
    {
        public RuntimeAnimatorController original;
        public RuntimeAnimatorController follower;
        public RuntimeAnimatorController panicked;
    }

    public Entry[] entries = new Entry[0];

    /// <summary>The set in use (Room4Crowd assigns it when the scene starts).</summary>
    public static CrowdAnimationSet Current { get; set; }

    // The controller every character had before we touched him (by Animator instance id), so it can always be put back.
    static readonly Dictionary<int, RuntimeAnimatorController> originals = new Dictionary<int, RuntimeAnimatorController>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        originals.Clear();
        Current = null;
    }

    static readonly int SpeedHash = Animator.StringToHash("Speed");

    /// <summary>Puts this character's animations in the given mode. Safe to call every frame: nothing happens if he is already in it.</summary>
    public static void Apply(GameObject character, Mode mode)
    {
        if (character == null) return;
        Animator animator = character.GetComponentInChildren<Animator>(true);
        if (animator == null) return;

        int id = animator.GetInstanceID();
        if (!originals.TryGetValue(id, out RuntimeAnimatorController original))
        {
            original = animator.runtimeAnimatorController;
            originals[id] = original;
        }

        RuntimeAnimatorController wanted = original;
        CrowdAnimationSet set = Current;
        if (set != null && mode != Mode.Normal)
        {
            foreach (Entry e in set.entries)
            {
                if (e == null || e.original != original) continue;
                RuntimeAnimatorController variant = mode == Mode.Follower ? e.follower : e.panicked;
                if (variant != null) wanted = variant;
                break;
            }
        }
        if (animator.runtimeAnimatorController == wanted) return;

        float speed = HasFloat(animator, "Speed") ? animator.GetFloat(SpeedHash) : 0f;
        animator.runtimeAnimatorController = wanted;
        if (animator.isActiveAndEnabled && animator.isInitialized)
        {
            animator.Rebind();
            animator.Update(0f);
        }
        if (HasFloat(animator, "Speed")) animator.SetFloat(SpeedHash, speed);
    }

    /// <summary>True if this character has a follower / panicked variant (so a missing one can be reported).</summary>
    public static bool HasVariant(GameObject character, Mode mode)
    {
        if (Current == null || character == null) return false;
        Animator animator = character.GetComponentInChildren<Animator>(true);
        if (animator == null) return false;
        if (!originals.TryGetValue(animator.GetInstanceID(), out RuntimeAnimatorController original)) original = animator.runtimeAnimatorController;
        foreach (Entry e in Current.entries)
            if (e != null && e.original == original) return (mode == Mode.Follower ? e.follower : e.panicked) != null;
        return false;
    }

    static bool HasFloat(Animator a, string name)
    {
        foreach (AnimatorControllerParameter p in a.parameters)
            if (p.type == AnimatorControllerParameterType.Float && p.name == name) return true;
        return false;
    }
}
