using UnityEngine;

// With a grenade in the hotbar hand the cowboy turns towards the mouse; a dotted arc and a ring show where it
// will land. Left click: wind up and throw overhand (the arm is swung in code on top of the animation).
public class GrenadeThrower : MonoBehaviour
{
    public const float MaxRange = 13f;
    const float WindUp = 0.26f, Release = 0.34f, Swing = 0.42f, Recover = 0.7f;

    /// <summary>Grenade selected and ready (arc shown).</summary>
    public bool Armed { get; private set; }
    public Vector3 Target { get; private set; }
    public int Thrown { get; private set; }

    /// <summary>Tests: aim here instead of the mouse.</summary>
    public Vector3? ForcedTarget { get; set; }
    /// <summary>Tests: throw now.</summary>
    public bool ForceThrow { get; set; }

    PlayerController controller;
    PlayerInteraction interaction;
    Inventory inventory;
    PlayerStats stats;
    CowboyAnimator anim;
    Camera cam;
    Collider[] body;
    public Vector3 LastFrom { get; private set; }
    public Vector3 LastVelocity { get; private set; }
    Transform upperArmR, forearmR;
    LineRenderer arc, ring;
    float throwStart = -10f;
    bool released, wasArmed;
    Vector3 throwTarget;
    float lastNotice = -10f;

    void Start()
    {
        controller = GetComponent<PlayerController>();
        interaction = GetComponent<PlayerInteraction>();
        inventory = GetComponent<Inventory>();
        stats = GetComponent<PlayerStats>();
        anim = GetComponentInChildren<CowboyAnimator>();
        body = GetComponentsInChildren<Collider>(true);
        cam = Camera.main;
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "UpperArm.R") upperArmR = t;
            else if (t.name == "Forearm.R") forearmR = t;
        }
        var mat = new Material(Shader.Find("Sprites/Default"));
        arc = MakeLine("GrenadeArc", mat, 24, 0.05f);
        ring = MakeLine("GrenadeRing", mat, 41, 0.05f);
        ring.loop = true;
    }

    LineRenderer MakeLine(string name, Material mat, int points, float width)
    {
        var lr = new GameObject(name).AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.positionCount = points;
        lr.widthMultiplier = width;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.enabled = false;
        return lr;
    }

    bool Throwing => Time.time - throwStart < Recover;

    void Update()
    {
        if (anim == null || !anim.Ready) return;
        var slot = inventory.SelectedSlot;
        bool grenade = !slot.Empty && slot.id == ItemId.Grenade;
        Armed = grenade && !stats.IsDead && !interaction.Busy && !interaction.Using && !GameHUD.ScreenOpen
                && !controller.Running && !ShipInterior.PlayerInside;
        bool aiming = Armed || Throwing;

        if (aiming)
        {
            if (!Throwing) Target = ForcedTarget ?? MouseTarget();
            Vector3 d = (Throwing ? throwTarget : Target) - transform.position;
            d.y = 0f;
            controller.AimDirection = d.sqrMagnitude > 0.09f ? d.normalized : (Vector3?)null;
        }
        else if (wasArmed) controller.AimDirection = null;
        wasArmed = aiming;

        bool click = ForceThrow || (Input.GetMouseButtonDown(0) && !GameHUD.ScreenOpen);
        ForceThrow = false;
        if (click && grenade && ShipInterior.PlayerInside && Time.time - lastNotice > 2f)
        {
            lastNotice = Time.time;
            interaction.Notify("Nicht im Schiff – draußen werfen!");
        }
        if (click && Armed && !Throwing)
        {
            throwStart = Time.time;
            released = false;
            throwTarget = Target;
            Sfx.Play(Sfx.Clink, 0.35f);
        }
        if (Throwing && !released && Time.time - throwStart >= Release) Launch();

        DrawPreview(Armed && !Throwing);
    }

    void Launch()
    {
        released = true;
        int index = inventory.IndexOf(ItemId.Grenade);
        if (index < 0) return;
        Vector3 from = anim.HandSocket != null ? anim.HandSocket.position : transform.position + Vector3.up * 1.7f;
        inventory.RemoveOne(index);
        interaction.HideHeld(0.45f);
        LastFrom = from;
        LastVelocity = Velocity(from, throwTarget);
        Grenade.Throw(from, LastVelocity, Items.Get(ItemId.Grenade).damage, body);
        Thrown++;
        Sfx.Play(Sfx.Whoosh, 0.5f);
    }

    static float FlightTime(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        d.y = 0f;
        return Mathf.Clamp(d.magnitude / 9f, 0.55f, 1.25f);   // short throws still arc
    }

    static Vector3 Velocity(Vector3 from, Vector3 to)
    {
        float t = FlightTime(from, to);
        return (to - from) / t - 0.5f * Physics.gravity * t;
    }

    Vector3 MouseTarget()
    {
        Vector3 p = transform.position;
        var plane = new Plane(Vector3.up, p);
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        Vector3 at = plane.Raycast(ray, out float enter) ? ray.GetPoint(enter) : p + transform.forward * 6f;
        Vector3 d = at - p;
        d.y = 0f;
        if (d.magnitude > MaxRange) at = p + d.normalized * MaxRange;
        at.y = WorldBuilder.GroundHeight(at.x, at.z) + 0.05f;
        return at;
    }

    void DrawPreview(bool show)
    {
        arc.enabled = ring.enabled = show;
        if (!show) return;
        Vector3 from = anim.HandSocket != null ? anim.HandSocket.position + Vector3.up * 0.4f : transform.position + Vector3.up * 1.8f;
        Vector3 v = Velocity(from, Target);
        float t = FlightTime(from, Target);
        float pulse = 0.55f + 0.2f * Mathf.Sin(Time.time * 6f);
        var c = new Color(1f, 0.55f, 0.25f, pulse);
        arc.startColor = new Color(c.r, c.g, c.b, 0.05f);
        arc.endColor = c;
        for (int i = 0; i < arc.positionCount; i++)
        {
            float u = t * i / (arc.positionCount - 1);
            arc.SetPosition(i, from + v * u + 0.5f * Physics.gravity * u * u);
        }
        ring.startColor = ring.endColor = new Color(1f, 0.4f, 0.2f, pulse * 0.8f);
        for (int i = 0; i < ring.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / (ring.positionCount - 1);
            Vector3 q = Target + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Grenade.Radius;
            q.y = WorldBuilder.GroundHeight(q.x, q.z) + 0.08f;
            ring.SetPosition(i, q);
        }
    }

    void OnDestroy()
    {
        if (arc != null) Destroy(arc.gameObject);
        if (ring != null) Destroy(ring.gameObject);
    }

    // Overhand throw on top of whatever the legs do: the arm turns one full circle about the shoulder,
    // back and up (wind-up), over the top and forward (let go at about 45 degrees up), down to the side again.
    void LateUpdate()
    {
        if (!Throwing || upperArmR == null) return;
        float t = Time.time - throwStart;
        float swing, elbow;
        if (t < WindUp)
        {
            float u = Mathf.SmoothStep(0f, 1f, t / WindUp);
            swing = 150f * u;
            elbow = 75f * u;
        }
        else if (t < Swing)
        {
            float u = Mathf.SmoothStep(0f, 1f, (t - WindUp) / (Swing - WindUp));
            swing = Mathf.Lerp(150f, 300f, u);
            elbow = Mathf.Lerp(75f, 0f, u);
        }
        else
        {
            float u = Mathf.SmoothStep(0f, 1f, (t - Swing) / (Recover - Swing));
            swing = Mathf.Lerp(300f, 360f, u);
            elbow = 0f;
        }
        Vector3 right = transform.right;
        upperArmR.rotation = Quaternion.AngleAxis(swing, right) * upperArmR.rotation;
        if (forearmR != null) forearmR.rotation = Quaternion.AngleAxis(elbow, right) * forearmR.rotation;
    }
}
