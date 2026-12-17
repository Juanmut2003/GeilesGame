using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// The smuggler ship can be entered: E at the stern door fades to black, cuts the roof off the hull (the exterior
// is split into "smuggler_ship" below the interior walls and "ship_roof" above) and puts the cowboy in the entrance.
// The rooms follow the hull from the stern to the nose; see ship_interior in BlenderScripts/environment.py.
public class ShipInterior : MonoBehaviour
{
    /// <summary>Scale of the exterior model; matches SHIP_SCALE in environment.py.</summary>
    public const float Scale = 1.6f;
    /// <summary>Deck height above the ground under the ship (top of the ramp, 1.04 * Scale).</summary>
    public const float Deck = 1.664f;

    public struct Room
    {
        public string name;
        public float zMin, zMax;   // ship-local, +Z towards the nose
        public Color light;
        public Vector3 Center => new Vector3(0f, Deck, (zMin + zMax) * 0.5f);
    }

    // ROOM_BOUNDS in environment.py * Scale, Blender -Y -> Unity +Z.
    public static readonly Room[] Rooms =
    {
        new Room { name = "Eingang", zMin = -7.15f, zMax = -4.88f, light = new Color(1f, 0.9f, 0.75f) },
        new Room { name = "Baracken", zMin = -4.88f, zMax = -2.08f, light = new Color(1f, 0.78f, 0.5f) },
        new Room { name = "Kanonenraum", zMin = -2.08f, zMax = 0.48f, light = new Color(1f, 0.55f, 0.4f) },
        new Room { name = "Wohn- & Forschungsraum", zMin = 0.48f, zMax = 4.16f, light = new Color(1f, 0.85f, 0.6f) },
        new Room { name = "Cockpit", zMin = 4.16f, zMax = 6.96f, light = new Color(0.55f, 0.85f, 1f) },
    };

    static readonly Vector3 InsideSpawn = new Vector3(0f, Deck, -6.2f);
    static readonly Vector3 InnerDoorAt = new Vector3(0f, Deck, -6.85f);
    static readonly Vector3 OuterDoorAt = new Vector3(0f, 0.85f, -8.9f);     // middle of the ramp
    static readonly Vector3 OuterDoorPrompt = new Vector3(0f, 3.6f, -7.4f);  // above the stern door
    static readonly Vector3 OutsideSpawn = new Vector3(0f, 0f, -11.1f);      // at the foot of the ramp

    public static ShipInterior Instance { get; private set; }
    public static bool PlayerInside => Instance != null && Instance.inside;
    /// <summary>0..1: screen goes black while walking through the door (drawn by the HUD).</summary>
    public static float Fade { get; private set; }
    public static event Action<string> RoomEntered;
    /// <summary>Fired after entering or leaving (the HUD redraws the map).</summary>
    public static event Action<bool> InsideChanged;

    public bool Busy => busy;
    public int CurrentRoom => room;
    public Transform Root { get; private set; }

    Renderer[] roof, interior;
    Collider[] roofColliders;
    BoxCollider ceiling;
    readonly List<Light> lights = new List<Light>();
    Transform player;
    Rigidbody body;
    PlayerController controller;
    bool inside, busy;
    int room = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        Fade = 0f;
        RoomEntered = null;
        InsideChanged = null;
    }

    public static ShipInterior Create(Transform ship, GameObject roofModel, GameObject interiorModel)
    {
        var go = new GameObject("ShipInterior");
        go.transform.SetPositionAndRotation(ship.position, ship.rotation);
        var s = go.AddComponent<ShipInterior>();
        s.Root = go.transform;
        s.roof = roofModel != null ? roofModel.GetComponentsInChildren<Renderer>() : new Renderer[0];
        s.interior = interiorModel != null ? interiorModel.GetComponentsInChildren<Renderer>() : new Renderer[0];
        // The roof's mesh collider dips to head height in the doorway to the cockpit: outside it keeps people off
        // the hull, inside a flat ceiling above the walls does that job.
        s.roofColliders = roofModel != null ? roofModel.GetComponentsInChildren<Collider>() : new Collider[0];
        s.ceiling = new GameObject("Ceiling").AddComponent<BoxCollider>();
        s.ceiling.transform.SetParent(go.transform, false);
        s.ceiling.center = new Vector3(0f, Deck + 2.45f, -0.1f);
        s.ceiling.size = new Vector3(7f, 0.3f, 15.6f);

        var stash = ShipStash.Create(go.transform, new Vector3(-1.186f, Deck, -2.32f), 180f);
        var console = StarMapConsole.Create(go.transform, new Vector3(0f, Deck, 5.76f));
        var extra = new List<Renderer>(s.interior);
        extra.AddRange(stash.GetComponentsInChildren<Renderer>());
        extra.AddRange(console.GetComponentsInChildren<Renderer>());
        s.interior = extra.ToArray();

        foreach (var r in Rooms)
        {
            var l = new GameObject("RoomLight " + r.name).AddComponent<Light>();
            l.transform.SetParent(go.transform, false);
            l.transform.localPosition = r.Center + Vector3.up * 2.1f;
            l.type = LightType.Point;
            l.color = r.light;
            l.range = 4.8f;
            l.intensity = 1.25f;
            l.shadows = LightShadows.None;
            l.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
            s.lights.Add(l);
        }

        // The upper half of the closed stern door belongs to the roof model; this keeps anyone from jumping
        // through the doorway whatever the meshes do.
        var seal = new GameObject("DoorSeal").AddComponent<BoxCollider>();
        seal.transform.SetParent(go.transform, false);
        seal.center = new Vector3(0f, Deck + 1.7f, -7.32f);
        seal.size = new Vector3(2.8f, 3.4f, 0.25f);

        s.AddDoor(false, OuterDoorAt, OuterDoorPrompt);
        s.AddDoor(true, InnerDoorAt, InnerDoorAt + Vector3.up * 1.7f);
        s.Apply(false);
        Instance = s;
        return s;
    }

    void AddDoor(bool inner, Vector3 local, Vector3 prompt)
    {
        var d = new GameObject(inner ? "InnerDoor" : "OuterDoor").AddComponent<ShipDoor>();
        d.transform.SetParent(transform, false);
        d.transform.localPosition = local;
        d.ship = this;
        d.inner = inner;
        d.promptLocal = prompt;
    }

    void Start()
    {
        var pc = FindObjectOfType<PlayerController>();
        if (pc == null) return;
        player = pc.transform;
        body = pc.GetComponent<Rigidbody>();
        controller = pc;
    }

    public Vector3 World(Vector3 local) => transform.TransformPoint(local);

    /// <summary>Walk through the door: in from outside, out from inside.</summary>
    public void UseDoor()
    {
        if (!busy && player != null) StartCoroutine(Pass(!inside));
    }

    IEnumerator Pass(bool enter)
    {
        busy = true;
        controller.InputLocked = true;
        body.velocity = Vector3.zero;
        Sfx.Play(Sfx.DoorHiss, 0.6f);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.28f)
        {
            Fade = t;
            yield return null;
        }
        Fade = 1f;

        Apply(enter);
        Vector3 at = enter ? InsideSpawn : OutsideSpawn;
        Vector3 p = World(at);
        if (!enter) p.y = WorldBuilder.GroundHeight(p.x, p.z) + 0.05f;
        else p.y += 0.05f;
        Quaternion facing = enter ? transform.rotation : transform.rotation * Quaternion.Euler(0f, 180f, 0f);
        body.position = p;
        body.rotation = facing;
        player.SetPositionAndRotation(p, facing);
        body.velocity = Vector3.zero;
        var cam = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        if (cam != null) cam.Snap();

        yield return new WaitForSeconds(0.12f);
        Sfx.Play(Sfx.Thud, 0.25f);
        for (float t = 1f; t > 0f; t -= Time.deltaTime / 0.35f)
        {
            Fade = t;
            yield return null;
        }
        Fade = 0f;
        controller.InputLocked = false;
        busy = false;
    }

    void Apply(bool on)
    {
        inside = on;
        room = -1;
        foreach (var r in roof) if (r != null) r.enabled = !on;
        foreach (var r in interior) if (r != null) r.enabled = on;
        foreach (var c in roofColliders) if (c != null) c.enabled = !on;
        if (ceiling != null) ceiling.enabled = on;
        foreach (var l in lights) l.enabled = on;
        if (ShipQuest.Instance != null) ShipQuest.Instance.SetCutaway(on);
        CameraFollow.Zoom = on ? 0.72f : 1f;
        InsideChanged?.Invoke(on);
    }

    void Update()
    {
        if (!inside || player == null) return;
        Vector3 local = transform.InverseTransformPoint(player.position);
        // Left the ship some other way (respawn after collapsing): put the roof back on.
        if (!busy && (Mathf.Abs(local.x) > 3f || local.z < -8f || local.z > 8f || local.y < Deck - 1.2f))
        {
            Apply(false);
            return;
        }
        int now = -1;
        for (int i = 0; i < Rooms.Length; i++)
            if (local.z >= Rooms[i].zMin && local.z < Rooms[i].zMax) now = i;
        if (now != room && now >= 0)
        {
            room = now;
            RoomEntered?.Invoke(Rooms[now].name);
        }
        // Lights breathe a little; the gun room's warning lamp pulses.
        for (int i = 0; i < lights.Count; i++)
            lights[i].intensity = i == 2 ? 1.05f + 0.35f * Mathf.Max(0f, Mathf.Sin(Time.time * 3.2f)) : 1.25f + 0.04f * Mathf.Sin(Time.time * 1.7f + i);
    }
}
