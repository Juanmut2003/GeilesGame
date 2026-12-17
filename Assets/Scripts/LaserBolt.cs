using UnityEngine;

// A laser bolt (green from the pistol, blue from the rifle): a glowing core with a soft halo and a moving light. Raycasts ahead every frame
// and bursts into sparks on whatever it hits.
public class LaserBolt : MonoBehaviour
{
    public static readonly Color Green = new Color(0.35f, 1f, 0.42f);

    const float MaxDistance = 48f, Length = 0.75f;
    const int IgnoreMask = (1 << 2) | (1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer);
    // Pirate bolts fly through other pirates and hit the player (layer 2) instead.
    const int HostileIgnoreMask = (1 << Pirate.Layer) | (1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer);

    static readonly System.Collections.Generic.Dictionary<Color, Mesh> coreMeshes = new System.Collections.Generic.Dictionary<Color, Mesh>();
    static Material haloMaterial;

    Vector3 dir;
    Color color;
    float damage, speed, width = 1f, burn;
    float travelled;
    int pierce;
    bool hostile;
    Collider lastHit;
    Transform core;
    LineRenderer halo;
    Light glow;

    /// <summary>pierce: enemies it flies through before stopping; hostile: fired by pirates, hurts the player.</summary>
    public static void Fire(Vector3 origin, Vector3 direction, Color color, float damage, float speed, int pierce = 0, bool hostile = false, float width = 1f, float burn = 0f)
    {
        var go = new GameObject(hostile ? "PirateBolt" : "LaserBolt");
        go.transform.position = origin;
        var bolt = go.AddComponent<LaserBolt>();
        bolt.color = color;
        bolt.damage = damage;
        bolt.speed = speed;
        bolt.pierce = pierce;
        bolt.hostile = hostile;
        bolt.width = width;
        bolt.burn = burn;
        bolt.Init(direction.normalized);
    }

    void Init(Vector3 direction)
    {
        dir = direction;
        transform.rotation = Quaternion.LookRotation(dir);

        core = new GameObject("Core").transform;
        core.SetParent(transform, false);
        core.gameObject.AddComponent<MeshFilter>().sharedMesh = CoreMesh(color);
        core.localScale = new Vector3(width, width, 1f);
        var mr = core.gameObject.AddComponent<MeshRenderer>();
        mr.sharedMaterial = Fx.PropMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        halo = gameObject.AddComponent<LineRenderer>();
        halo.sharedMaterial = HaloMaterial;
        halo.useWorldSpace = true;
        halo.positionCount = 2;
        halo.numCapVertices = 4;
        halo.widthCurve = new AnimationCurve(new Keyframe(0f, 0.03f * width), new Keyframe(0.7f, 0.24f * width), new Keyframe(1f, 0.16f * width));
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(Color.Lerp(color, Color.white, 0.7f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.75f), new GradientAlphaKey(0.45f, 1f) });
        halo.colorGradient = g;
        halo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        glow = new GameObject("Glow").AddComponent<Light>();
        glow.transform.SetParent(transform, false);
        glow.type = LightType.Point;
        glow.color = color;
        glow.range = 3f;
        glow.intensity = 2.2f;
        glow.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        UpdateVisual();
    }

    void Update()
    {
        float step = speed * Time.deltaTime;
        if (Physics.Raycast(transform.position, dir, out RaycastHit hit, step, ~(hostile ? HostileIgnoreMask : IgnoreMask), QueryTriggerInteraction.Ignore)
            && hit.collider != lastHit)
        {
            if (Impact(hit)) return;
        }
        transform.position += dir * step;
        travelled += step;
        UpdateVisual();
        if (travelled > MaxDistance) Destroy(gameObject);
    }

    void UpdateVisual()
    {
        // The bolt grows out of the muzzle instead of starting behind it.
        float len = Mathf.Min(Length, travelled + 0.05f);
        core.localPosition = new Vector3(0, 0, -len * 0.5f);
        core.localScale = new Vector3(width, width, len);
        halo.SetPosition(0, transform.position - dir * len * 1.25f);
        halo.SetPosition(1, transform.position + dir * 0.05f);
    }

    /// <summary>True when the bolt is used up.</summary>
    bool Impact(RaycastHit hit)
    {
        if (hostile)
        {
            var stats = hit.collider.GetComponentInParent<PlayerStats>();
            if (stats != null && !stats.IsDead)
            {
                stats.Damage(damage);
                var pc = stats.GetComponent<PlayerController>();
                if (pc != null) pc.Knockback(new Vector3(dir.x, 0f, dir.z).normalized * 2.2f);
            }
        }
        else
        {
            var target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null)
            {
                target.TakeDamage(damage, hit.point, dir);
                if (burn > 0f && target is IEnemy) Burning.Apply(target, damage * burn);   // ember core
                if (pierce > 0 && target is IEnemy)
                {
                    // Flies on through, a little weaker.
                    pierce--;
                    damage *= 0.7f;
                    lastHit = hit.collider;
                    Fx.Burst(hit.point, new Color(color.r, color.g, color.b, 0.1f), Color.Lerp(color, Color.white, 0.75f) * new Color(1f, 1f, 1f, 0.2f), 8, 2.6f, 0.03f, 0.5f, 0.35f, 0.02f);
                    transform.position = hit.point + dir * 0.05f;
                    travelled += hit.distance;
                    return false;
                }
            }
        }
        Vector3 p = hit.point + hit.normal * 0.04f;
        Fx.Burst(p, new Color(color.r, color.g, color.b, 0.1f), Color.Lerp(color, Color.white, 0.75f) * new Color(1f, 1f, 1f, 0.2f), 16, 3.6f, 0.035f, 0.9f, 0.45f, 0.02f);
        Fx.Burst(p, new Color(0.25f, 0.25f, 0.25f, 1f), new Color(0.45f, 0.45f, 0.42f, 1f), 5, 0.8f, 0.06f, -0.08f, 0.9f, 0.05f);
        Fx.Flash(p, color, 4f, 4f, 0.12f);
        Sfx.Play(Sfx.Zap, hostile ? 0.25f : 0.35f);
        Destroy(gameObject);
        return true;
    }

    static Mesh CoreMesh(Color c)
    {
        if (coreMeshes.TryGetValue(c, out var mesh) && mesh != null) return mesh;
        // Thin box from z=-0.5 to 0.5 (scaled to the bolt length); vertex alpha below 1 = emissive.
        mesh = Fx.ColoredBox(new Vector3(0.05f, 0.05f, 1f), new Color(c.r * 0.9f, c.g * 0.95f, c.b * 0.9f, 0.45f));
        coreMeshes[c] = mesh;
        return mesh;
    }

    static Material HaloMaterial
    {
        get
        {
            if (haloMaterial == null)
                haloMaterial = new Material(Shader.Find("Sprites/Default")) { name = "LaserHalo" };
            return haloMaterial;
        }
    }
}
