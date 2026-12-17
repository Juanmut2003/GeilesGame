using UnityEngine;

// Makes a quest item lying in the grass easy to spot up close: a soft glow, a faint light pillar,
// sparkles and a slow spin.
public class QuestPartBeacon : MonoBehaviour
{
    public Color color = Color.cyan;

    Light glow;
    LineRenderer beam;
    float nextSparkle, seed;

    void Start()
    {
        seed = Random.value * 10f;
        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = Vector3.up * 0.45f;
        glow = lightGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = color;
        glow.range = 2.8f;
        glow.intensity = 1.2f;
        glow.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));

        var beamGo = new GameObject("Pillar") { layer = 2 };
        beamGo.transform.SetParent(transform, false);
        beam = beamGo.AddComponent<LineRenderer>();
        beam.material = new Material(Shader.Find("Sprites/Default"));
        beam.useWorldSpace = true;
        beam.positionCount = 2;
        beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beam.receiveShadows = false;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0.45f, 0f), new GradientAlphaKey(0f, 1f) });
        beam.colorGradient = g;
    }

    void Update()
    {
        float t = Time.time + seed;
        transform.Rotate(0f, 30f * Time.deltaTime, 0f, Space.World);
        glow.intensity = 1.1f + 0.5f * Mathf.Sin(t * 2.6f);
        Vector3 p = transform.position;
        beam.SetPosition(0, p + Vector3.up * 0.15f);
        beam.SetPosition(1, p + Vector3.up * 2.6f);
        beam.startWidth = 0.12f + 0.04f * Mathf.Sin(t * 3f);
        beam.endWidth = 0.02f;
        if (Time.time >= nextSparkle)
        {
            nextSparkle = Time.time + 0.9f;
            Fx.Burst(p + Vector3.up * 0.3f, new Color(color.r, color.g, color.b, 0.15f), new Color(1f, 1f, 0.9f, 0.2f), 5, 0.8f, 0.03f, -0.12f, 1.0f, 0.2f);
        }
    }
}
