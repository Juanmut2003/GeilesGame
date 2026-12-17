using UnityEngine;

public class CampfireFlicker : MonoBehaviour
{
    public Light fireLight;
    public float baseIntensity = 1.6f;

    Vector3 baseScale;
    float seed;

    void Start()
    {
        baseScale = transform.localScale;
        seed = Random.value * 100f;
    }

    void Update()
    {
        float t = Time.time * 6f + seed;
        float n = Mathf.PerlinNoise(t, 0.3f);
        float n2 = Mathf.PerlinNoise(0.7f, t * 1.3f);
        transform.localScale = new Vector3(
            baseScale.x * (0.9f + 0.2f * n2),
            baseScale.y * (0.8f + 0.4f * n),
            baseScale.z * (0.9f + 0.2f * n2));
        transform.localRotation = Quaternion.Euler(0, t * 8f, 0);
        if (fireLight != null)
            fireLight.intensity = baseIntensity * (0.75f + 0.5f * n);
    }
}
