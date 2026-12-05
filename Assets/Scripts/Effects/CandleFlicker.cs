using UnityEngine;

/// <summary>
/// A soft candle flicker for a point light: small, smooth changes in brightness and a tiny drift,
/// never the on/off stutter of a dying lamp. Used by the candles in the keep's dining room.
/// (It is not a LightFlicker, so it never burns the vampire.)
/// </summary>
[RequireComponent(typeof(Light))]
public class CandleFlicker : MonoBehaviour
{
    [Range(0f, 0.6f)] public float amount = 0.25f;
    public float speed = 6f;
    public float drift = 0.02f;

    Light lamp;
    float baseIntensity, seed;
    Vector3 basePosition;

    void Awake()
    {
        lamp = GetComponent<Light>();
        baseIntensity = lamp.intensity;
        basePosition = transform.localPosition;
        seed = Random.value * 100f;
    }

    void Update()
    {
        float t = Time.time * speed + seed;
        float n = Mathf.PerlinNoise(t, seed) * 0.7f + Mathf.PerlinNoise(t * 2.7f, seed + 3f) * 0.3f;
        lamp.intensity = baseIntensity * (1f - amount * 0.5f + amount * n);
        transform.localPosition = basePosition + new Vector3(Mathf.PerlinNoise(t * 0.5f, 7f) - 0.5f, 0f, Mathf.PerlinNoise(9f, t * 0.5f) - 0.5f) * drift;
    }
}
