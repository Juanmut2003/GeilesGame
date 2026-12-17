using UnityEngine;

public class CameraFollow : MonoBehaviour
{
    public Transform target;
    public Vector3 offset = new Vector3(0, 7.5f, -7.5f);
    public float smooth = 5f;
    public float verticalSmooth = 2.5f;

    static float shakeAmount, shakeUntil, shakeDuration;

    /// <summary>Target distance factor (closer inside the ship).</summary>
    public static float Zoom = 1f;
    float zoom = 1f;
    /// <summary>Moves the point the camera looks at (e.g. between the cowboy and someone he talks to).</summary>
    public static Vector3 FocusShift;
    Vector3 shift;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Zoom = 1f; FocusShift = Vector3.zero; }

    /// <summary>Jump straight to the target (after a teleport).</summary>
    public void Snap()
    {
        if (target == null) return;
        zoom = Zoom;
        height = target.position.y;
        transform.position = target.position + offset * zoom;
        transform.LookAt(target.position + Vector3.up);
        shakeOffset = Vector3.zero;
    }

    /// <summary>Shakes the view (metres of jitter) for a moment; stronger shakes win over weaker ones.</summary>
    public static void Shake(float amount, float duration)
    {
        float remaining = Mathf.Max(0f, shakeUntil - Time.time) / Mathf.Max(0.01f, shakeDuration) * shakeAmount;
        if (amount < remaining) return;
        shakeAmount = amount;
        shakeDuration = duration;
        shakeUntil = Time.time + duration;
    }

    float height;
    Vector3 shakeOffset;

    void Start()
    {
        if (target != null) height = target.position.y;
    }

    void LateUpdate()
    {
        if (target == null) return;
        transform.position -= shakeOffset;
        // Follow jumps more lazily than horizontal movement so the view doesn't bounce.
        height = Mathf.Lerp(height, target.position.y, 1f - Mathf.Exp(-verticalSmooth * Time.deltaTime));
        shift = Vector3.Lerp(shift, FocusShift, 1f - Mathf.Exp(-3f * Time.deltaTime));
        Vector3 focus = new Vector3(target.position.x, height, target.position.z) + shift;
        zoom = Mathf.Lerp(zoom, Zoom, 1f - Mathf.Exp(-3f * Time.deltaTime));
        transform.position = Vector3.Lerp(transform.position, focus + offset * zoom, 1f - Mathf.Exp(-smooth * Time.deltaTime));
        transform.LookAt(focus + Vector3.up);

        float k = Mathf.Clamp01((shakeUntil - Time.time) / Mathf.Max(0.01f, shakeDuration));
        float a = shakeAmount * k * k;
        float t = Time.time * 38f;
        shakeOffset = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, Mathf.PerlinNoise(t, 5.1f) - 0.5f) * 2f * a;
        transform.position += shakeOffset;
    }
}
