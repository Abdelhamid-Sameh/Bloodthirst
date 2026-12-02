using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A red fuel barrel in the courtyard. A punch or the Bat Fang lights it: a short fuse (sparks and a flicker), then it
/// blows. Everyone within radius is hit, more the closer they stand:
///  - the Armoured Officer: armourDamage to his armour from any side (or health once it is gone), and he is knocked off his
///    feet if his armour is gone (BossCombat.TakeExplosion). The trick is to lure him next to a barrel, then set it off;
///  - officers: officerDamage;  - the vampire too (vampireDamage), so he should not stand next to it.
/// Gone afterwards; ResetAll (called when the boss fight starts over) puts every barrel back.
/// </summary>
public class ExplosiveBarrel : MonoBehaviour
{
    public static readonly List<ExplosiveBarrel> All = new List<ExplosiveBarrel>();

    public float fuse = 1.2f;
    public float radius = 4.5f;
    public float armourDamage = 70f;
    public float officerDamage = 80f;
    public float vampireDamage = 25f;
    public AudioClip blastSound;
    public Color tint = new Color(0.55f, 0.07f, 0.05f);

    bool lit, gone;
    Renderer[] renderers;
    Collider[] colliders;
    AudioSource audioSource;

    void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>();
        colliders = GetComponentsInChildren<Collider>();
        var block = new MaterialPropertyBlock();   // red: reads as fuel, and as "something to use"
        foreach (Renderer r in renderers) { r.GetPropertyBlock(block); block.SetColor("_BaseColor", tint); r.SetPropertyBlock(block); }
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 1f;
        audioSource.minDistance = 10f;
        audioSource.maxDistance = 70f;
        audioSource.playOnAwake = false;
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    /// <summary>Lights the fuse (a punch, the Bat Fang, another barrel going off).</summary>
    public void Ignite()
    {
        if (lit || gone) return;
        lit = true;
        StartCoroutine(Burn());
    }

    /// <summary>Every barrel back, unlit (the fight starts over).</summary>
    public static void ResetAll()
    {
        foreach (ExplosiveBarrel b in All.ToArray()) b.Restore();
    }

    void Restore()
    {
        StopAllCoroutines();
        lit = gone = false;
        foreach (Renderer r in renderers) r.enabled = true;
        foreach (Collider c in colliders) c.enabled = true;
    }

    IEnumerator Burn()
    {
        var spark = new GameObject("Fuse").AddComponent<Light>();
        spark.transform.SetParent(transform, false);
        spark.transform.position = transform.position + Vector3.up * 1f;
        spark.type = LightType.Point;
        spark.color = new Color(1f, 0.55f, 0.15f);
        spark.range = 4f;
        Burst(transform.position + Vector3.up * 0.95f, new Color(1f, 0.7f, 0.25f), 0.06f, 2.5f, Mathf.Max(8, (int)(fuse * 40)), fuse, 0.5f);
        for (float t = 0f; t < fuse; t += Time.deltaTime)
        {
            spark.intensity = 2f + 3f * Mathf.PerlinNoise(Time.time * 25f, 0f);
            yield return null;
        }
        Destroy(spark.gameObject);
        Explode();
    }

    void Explode()
    {
        gone = true;
        Vector3 at = transform.position + Vector3.up * 0.6f;
        foreach (Renderer r in renderers) r.enabled = false;
        foreach (Collider c in colliders) c.enabled = false;
        if (blastSound != null) { audioSource.pitch = 0.55f; audioSource.PlayOneShot(blastSound, 1f); }
        StartCoroutine(Flash(at));
        Burst(at, new Color(1f, 0.5f, 0.1f), 0.25f, 7f, 60, 0.05f, 1f);             // fire
        Burst(at, new Color(0.15f, 0.13f, 0.12f, 0.8f), 0.6f, 2f, 30, 0.05f, 2.5f);  // smoke

        foreach (BossCombat boss in BossCombat.All.ToArray())
        {
            float k = Falloff(boss.transform.position);
            if (k > 0f) boss.TakeExplosion(armourDamage * k, at);
        }
        foreach (PoliceAI officer in FindObjectsByType<PoliceAI>(FindObjectsSortMode.None))
        {
            float k = Falloff(officer.transform.position);
            if (k > 0f && officer.CanBeHit) officer.TakeHit(officerDamage * k, transform);
        }
        var director = Level2Director.Instance;
        VampireController v = director != null ? director.vampire : FindFirstObjectByType<VampireController>();
        if (v != null && !v.IsDead && !v.IsSpawnProtected)
        {
            float k = Falloff(v.transform.position);
            var blood = v.GetComponent<VampireBlood>();
            if (k > 0f && blood != null) { v.OnHurt(); blood.TakeDamage(vampireDamage * k); }
        }
        foreach (ExplosiveBarrel other in All.ToArray())   // a chain: the next one catches
            if (other != this && Falloff(other.transform.position) > 0f) other.Ignite();
    }

    // 1 at the barrel, 0.4 at the edge of the radius, 0 beyond
    float Falloff(Vector3 p)
    {
        Vector3 d = p - transform.position; d.y = 0f;
        float m = d.magnitude;
        return m > radius ? 0f : Mathf.Lerp(1f, 0.4f, m / radius);
    }

    IEnumerator Flash(Vector3 at)
    {
        var l = new GameObject("BarrelBlast").AddComponent<Light>();
        l.transform.position = at + Vector3.up;
        l.type = LightType.Point;
        l.color = new Color(1f, 0.6f, 0.25f);
        l.range = 14f;
        for (float t = 0f; t < 0.6f; t += Time.deltaTime) { l.intensity = Mathf.Lerp(60f, 0f, t / 0.6f); yield return null; }
        Destroy(l.gameObject);
    }

    static Material particleMaterial;

    // a one-off burst of soft particles (fire, smoke, sparks)
    static void Burst(Vector3 at, Color color, float size, float speed, int count, float duration, float life)
    {
        var go = new GameObject("BarrelFx");
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = Mathf.Max(0.05f, duration);
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.5f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.4f);
        main.startColor = color;
        main.gravityModifier = color.r > 0.5f ? 0.4f : -0.1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var em = ps.emission;
        if (duration > 0.1f) em.rateOverTime = count / duration;
        else { em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) }); }
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.3f;
        if (particleMaterial == null) particleMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = ThrallAbility.MakeBlobTexture(32) };
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = particleMaterial;
        ps.Play();
    }
}
