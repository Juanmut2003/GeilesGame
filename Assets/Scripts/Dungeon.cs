using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// "Die Piratenhöhle": a small dungeon far north of the meadow (its own area at Origin, reached through the timbered
// cave mouth at the end of the north path). Five rooms: the stairs down, the pirate camp, the crystal grotto with its
// lagoon, the rum cellar and, behind an iron gate, Käpt'n Eisenbart's treasure hall. Walking in fades to black, swaps
// the lighting for torches and darkness and wakes the cave up. The captain drops "Sirenengesang", the first mythic
// weapon; his chest opens once he is beaten. The layout mirrors CAVE_ROOMS in BlenderScripts/pirates.py.
public class Dungeon : MonoBehaviour
{
    public static readonly Vector3 Origin = new Vector3(0f, 0f, 400f);
    /// <summary>Everything beyond this z belongs to the cave (ground height, waypoints).</summary>
    public const float ZoneZ = 250f;
    public const int FloorLayer = 27;
    public static readonly Vector3 EntrancePosition = new Vector3(7.3f, 0f, 31.8f);
    public const float EntranceYaw = 195f;
    static readonly Vector3 MapCenterLocal = new Vector3(5.5f, 0f, 34.5f);
    public static Vector3 MapCenter => Origin + MapCenterLocal;

    struct Room
    {
        public string name;
        public Vector2 center, radii;
        public Room(string n, float x, float z, float rx, float rz) { name = n; center = new Vector2(x, z); radii = new Vector2(rx, rz); }
    }

    static readonly Room[] Rooms =
    {
        new Room("Abstieg", 0f, 1.5f, 3f, 2.6f),
        new Room("Piratenlager", 0f, 15f, 8f, 5.5f),
        new Room("Kristallgrotte", 16f, 29f, 6.5f, 6f),
        new Room("Rumkeller", -3f, 45f, 6.5f, 4.8f),
        new Room("Käpt'ns Schatzhalle", -3f, 63f, 8.5f, 8.5f),
    };
    static readonly Vector3 InsideSpawn = new Vector3(0f, 0f, 1.7f);
    static readonly Vector3 GatePos = new Vector3(-3f, 0f, 53f);
    static readonly Vector3 CaptainHome = new Vector3(-3f, 0f, 65.8f);
    const float HallStartZ = 56.8f;

    public static Dungeon Instance { get; private set; }
    public static bool PlayerInside => Instance != null && Instance.inside;
    public static bool Busy => Instance != null && Instance.busy;
    public static float Fade { get; private set; }
    public static event Action<string> RoomEntered;
    public static event Action<bool> InsideChanged;
    /// <summary>The captain's fight is on (gate shut behind the player).</summary>
    public static bool BossFight => Instance != null && Instance.fight;
    public static bool CaptainBeaten { get; private set; }
    public static int CrewLeft
    {
        get
        {
            int n = 0;
            foreach (var p in Pirate.All) if (p.Alive && p.kind != Pirate.Kind.Captain) n++;
            return n;
        }
    }

    public static bool InZone(Vector3 p) => p.z > ZoneZ;

    /// <summary>Height of the cave floor at a world point (the walls count as 6 m high).</summary>
    public static float FloorAt(float x, float z)
    {
        if (Instance == null || !Instance.caveRoot.gameObject.activeInHierarchy) return Origin.y;
        if (Physics.Raycast(new Vector3(x, Origin.y + 12f, z), Vector3.down, out RaycastHit hit, 30f, 1 << FloorLayer, QueryTriggerInteraction.Ignore))
            return hit.point.y;
        return Origin.y;
    }

    Transform caveRoot, player;
    Rigidbody body;
    PlayerController controller;
    PlayerStats stats;
    bool inside, busy, fight, visited;
    int room = -1;
    BossGate gate;
    TreasureChest chest;
    readonly List<(Light light, float baseIntensity, float seed)> flicker = new List<(Light, float, float)>();
    readonly List<(Pirate.Kind kind, int look, Vector3 pos, float yaw)> crewSpots = new List<(Pirate.Kind, int, Vector3, float)>();
    readonly List<Pirate> crew = new List<Pirate>();
    float crewDiedAt = -1f;
    Light sun, lantern;

    // Lighting of the meadow, restored on the way out.
    AmbientMode savedMode;
    Color savedSky, savedEquator, savedGround, savedFog, savedBackground;
    float savedFogStart, savedFogEnd, savedSun, savedShadowDistance;
    bool savedFogOn;
    FogMode savedFogMode;
    int savedPixelLights;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        Fade = 0f;
        RoomEntered = null;
        InsideChanged = null;
        CaptainBeaten = false;
    }

    // ------------------------------------------------------------ building

    /// <summary>Builds the cave (inactive until the player walks in) and the door in the cave mouth on the meadow.</summary>
    public static Dungeon Create(GameObject entranceModel)
    {
        var go = new GameObject("Piratenhöhle");
        var d = go.AddComponent<Dungeon>();
        Instance = d;
        d.caveRoot = new GameObject("Cave").transform;
        d.caveRoot.SetParent(go.transform, false);
        d.caveRoot.position = Origin;
        d.Build();

        var outer = new GameObject("CaveDoor").AddComponent<DungeonDoor>();
        Quaternion yaw = Quaternion.Euler(0f, EntranceYaw, 0f);
        outer.transform.position = EntrancePosition + yaw * new Vector3(0f, 0f, 0.35f);
        outer.dungeon = d;
        outer.inner = false;
        outer.prompt = EntrancePosition + Vector3.up * 2.4f;
        if (entranceModel != null)
        {
            // Two lanterns flank the mouth; a faint red glow comes out of the dark.
            AddLight(entranceModel.transform, new Vector3(0f, 1.0f, 0.7f), new Color(1f, 0.35f, 0.2f), 3.5f, 0.8f, d, true);
            AddLight(entranceModel.transform, new Vector3(1.25f, 2.25f, 0.4f), new Color(1f, 0.7f, 0.35f), 3.5f, 0.9f, d, true);
            AddLight(entranceModel.transform, new Vector3(-1.25f, 2.25f, 0.4f), new Color(1f, 0.7f, 0.35f), 3.5f, 0.9f, d, true);
        }
        d.caveRoot.gameObject.SetActive(false);
        return d;
    }

    void Build()
    {
        // Visual chunks, water and the (invisible) collision floor.
        for (int i = 0; ; i++)
        {
            if (Resources.Load<GameObject>("Environment/dungeon_cave_" + i) == null) break;
            var chunk = Fx.SpawnModel("dungeon_cave_" + i, caveRoot);
            foreach (var r in chunk.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        }
        var water = Fx.SpawnModel("dungeon_water", caveRoot);
        if (water != null) water.AddComponent<WaterBob>();
        var col = Fx.SpawnModel("dungeon_collision", caveRoot);
        if (col != null)
        {
            var mf = col.GetComponentInChildren<MeshFilter>();
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            foreach (var r in col.GetComponentsInChildren<Renderer>()) Destroy(r);
            foreach (var t in col.GetComponentsInChildren<Transform>()) t.gameObject.layer = FloorLayer;
        }
        Physics.SyncTransforms();

        // Landing: the stairs up and the daylight falling down them.
        Prop("cave_exit", 0f, -0.75f, 0f, 1f, Col.None);
        Prop("bones_pile", 1.7f, 2.4f, 40f, 1f, Col.None);
        Torch(-1.9f, 2.2f);
        AddLight(caveRoot, new Vector3(0f, 2.6f, -2.6f), new Color(1f, 0.95f, 0.8f), 5.5f, 1.3f, this, false);
        var door = new GameObject("CaveExit").AddComponent<DungeonDoor>();
        door.transform.SetParent(caveRoot, false);
        door.transform.localPosition = new Vector3(0f, Floor(0f, -0.9f), -0.9f);
        door.dungeon = this;
        door.inner = true;

        // Pirate camp.
        Prop("brazier", 0f, 14.6f, 0f, 1f, Col.Capsule, 0.4f);
        AddLight(caveRoot, new Vector3(0f, Floor(0f, 14.6f) + 1.4f, 14.6f), new Color(1f, 0.55f, 0.22f), 9f, 2.1f, this, true);
        Prop("pirate_tent", -5.2f, 18.2f, 160f, 1f, Col.Box);
        Prop("pirate_table", 4.2f, 17.6f, 10f, 1f, Col.Box);
        Prop("rum_barrel", 5.6f, 11.8f, 90f, 1f, Col.Box);
        Prop("cargo_stack", -6.2f, 12.2f, 25f, 1f, Col.Box);
        Prop("weapon_rack", 7.0f, 15.4f, -90f, 1f, Col.Box);
        Prop("jolly_banner", -1.5f, 20.2f, 180f, 1f, Col.Capsule, 0.12f);
        Prop("bones_pile", -3.4f, 10.6f, 200f, 1f, Col.None);
        Crate(-4.2f, 11.0f, 30f);
        Torch(-7.2f, 15f);
        Torch(6.6f, 19.4f);
        Crew(Pirate.Kind.Grunt, 0, -2.5f, 16.6f, 180f);
        Crew(Pirate.Kind.Grunt, 1, 3.4f, 13.8f, 200f);
        Crew(Pirate.Kind.Grunt, 2, 1.4f, 19.0f, 165f);

        // Crystal grotto with the lagoon.
        Prop("pier", 15.8f, 30.2f, 90f, 1f, Col.None);
        var boat = Prop("boat", 20.2f, 31.4f, 25f, 1f, Col.None);
        if (boat != null)
        {
            boat.transform.position = Origin + new Vector3(20.2f, -0.42f, 31.4f);
            boat.AddComponent<WaterBob>().amount = 0.04f;
        }
        Prop("mine_cart", 11.6f, 26.6f, 25f, 1f, Col.Box);
        Crystals(11.0f, 31.8f, 0);
        Crystals(20.8f, 23.6f, 1);
        Crystals(13.0f, 23.4f, 1);
        Crystals(22.4f, 35.2f, 0);
        AddLight(caveRoot, new Vector3(19.6f, 1.2f, 30.2f), new Color(0.2f, 1f, 0.85f), 8f, 1.4f, this, false);
        Crate(11.6f, 33.6f, 200f);
        Torch(15.2f, 24.2f);
        Crew(Pirate.Kind.Grunt, 0, 13.4f, 30.4f, 140f);
        Crew(Pirate.Kind.Grunt, 2, 16.8f, 25.6f, 200f);
        Crew(Pirate.Kind.Sniper, 1, 19.5f, 25.2f, 230f);

        // Rum cellar.
        for (int i = 0; i < 3; i++) Prop("rum_barrel", -7.6f, 43.2f + i * 1.9f, 0f, 1f, Col.Box);
        Prop("rum_barrel", 1.4f, 42.4f, 90f, 1f, Col.Box);
        Prop("cannon", 1.6f, 47.6f, 210f, 1f, Col.Box);
        Prop("cargo_stack", -6.6f, 48.6f, 75f, 0.9f, Col.Box);
        Prop("anchor", 2.4f, 45.2f, -70f, 1f, Col.None);
        Torch(-2.2f, 41.0f);
        Torch(-8.2f, 46.2f);
        Crate(-5.6f, 41.6f, 120f);
        Crew(Pirate.Kind.Grunt, 1, -5.6f, 45.8f, 170f);
        Crew(Pirate.Kind.Grunt, 0, 0.2f, 44.2f, 190f);
        Crew(Pirate.Kind.Sniper, 2, -3.0f, 48.4f, 180f);

        // The gate to the hall.
        var frame = Prop("boss_gate_frame", GatePos.x, GatePos.z, 0f, 1f, Col.None);
        var bars = Prop("boss_gate_bars", GatePos.x, GatePos.z, 0f, 1f, Col.None);
        gate = new GameObject("BossGate").AddComponent<BossGate>();
        gate.transform.SetParent(caveRoot, false);
        gate.transform.localPosition = new Vector3(GatePos.x, Floor(GatePos.x, GatePos.z), GatePos.z);
        gate.Init(bars != null ? bars.transform : null, frame != null ? frame.transform : null);
        Torch(-5.1f, 51.4f);
        Torch(-0.9f, 51.4f);

        // Treasure hall.
        Prop("throne", -3f, 70.4f, 180f, 1f, Col.Box);
        Prop("treasure_pile", -8.4f, 67.6f, 30f, 1f, Col.None);
        Prop("treasure_pile", 2.4f, 68.2f, -20f, 0.85f, Col.None);
        Prop("treasure_pile", -3f, 71.6f, 0f, 0.7f, Col.None);
        Prop("jolly_banner", -6.4f, 70.6f, 180f, 1f, Col.Capsule, 0.12f);
        Prop("jolly_banner", 0.4f, 70.6f, 180f, 1f, Col.Capsule, 0.12f);
        Prop("cannon", -8.8f, 58.2f, 140f, 1f, Col.Box);
        Prop("cannon", 2.8f, 58.2f, 220f, 1f, Col.Box);
        Prop("anchor", -10.6f, 63.2f, 90f, 1.2f, Col.None);
        Prop("weapon_rack", 4.8f, 63.4f, -90f, 1f, Col.Box);
        foreach (var (x, z) in new[] { (-9.2f, 61.2f), (3.2f, 61.2f), (-8.0f, 66.2f), (2.0f, 66.2f) })
        {
            Prop("brazier", x, z, 0f, 0.85f, Col.Capsule, 0.35f);
            AddLight(caveRoot, new Vector3(x, Floor(x, z) + 1.3f, z), new Color(1f, 0.6f, 0.25f), 7.5f, 1.7f, this, true);
        }
        AddLight(caveRoot, new Vector3(-3f, 2.2f, 69f), new Color(1f, 0.8f, 0.35f), 7f, 1.4f, this, false);   // the gold shines
        var chestModel = Prop("treasure_chest", -3f, 68.4f, 180f, 1f, Col.Box);
        if (chestModel != null)
        {
            var lid = Fx.SpawnModel("treasure_chest_lid", chestModel.transform);
            chest = chestModel.AddComponent<TreasureChest>();
            if (lid != null)
            {
                var hinge = new GameObject("Hinge").transform;
                hinge.SetParent(chestModel.transform, false);
                hinge.localPosition = new Vector3(0f, 0.5f, -0.3f);
                lid.transform.SetParent(hinge, false);
                lid.transform.localPosition = Vector3.zero;
                chest.lid = hinge;
            }
        }
        Crew(Pirate.Kind.Captain, 0, CaptainHome.x, CaptainHome.z, 180f);

        // Stalagmites along the walls, kept out of the doorways.
        var rng = new System.Random(808);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        foreach (var r in Rooms)
            for (int k = 0, placed = 0; k < 60 && placed < (r.radii.x > 5f ? 7 : 2); k++)
            {
                float a = R(0f, Mathf.PI * 2f), q = R(0.78f, 0.93f);
                float x = r.center.x + Mathf.Cos(a) * r.radii.x * q, z = r.center.y + Mathf.Sin(a) * r.radii.y * q;
                if (NearDoorway(x, z) || Floor(x, z) > 0.5f) continue;
                string m = "stalagmite_" + rng.Next(0, 3);
                Prop(m, x, z, R(0f, 360f), R(0.8f, 1.25f), Col.Capsule, 0.22f);
                placed++;
            }

        foreach (var (kind, look, pos, yaw) in crewSpots) crew.Add(Pirate.Spawn(kind, look, Origin + pos, yaw, caveRoot));
        Pirate.Defeated += OnPirateDefeated;
        Pirate.RageStarted += OnRage;
    }

    enum Col { None, Box, Capsule }

    float Floor(float x, float z)
    {
        if (Physics.Raycast(Origin + new Vector3(x, 12f, z), Vector3.down, out RaycastHit hit, 30f, 1 << FloorLayer, QueryTriggerInteraction.Ignore))
            return hit.point.y - Origin.y;
        return 0f;
    }

    GameObject Prop(string name, float x, float z, float yaw, float scale, Col col, float radius = 0.3f)
    {
        var go = Fx.SpawnModel(name, caveRoot);
        if (go == null) return null;
        go.name = name;
        go.transform.localPosition = new Vector3(x, Floor(x, z), z);
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale *= scale;
        if (col == Col.Box)
        {
            var mf = go.GetComponentInChildren<MeshFilter>();
            if (mf != null) mf.gameObject.AddComponent<BoxCollider>();
        }
        else if (col == Col.Capsule)
        {
            var c = go.AddComponent<CapsuleCollider>();
            c.radius = radius;
            c.height = 2f;
            c.center = new Vector3(0f, 1f, 0f);
        }
        return go;
    }

    void Torch(float x, float z)
    {
        Prop("torch_stand", x, z, 0f, 1f, Col.Capsule, 0.12f);
        AddLight(caveRoot, new Vector3(x, Floor(x, z) + 1.85f, z), new Color(1f, 0.58f, 0.24f), 7.5f, 1.55f, this, true);
    }

    void Crystals(float x, float z, int purple)
    {
        var rng = new System.Random((int)(x * 31 + z * 7));
        for (int k = 0; k < 3; k++)
        {
            float ox = (float)rng.NextDouble() * 1.2f - 0.6f, oz = (float)rng.NextDouble() * 1.2f - 0.6f;
            Prop(purple == 1 ? "crystal_purple" : "crystal_cyan", x + ox, z + oz, (float)rng.NextDouble() * 360f, 0.8f + (float)rng.NextDouble() * 0.6f, Col.None);
        }
        AddLight(caveRoot, new Vector3(x, Floor(x, z) + 0.9f, z), purple == 1 ? new Color(0.75f, 0.4f, 1f) : new Color(0.3f, 0.95f, 1f), 5f, 1.3f, this, false);
    }

    void Crate(float x, float z, float yaw)
    {
        var go = Prop("loot_crate", x, z, yaw, 1f, Col.Box);
        if (go == null) return;
        var lid = Fx.SpawnModel("loot_crate_lid", go.transform);
        var crate = go.AddComponent<LootCrate>();
        if (lid != null)
        {
            lid.transform.localPosition = new Vector3(0f, 0.55f, -0.31f);
            crate.lid = lid.transform;
        }
    }

    void Crew(Pirate.Kind kind, int look, float x, float z, float yaw) => crewSpots.Add((kind, look, new Vector3(x, Floor(x, z) + 0.05f, z), yaw));

    static bool NearDoorway(float x, float z)
    {
        Vector2[] doors =
        {
            new Vector2(0f, -1f), new Vector2(0.4f, 3.8f), new Vector2(0f, 9.8f), new Vector2(6f, 17f), new Vector2(15f, 23.5f),
            new Vector2(12.5f, 34f), new Vector2(0f, 41f), new Vector2(-3f, 49f), new Vector2(-3f, 55.5f),
        };
        foreach (var d in doors) if ((new Vector2(x, z) - d).sqrMagnitude < 3.2f * 3.2f) return true;
        return false;
    }

    static Light AddLight(Transform parent, Vector3 local, Color color, float range, float intensity, Dungeon d, bool flickers)
    {
        var l = new GameObject("Light").AddComponent<Light>();
        l.transform.SetParent(parent, false);
        l.transform.localPosition = local;
        l.type = LightType.Point;
        l.color = color;
        l.range = range;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
        l.renderMode = LightRenderMode.ForcePixel;
        l.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        if (flickers) d.flicker.Add((l, intensity, UnityEngine.Random.value * 100f));
        return l;
    }

    // ------------------------------------------------------------ entering and leaving

    void Start()
    {
        var pc = FindObjectOfType<PlayerController>();
        if (pc == null) return;
        player = pc.transform;
        body = pc.GetComponent<Rigidbody>();
        controller = pc;
        stats = pc.GetComponent<PlayerStats>();
        stats.Respawned += OnRespawned;
        foreach (var l in FindObjectsOfType<Light>())
            if (l.type == LightType.Directional) sun = l;
        // A soft lantern glow around the player in the cave, so you never vanish in the dark.
        lantern = new GameObject("CaveLantern").AddComponent<Light>();
        lantern.transform.SetParent(player, false);
        lantern.transform.localPosition = new Vector3(0f, 2.6f, -0.4f);
        lantern.type = LightType.Point;
        lantern.color = new Color(1f, 0.86f, 0.68f);
        lantern.range = 8.5f;
        lantern.intensity = 0.85f;
        lantern.shadows = LightShadows.None;
        lantern.renderMode = LightRenderMode.ForcePixel;
        lantern.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        lantern.enabled = false;
    }

    void OnDestroy()
    {
        Pirate.Defeated -= OnPirateDefeated;
        Pirate.RageStarted -= OnRage;
        if (stats != null) stats.Respawned -= OnRespawned;
    }

    public void UseDoor()
    {
        if (!busy && player != null) StartCoroutine(Pass(!inside));
    }

    IEnumerator Pass(bool enter)
    {
        busy = true;
        controller.InputLocked = true;
        body.velocity = Vector3.zero;
        Sfx.Play(Sfx.Whoosh, 0.4f);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
        {
            Fade = t;
            yield return null;
        }
        Fade = 1f;

        Apply(enter);
        Vector3 p;
        Quaternion face;
        if (enter)
        {
            p = Origin + InsideSpawn;
            p.y = FloorAt(p.x, p.z) + 0.05f;
            face = Quaternion.identity;
        }
        else
        {
            face = Quaternion.Euler(0f, EntranceYaw, 0f);
            p = EntrancePosition + face * new Vector3(0f, 0f, 2.3f);
            p.y = WorldBuilder.GroundHeight(p.x, p.z) + 0.05f;
        }
        body.position = p;
        body.rotation = face;
        player.SetPositionAndRotation(p, face);
        body.velocity = Vector3.zero;
        var cam = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        if (cam != null) cam.Snap();

        yield return new WaitForSeconds(0.15f);
        Sfx.Play(Sfx.Thud, 0.2f);
        for (float t = 1f; t > 0f; t -= Time.deltaTime / 0.45f)
        {
            Fade = t;
            yield return null;
        }
        Fade = 0f;
        controller.InputLocked = false;
        busy = false;
        if (enter && !visited)
        {
            visited = true;
            var hud = GameHUD.Instance;
            if (hud != null) hud.Announce("Die Piratenhöhle – irgendwo hier unten hortet Käpt'n Eisenbart seinen Schatz");
        }
    }

    void Apply(bool on)
    {
        if (inside == on) return;
        inside = on;
        room = -1;
        if (on) RespawnCrewIfCleared();
        caveRoot.gameObject.SetActive(on);
        if (on) Physics.SyncTransforms();
        if (!on) EndFight(false);
        if (on)
        {
            savedMode = RenderSettings.ambientMode;
            savedSky = RenderSettings.ambientSkyColor;
            savedEquator = RenderSettings.ambientEquatorColor;
            savedGround = RenderSettings.ambientGroundColor;
            savedFogOn = RenderSettings.fog;
            savedFog = RenderSettings.fogColor;
            savedFogMode = RenderSettings.fogMode;
            savedFogStart = RenderSettings.fogStartDistance;
            savedFogEnd = RenderSettings.fogEndDistance;
            savedPixelLights = QualitySettings.pixelLightCount;
            savedShadowDistance = QualitySettings.shadowDistance;
            if (sun != null) savedSun = sun.intensity;
            var cam = Camera.main;
            if (cam != null) savedBackground = cam.backgroundColor;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.34f, 0.31f, 0.36f);
            RenderSettings.ambientEquatorColor = new Color(0.24f, 0.21f, 0.22f);
            RenderSettings.ambientGroundColor = new Color(0.11f, 0.1f, 0.1f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.012f, 0.01f, 0.018f);
            RenderSettings.fogStartDistance = 16f;
            RenderSettings.fogEndDistance = 36f;
            QualitySettings.pixelLightCount = 12;
            if (sun != null) sun.intensity = 0.1f;
            if (cam != null) cam.backgroundColor = RenderSettings.fogColor;
            CameraFollow.Zoom = 0.85f;
        }
        else
        {
            RenderSettings.ambientMode = savedMode;
            RenderSettings.ambientSkyColor = savedSky;
            RenderSettings.ambientEquatorColor = savedEquator;
            RenderSettings.ambientGroundColor = savedGround;
            RenderSettings.fog = savedFogOn;
            RenderSettings.fogColor = savedFog;
            RenderSettings.fogMode = savedFogMode;
            RenderSettings.fogStartDistance = savedFogStart;
            RenderSettings.fogEndDistance = savedFogEnd;
            QualitySettings.pixelLightCount = savedPixelLights;
            QualitySettings.shadowDistance = savedShadowDistance;
            if (sun != null) sun.intensity = savedSun;
            var cam = Camera.main;
            if (cam != null) cam.backgroundColor = savedBackground;
            CameraFollow.Zoom = 1f;
        }
        if (lantern != null) lantern.enabled = on;
        InsideChanged?.Invoke(on);
    }

    /// <summary>The crew is back when you return a few minutes after clearing the cave (the captain stays beaten).</summary>
    void RespawnCrewIfCleared()
    {
        if (crewDiedAt < 0f || Time.time - crewDiedAt < 180f) return;
        crewDiedAt = -1f;
        crew.RemoveAll(p => p == null);
        foreach (var (kind, look, pos, yaw) in crewSpots)
        {
            if (kind == Pirate.Kind.Captain) continue;
            crew.Add(Pirate.Spawn(kind, look, Origin + pos, yaw, caveRoot));
        }
    }

    void OnRespawned()
    {
        // Collapsed in the cave: woken up on the meadow.
        if (!inside) return;
        Apply(false);
        var cam = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        if (cam != null) cam.Snap();
    }

    // ------------------------------------------------------------ the boss fight

    void StartFight()
    {
        var cap = Pirate.Captain;
        if (fight || cap == null || !cap.Alive) return;
        fight = true;
        gate.Close();
        cap.Alert(false);
        var hud = GameHUD.Instance;
        if (hud != null) hud.Announce("Käpt'n Eisenbart: „Wer wagt es, meinen Schatz zu stören?!“");
        Sfx.Play(Sfx.Roar, 0.7f);
        CameraFollow.Shake(0.2f, 0.6f);
    }

    void EndFight(bool won)
    {
        if (!fight) return;
        fight = false;
        if (won)
        {
            gate.Open();
            return;
        }
        // Lost or fled: everything back to how it was.
        var cap = Pirate.Captain;
        if (cap != null && cap.Alive) cap.ResetFight();
        foreach (var p in Pirate.All.ToArray())
            if (p.reinforcement) Destroy(p.gameObject);
        gate.Open();
    }

    void OnRage()
    {
        // Two of the crew come running from the back of the hall.
        foreach (var x in new[] { -9.5f, 3.5f })
        {
            var p = Pirate.Spawn(Pirate.Kind.Grunt, UnityEngine.Random.Range(0, 3), Origin + new Vector3(x, Floor(x, 68f) + 0.05f, 68f), 180f, caveRoot);
            p.reinforcement = true;
            p.Alert(true);
            Fx.Burst(p.transform.position + Vector3.up, new Color(0.3f, 0.28f, 0.3f, 1f), new Color(0.55f, 0.5f, 0.5f, 1f), 18, 3f, 0.07f, 0.6f, 0.8f, 0.2f);
        }
    }

    void OnPirateDefeated(Pirate p)
    {
        if (p.kind == Pirate.Kind.Captain)
        {
            CaptainBeaten = true;
            EndFight(true);
            foreach (var o in Pirate.All.ToArray())
                if (o.reinforcement && o.Alive) o.TakeDamage(9999f, o.transform.position + Vector3.up, Vector3.forward);
            if (chest != null) chest.Unlock();
            StartCoroutine(DropSiren(p.transform.position));
            return;
        }
        if (CrewLeft == 0) crewDiedAt = Time.time;
    }

    IEnumerator DropSiren(Vector3 at)
    {
        var hud = GameHUD.Instance;
        if (hud != null) hud.Announce("Käpt'n Eisenbart ist besiegt!  Seine Waffe glüht am Boden …");
        Sfx.Play(Sfx.Fanfare, 0.6f);
        var drop = ItemDrop.Spawn(ItemId.MythicRifle, 1, at + Vector3.up * 1.4f, at + Vector3.back * 1.1f);
        drop.MakeMythic();
        yield return new WaitForSeconds(0.8f);
        ItemDrop.DropLoot(at + Vector3.forward * 1.3f, true);
    }

    // ------------------------------------------------------------ update

    void Update()
    {
        if (!inside || player == null) return;
        if (!busy && !InZone(player.position))
        {
            Apply(false);
            return;
        }
        Vector3 local = player.position - Origin;
        int now = -1;
        for (int i = 0; i < Rooms.Length; i++)
        {
            Vector2 d = new Vector2(local.x, local.z) - Rooms[i].center;
            if (new Vector2(d.x / Rooms[i].radii.x, d.y / Rooms[i].radii.y).sqrMagnitude < 1f) now = i;
        }
        if (now != room && now >= 0)
        {
            room = now;
            RoomEntered?.Invoke(Rooms[now].name);
        }
        if (!fight && !CaptainBeaten && local.z > HallStartZ && !busy && !stats.IsDead) StartFight();

        float t = Time.time;
        foreach (var (l, baseI, s) in flicker)
            if (l != null) l.intensity = baseI * (0.82f + 0.28f * Mathf.PerlinNoise(t * 5f + s, s));
    }
}
