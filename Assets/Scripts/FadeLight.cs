using UnityEngine;

// Fades a light out quadratically and removes it (muzzle flashes, laser impacts).
public class FadeLight : MonoBehaviour
{
    Light lamp;
    float start, duration, age;

    public void Init(float intensity, float seconds)
    {
        lamp = GetComponent<Light>();
        start = intensity;
        duration = seconds;
    }

    void Update()
    {
        age += Time.deltaTime;
        float u = age / duration;
        if (u >= 1f)
        {
            Destroy(gameObject);
            return;
        }
        lamp.intensity = start * (1f - u) * (1f - u);
    }
}
