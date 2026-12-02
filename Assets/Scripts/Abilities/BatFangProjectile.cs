using UnityEngine;

/// <summary>
/// The Bat Fang in flight (thrown by ThrowAbility).
/// Out: it spins along a straight line at chest height. The first officer or human it meets takes damage and staggers
/// (hit reaction); a wall stops it with a spark. Either way, or at the end of its reach, it turns and flies back to the
/// vampire's hand like a boomerang. On the way back it passes through walls but cuts everyone in its path (each once), then is caught.
/// </summary>
public class BatFangProjectile : MonoBehaviour
{
    enum Phase { Out, Back }

    ThrowAbility owner;
    Vector3 direction;
    Vector3 start;
    Phase phase;
    float backSpeed, age;
    Transform spin;

    /// <summary>Launch from where it is, along dir (flattened).</summary>
    public void Launch(ThrowAbility thrower, Vector3 dir)
    {
        owner = thrower;
        dir.y = 0f;
        direction = dir.sqrMagnitude > 0.0001f ? dir.normalized : thrower.transform.forward;
        start = transform.position;
        phase = Phase.Out;
        backSpeed = owner.returnSpeed * 0.4f;
        spin = transform.childCount > 0 ? transform.GetChild(0) : transform;
        transform.rotation = Quaternion.LookRotation(direction);
    }

    void Update()
    {
        if (owner == null) { Destroy(gameObject); return; }
        float dt = Time.deltaTime;
        age += dt;
        spin.Rotate(Vector3.up, owner.spinSpeed * dt, Space.Self);

        if (phase == Phase.Out)
        {
            float step = owner.speed * dt;
            Vector3 from = transform.position;
            if (CheckHit(from, step)) return;
            transform.position = from + direction * step;
            if (Vector3.Distance(start, transform.position) >= owner.range) TurnBack();
        }
        else
        {
            // back to his hand, faster and faster, through everything
            Vector3 hand = owner.CatchPoint;
            backSpeed = Mathf.MoveTowards(backSpeed, owner.returnSpeed, owner.returnSpeed * 2f * dt);
            Vector3 to = hand - transform.position;
            float step = backSpeed * dt;
            if (to.magnitude <= Mathf.Max(0.5f, step) || age > 6f) { owner.OnCaught(this); return; }
            HitOnTheWayBack(transform.position, to.normalized, step);
            transform.position += to.normalized * step;
        }
    }

    /// <summary>Sweeps the next step; true if it hit something (and turned back).</summary>
    bool CheckHit(Vector3 from, float step)
    {
        RaycastHit[] hits = Physics.SphereCastAll(from, owner.hitRadius, direction, step, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit h in hits)
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(owner.transform) || t.IsChildOf(transform)) continue;
            Vector3 point = h.distance > 0f ? h.point : h.collider.ClosestPoint(from);

            PoliceAI officer = h.collider.GetComponentInParent<PoliceAI>();
            if (officer != null)
            {
                if (!officer.CanBeHit) continue;   // already down, grabbed, or his own thrall: fly on
                transform.position = point;
                owner.OnHitTarget(officer.gameObject, point);
                officer.TakeHit(owner.damage, owner.transform);
                if (officer.IsAlive) officer.HoldForFight(owner.staggerSeconds);
                struckOut = officer.gameObject;
                TurnBack();
                return true;
            }
            BossCombat boss = h.collider.GetComponentInParent<BossCombat>();
            if (boss != null)
            {
                if (!boss.CanBeHit) continue;
                transform.position = point;
                owner.OnHitTarget(boss.gameObject, point);
                boss.TakeThrow(owner.damage, point);
                struckOut = boss.gameObject;
                TurnBack();
                return true;
            }
            HumanAI human = h.collider.GetComponentInParent<HumanAI>();
            if (human != null)
            {
                if (!human.CanBeHit) continue;
                transform.position = point;
                owner.OnHitTarget(human.gameObject, point);
                human.TakeHit(owner.damage, owner.transform);
                struckOut = human.gameObject;
                TurnBack();
                return true;
            }

            // a wall, a door, a prop: it bounces off with a spark (and lights a fuel barrel)
            ExplosiveBarrel barrel = h.collider.GetComponentInParent<ExplosiveBarrel>();
            if (barrel != null) barrel.Ignite();
            transform.position = point - direction * 0.05f;
            owner.OnHitWall(point);
            TurnBack();
            return true;
        }
        return false;
    }

    // On the way back it cuts through everyone in its path (walls do not stop it), each person once,
    // except whoever it just struck on the way out (it starts the return inside him).
    readonly System.Collections.Generic.HashSet<GameObject> struckBack = new System.Collections.Generic.HashSet<GameObject>();
    GameObject struckOut;

    void HitOnTheWayBack(Vector3 from, Vector3 dir, float step)
    {
        foreach (RaycastHit h in Physics.SphereCastAll(from, owner.hitRadius, dir, step, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(owner.transform)) continue;
            Vector3 point = h.distance > 0f ? h.point : h.collider.ClosestPoint(from);
            PoliceAI officer = h.collider.GetComponentInParent<PoliceAI>();
            if (officer != null)
            {
                if (!officer.CanBeHit || officer.gameObject == struckOut || !struckBack.Add(officer.gameObject)) continue;
                owner.OnHitTarget(officer.gameObject, point);
                officer.TakeHit(owner.damage, owner.transform);
                if (officer.IsAlive) officer.HoldForFight(owner.staggerSeconds);
                continue;
            }
            BossCombat boss = h.collider.GetComponentInParent<BossCombat>();
            if (boss != null)
            {
                if (!boss.CanBeHit || boss.gameObject == struckOut || !struckBack.Add(boss.gameObject)) continue;
                owner.OnHitTarget(boss.gameObject, point);
                boss.TakeThrow(owner.damage, point);
                continue;
            }
            HumanAI human = h.collider.GetComponentInParent<HumanAI>();
            if (human != null)
            {
                if (!human.CanBeHit || human.gameObject == struckOut || !struckBack.Add(human.gameObject)) continue;
                owner.OnHitTarget(human.gameObject, point);
                human.TakeHit(owner.damage, owner.transform);
            }
        }
    }

    void TurnBack()
    {
        phase = Phase.Back;
    }
}
