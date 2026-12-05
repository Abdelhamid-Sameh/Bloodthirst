using UnityEngine;

/// <summary>
/// Room 4 (Ali): one of the city's last street lamps out in the sand, failing: it stutters off and on at random.
/// Not a LightFlicker lamp on purpose, so it never burns the vampire (LightExposure only counts LightFlicker lights).
/// </summary>
public class DyingLampFlicker : MonoBehaviour
{
    [Range(0f, 1f)] public float onChance = 0.55f;
    public float minGap = 0.05f, maxGap = 0.9f;

    Light[] lights;
    float[] base_;
    float next;

    void Awake()
    {
        lights = GetComponentsInChildren<Light>();
        base_ = new float[lights.Length];
        for (int i = 0; i < lights.Length; i++) base_[i] = lights[i].intensity;
    }

    void Update()
    {
        if (Time.time < next) return;
        next = Time.time + Random.Range(minGap, maxGap);
        bool on = Random.value < onChance;
        float k = on ? Random.Range(0.6f, 1f) : Random.Range(0f, 0.08f);
        for (int i = 0; i < lights.Length; i++) lights[i].intensity = base_[i] * k;
    }
}
