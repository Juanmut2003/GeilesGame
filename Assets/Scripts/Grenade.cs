using System.Collections.Generic;
using UnityEngine;

// A thrown grenade: bounces, blinks faster and faster and goes off after its fuse. Hurts every stone creature
// in the blast (less towards the edge), knocks the cowboy back if he stands too close and scatters loose rocks.
public class Grenade : MonoBehaviour
{
    public const float Fuse = 2f;
    public const float Radius = 4f;

    public static readonly List<Grenade> Live = new List<Grenade>();
    public static int Exploded { get; private set; }

    float damage, born;
    Light blink;
    Renderer[] renderers;
    float nextBeep;
    bool done;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Live.Clear();
        Exploded = 0;
    }

    /// <summary>Where it went off (tests).</summary>
    public static Vector3 LastBlast { get; private set; }
    public static Grenade Throw(Vector3 from, Vector3 velocity, float damage, Collider[] ignore)
    {
        var go = new GameObject("Grenade");
        go.transform.position = from;
        var model = Fx.SpawnModel(Items.Get(ItemId.Grenade).model, go.transform);
        if (model != null)
        {
            model.transform.localPosition = new Vector3(0f, -0.045f, 0f);
            model.transform.localScale = Vector3.one * 1.25f;
        }
        var col = go.AddComponent<SphereCollider>();
        col.radius = 0.055f;
        col.material = new PhysicMaterial("Grenade") { bounciness = 0.35f, dynamicFriction = 0.6f, staticFriction = 0.7f, bounceCombine = PhysicMaterialCombine.Maximum };
        if (ignore != null) foreach (var other in ignore) if (other != null) Physics.IgnoreCollision(col, other);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.4f;
        rb.angularDrag = 1.5f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.velocity = velocity;
        rb.angularVelocity = new Vector3(Random.Range(-9f, 9f), Random.Range(-4f, 4f), Random.Range(-9f, 9f));

        var g = go.AddComponent<Grenade>();
        g.damage = damage;
        g.born = Time.time;
        g.renderers = go.GetComponentsInChildren<Renderer>();
        g.blink = new GameObject("Blink").AddComponent<Light>();
        g.blink.transform.SetParent(go.transform, false);
        g.blink.type = LightType.Point;
        g.blink.color = new Color(1f, 0.25f, 0.15f);
        g.blink.range = 2.2f;
        g.blink.intensity = 0f;
        g.blink.shadows = LightShadows.None;
        Live.Add(g);
        return g;
    }

    void OnDestroy() => Live.Remove(this);

    void OnCollisionEnter(Collision c)
    {
        // A direct hit on a creature: drop at its feet instead of bouncing back to the thrower.
        if (c.collider.GetComponentInParent<IDamageable>() != null)
        {
            var rb = GetComponent<Rigidbody>();
            rb.velocity = new Vector3(rb.velocity.x * 0.08f, Mathf.Min(0f, rb.velocity.y), rb.velocity.z * 0.08f);
        }
        if (c.relativeVelocity.magnitude > 2f) Sfx.Play(Sfx.Clink, Mathf.Clamp01(c.relativeVelocity.magnitude / 10f) * 0.5f);
    }

    void Update()
    {
        if (done) return;
        float age = Time.time - born;
        float left = Fuse - age;
        // Blinks and beeps faster towards the end.
        float rate = Mathf.Lerp(3f, 14f, age / Fuse);
        bool on = Mathf.Repeat(age * rate, 1f) < 0.35f;
        blink.intensity = on ? 2.4f : 0f;
        if (on && Time.time >= nextBeep)
        {
            nextBeep = Time.time + 1f / rate;
            Sfx.Play(Sfx.Tick, 0.25f + 0.25f * age / Fuse);
        }
        if (left <= 0f) Explode();
    }

    void Explode()
    {
        done = true;
        Exploded++;
        Vector3 p = transform.position + Vector3.up * 0.1f;
        LastBlast = p;
        Fx.Flash(p, new Color(1f, 0.6f, 0.25f), 14f, 9f, 0.35f);
        Fx.Burst(p, new Color(1f, 0.85f, 0.4f, 0.05f), new Color(1f, 0.45f, 0.15f, 0.2f), 40, 7f, 0.07f, 0.2f, 0.45f, 0.25f);
        Fx.Burst(p, new Color(0.35f, 0.9f, 1f, 0.1f), new Color(0.8f, 1f, 1f, 0.2f), 18, 5f, 0.05f, 0.1f, 0.35f, 0.15f);
        Fx.Burst(p, new Color(0.28f, 0.27f, 0.27f, 1f), new Color(0.5f, 0.49f, 0.48f, 1f), 26, 2.6f, 0.2f, -0.25f, 1.8f, 0.6f);
        Fx.Burst(p, new Color(0.45f, 0.36f, 0.24f, 1f), new Color(0.3f, 0.25f, 0.18f, 1f), 20, 4.5f, 0.06f, 1.6f, 0.9f, 0.3f);
        Sfx.Play(Sfx.Explosion, 0.9f);

        var player = FindObjectOfType<PlayerController>();
        float playerDist = player != null ? Vector3.Distance(player.transform.position, p) : 99f;
        CameraFollow.Shake(Mathf.Lerp(0.45f, 0.08f, Mathf.InverseLerp(2f, 18f, playerDist)), 0.6f);

        var hit = new HashSet<IDamageable>();
        foreach (var c in Physics.OverlapSphere(p, Radius, ~0, QueryTriggerInteraction.Collide))
        {
            var target = c.GetComponentInParent<IDamageable>();
            if (target == null || !hit.Add(target)) continue;
            Vector3 at = c.ClosestPoint(p);
            float d = Vector3.Distance(at, p);
            float k = Mathf.Lerp(1f, 0.35f, Mathf.InverseLerp(1f, Radius, d));
            target.TakeDamage(damage * k, at, at - p);
        }
        foreach (var c in Physics.OverlapSphere(p, Radius))
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic && c.attachedRigidbody.gameObject != gameObject
                && c.GetComponentInParent<PlayerController>() == null)
                c.attachedRigidbody.AddExplosionForce(9f, p, Radius, 0.6f, ForceMode.VelocityChange);

        // Too close: the cowboy gets hurt and thrown back.
        if (player != null && playerDist < Radius * 0.8f && !ShipInterior.PlayerInside)
        {
            var stats = player.GetComponent<PlayerStats>();
            float k = 1f - playerDist / (Radius * 0.8f);
            if (stats != null && !stats.IsDead) stats.Damage(Mathf.Round(8f + 27f * k));
            Vector3 push = player.transform.position - p;
            push.y = 0f;
            player.Knockback(push.normalized * (3f + 5f * k) + Vector3.up * (2f + 2f * k));
        }
        Destroy(gameObject);
    }
}
