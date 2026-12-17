using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// The first quest: the smuggler ship is broken. Four spare parts lie somewhere on the meadow (each one
// guarded by a sleeping stone creature); brought to the ramp they are built in one after another, and with
// the last one the ship powers up. Damage smokes and sparks until it is fixed.
public class ShipQuest : MonoBehaviour
{
    public static ShipQuest Instance { get; private set; }
    /// <summary>Good news for a banner.</summary>
    public static event Action<string> Announce;
    public static event Action Changed;

    public const float SearchRadius = 7f;

    public class Part
    {
        public ItemId id;
        public string fixModel;
        public Vector3 socket;          // ship-local, where the part goes
        public bool smokes, sparks;
        public Pickupable pickup;       // null once collected
        public Vector3 spot, searchCenter;
        public bool installed;
        public GameObject fix;
        public float nextSmoke, nextSpark;
        public ItemData Data => Items.Get(id);
    }

    public readonly List<Part> Parts = new List<Part>();
    public bool Repaired { get; private set; }
    public bool Repairing { get; private set; }
    public Transform Ship { get; private set; }
    public ShipRepairPoint RepairPoint { get; private set; }

    public int Total => Parts.Count;
    public int InstalledCount { get { int n = 0; foreach (var p in Parts) if (p.installed) n++; return n; } }
    public int CarriedCount { get { int n = 0; foreach (var p in Parts) if (Carried(p)) n++; return n; } }
    public int FoundCount { get { int n = 0; foreach (var p in Parts) if (Found(p)) n++; return n; } }
    public bool Carried(Part p) => !p.installed && inventory != null && inventory.Count(p.id) > 0;
    public bool Found(Part p) => p.installed || p.pickup == null || Carried(p);

    Transform holder;
    Inventory inventory;
    Transform player;
    GameObject glow;
    readonly List<Light> engineLights = new List<Light>();
    float nextExhaust;

    // Blender (x, y, z) -> Unity ship-local (-x, z, -y); see BlenderScripts/environment.py
    static Vector3 B(float x, float y, float z) => new Vector3(-x, z, -y);
    static readonly Vector3 RampFoot = B(0f, 7.1f, 0f);
    static readonly Vector3[] Exhausts = { B(2.25f, 5.2f, 1.5f), B(-2.25f, 5.2f, 1.5f) };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        Announce = null;
        Changed = null;
    }

    public static ShipQuest Create(Transform ship, IList<(ItemId id, Pickupable pickup)> spots)
    {
        var go = new GameObject("ShipQuest");
        var q = go.AddComponent<ShipQuest>();
        q.Ship = ship;
        go.transform.SetPositionAndRotation(ship.position, ship.rotation);
        go.transform.localScale = ship.lossyScale;   // sockets are in the unscaled model's space
        q.holder = go.transform;

        (ItemId id, string fix, Vector3 socket, bool smokes, bool sparks)[] defs =
        {
            (ItemId.ShipCore, "ship_fix_core", B(0f, 2.4f, 3.0f), true, false),
            (ItemId.ShipCoil, "ship_fix_coil", B(2.92f, 2.5f, 1.5f), true, true),
            (ItemId.ShipNav, "ship_fix_nav", B(0f, -4.62f, 2.35f), false, true),
            (ItemId.ShipPlate, "ship_fix_plate", B(1.62f, 0.3f, 1.95f), true, true),
        };
        var rng = new System.Random(99);
        foreach (var d in defs)
        {
            var part = new Part { id = d.id, fixModel = d.fix, socket = d.socket, smokes = d.smokes, sparks = d.sparks };
            foreach (var s in spots)
                if (s.id == d.id)
                {
                    part.pickup = s.pickup;
                    part.spot = s.pickup.transform.position;
                    // The map only shows a rough area: the part is somewhere inside the circle.
                    double a = rng.NextDouble() * Math.PI * 2, r = 1.5 + rng.NextDouble() * 3.5;
                    part.searchCenter = part.spot + new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a)) * (float)r;
                }
            q.Parts.Add(part);
        }

        var point = new GameObject("RepairPoint");
        point.transform.SetParent(go.transform, false);
        point.transform.localPosition = RampFoot;
        point.transform.position = new Vector3(point.transform.position.x, WorldBuilder.GroundHeight(point.transform.position.x, point.transform.position.z), point.transform.position.z);
        q.RepairPoint = point.AddComponent<ShipRepairPoint>();
        q.RepairPoint.quest = q;
        Instance = q;
        return q;
    }

    public Vector3 SocketWorld(Part p) => holder.TransformPoint(p.socket);
    public Vector3 StandPoint => RepairPoint.transform.position;
    public Quaternion StandFacing => Quaternion.LookRotation(holder.forward);

    void Start()
    {
        var pc = FindObjectOfType<PlayerController>();
        if (pc != null)
        {
            player = pc.transform;
            inventory = pc.GetComponent<Inventory>();
            inventory.Added += OnAdded;
            inventory.Changed += () => Changed?.Invoke();
        }
        StartCoroutine(Intro());
    }

    IEnumerator Intro()
    {
        yield return new WaitForSeconds(3f);
        Announce?.Invoke("Dein Schiff ist kaputt!  Finde die 4 Ersatzteile auf der Wiese  (M: Karte)");
        Sfx.Play(Sfx.Chime, 0.4f);
        Changed?.Invoke();
    }

    void OnAdded(int slot, ItemId id, int amount)
    {
        foreach (var p in Parts)
            if (p.id == id && !p.installed)
            {
                int found = FoundCount;
                Announce?.Invoke(found < Total
                    ? $"{p.Data.name} gefunden!  ({found}/{Total})  Bring es zum Schiff"
                    : $"{p.Data.name} gefunden!  Alle Teile da – ab zum Schiff!");
                Sfx.Play(Sfx.Found, 0.55f);
                Changed?.Invoke();
            }
    }

    // ------------------------------------------------------------ repairing

    public Part NextCarried()
    {
        foreach (var p in Parts) if (Carried(p)) return p;
        return null;
    }

    /// <summary>Builds the part in: takes it from the inventory, the repaired piece appears on the ship.</summary>
    public void Install(Part p)
    {
        if (p.installed || inventory == null) return;
        int slot = inventory.IndexOf(p.id);
        if (slot < 0) return;
        inventory.RemoveOne(slot);
        p.installed = true;
        p.fix = Fx.SpawnModel(p.fixModel, holder);
        if (p.fix != null) StartCoroutine(FlashIn(p.fix));
        Vector3 at = SocketWorld(p);
        Fx.Burst(at, new Color(1f, 0.75f, 0.3f, 0.1f), new Color(1f, 1f, 0.8f, 0.2f), 22, 3.2f, 0.035f, 1.2f, 0.6f, 0.1f);
        Fx.Burst(at, new Color(0.35f, 0.93f, 1f, 0.15f), new Color(0.8f, 1f, 1f, 0.2f), 12, 1.6f, 0.05f, -0.2f, 0.9f, 0.1f);
        Fx.Flash(at, new Color(0.5f, 0.95f, 1f), 4f, 5f, 0.4f);
        Sfx.Play(Sfx.Zap, 0.6f);
        Sfx.Play(Sfx.Chime, 0.45f);
        Changed?.Invoke();
        if (InstalledCount == Total) StartCoroutine(PowerUp());
    }

    public void SetRepairing(bool on) => Repairing = on;

    bool cutaway;

    /// <summary>While the player is inside the ship the roof is cut away: repairs and lights up there are hidden.</summary>
    public void SetCutaway(bool on)
    {
        cutaway = on;
        foreach (var p in Parts)
            if (p.fix != null && OnRoof(p))
                foreach (var r in p.fix.GetComponentsInChildren<Renderer>()) r.enabled = !on;
        if (glow != null)
            foreach (var r in glow.GetComponentsInChildren<Renderer>()) r.enabled = !on;
    }

    static bool OnRoof(Part p) => p.id != ItemId.ShipCoil;

    IEnumerator FlashIn(GameObject fix)
    {
        var renderers = fix.GetComponentsInChildren<Renderer>();
        var block = new MaterialPropertyBlock();
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.9f)
        {
            block.SetColor("_Flash", new Color(0.5f, 0.95f, 1f, 1.2f * (1f - t) * (1f - t)));
            foreach (var r in renderers) if (r != null) r.SetPropertyBlock(block);
            yield return null;
        }
        block.SetColor("_Flash", new Color(0f, 0f, 0f, 0f));
        foreach (var r in renderers) if (r != null) r.SetPropertyBlock(block);
    }

    IEnumerator PowerUp()
    {
        yield return new WaitForSeconds(0.9f);
        Sfx.Play(Sfx.Rumble, 0.6f);
        CameraFollow.Shake(0.12f, 1.2f);
        glow = Fx.SpawnModel("ship_glow", holder);
        if (glow != null) StartCoroutine(FlashIn(glow));
        foreach (var e in Exhausts)
        {
            var l = new GameObject("EngineLight").AddComponent<Light>();
            l.transform.SetParent(holder, false);
            l.transform.localPosition = e + new Vector3(0f, 0f, -0.4f);
            l.type = LightType.Point;
            l.color = new Color(0.4f, 0.9f, 1f);
            l.range = 6f;
            l.intensity = 0f;
            l.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
            engineLights.Add(l);
        }
        for (float t = 0f; t < 1.5f; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / 1.5f);
            foreach (var l in engineLights) l.intensity = 2.6f * k + Mathf.Sin(t * 40f) * 0.4f * (1f - k);
            if (Time.time > nextExhaust) EngineBurst(18);
            yield return null;
        }
        Repaired = true;
        Sfx.Play(Sfx.Found, 0.7f);
        Announce?.Invoke("Schiff repariert!  Neuer Auftrag: Öffne die Sternenkarte im Cockpit");
        Changed?.Invoke();
    }

    void EngineBurst(int count)
    {
        nextExhaust = Time.time + 0.12f;
        foreach (var e in Exhausts)
        {
            Vector3 p = holder.TransformPoint(e);
            Fx.Burst(p, new Color(0.35f, 0.93f, 1f, 0.1f), new Color(0.85f, 1f, 1f, 0.2f), count, 1.4f, 0.05f, -0.05f, 0.5f, 0.25f);
        }
    }

    // ------------------------------------------------------------ damage and engine effects

    void Update()
    {
        bool near = player != null && (player.position - holder.position).sqrMagnitude < 35f * 35f;
        if (!near) return;
        float t = Time.time;
        float playerDist = player != null ? Vector3.Distance(player.position, holder.position) : 99f;
        foreach (var p in Parts)
        {
            if (p.installed || (cutaway && OnRoof(p))) continue;
            Vector3 at = SocketWorld(p);
            if (p.smokes && t >= p.nextSmoke)
            {
                p.nextSmoke = t + UnityEngine.Random.Range(0.28f, 0.45f);
                Color dark = p.id == ItemId.ShipCoil ? new Color(0.2f, 0.2f, 0.21f, 1f) : new Color(0.38f, 0.38f, 0.4f, 1f);
                Fx.Burst(at, dark, new Color(0.55f, 0.55f, 0.57f, 1f), p.id == ItemId.ShipCoil ? 3 : 2, 0.35f, 0.15f, -0.09f, 2.2f, 0.12f);
            }
            if (p.sparks && t >= p.nextSpark)
            {
                p.nextSpark = t + UnityEngine.Random.Range(1.2f, 3.2f);
                Fx.Burst(at, new Color(1f, 0.6f, 0.2f, 0.05f), new Color(1f, 0.95f, 0.6f, 0.1f), 9, 2.8f, 0.03f, 1.4f, 0.45f, 0.06f);
                if (playerDist < 12f) Sfx.Play(Sfx.Zap, Mathf.Lerp(0.3f, 0.05f, playerDist / 12f));
            }
        }
        if (Repaired)
        {
            if (t > nextExhaust) EngineBurst(3);
            foreach (var l in engineLights) l.intensity = 2.4f + Mathf.Sin(t * 13f) * 0.25f + Mathf.Sin(t * 29f) * 0.15f;
        }
    }
}
