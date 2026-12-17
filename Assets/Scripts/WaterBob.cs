using UnityEngine;

/// <summary>The cave lagoon's surface and the boat on it float up and down a little.</summary>
public class WaterBob : MonoBehaviour
{
    public float amount = 0.025f;
    Vector3 start;
    float seed, yaw;

    void Start()
    {
        start = transform.localPosition;
        yaw = transform.localEulerAngles.y;
        seed = Random.value * 10f;
    }

    void Update()
    {
        transform.localPosition = start + Vector3.up * Mathf.Sin(Time.time * 1.1f + seed) * amount;
        if (amount > 0.03f)
            transform.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 0.9f + seed) * 2f, yaw, Mathf.Sin(Time.time * 0.7f) * 2.5f);
    }
}