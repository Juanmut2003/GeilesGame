using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Builds the map at runtime: vertex-colored ground with dirt paths and border hills,
// the smuggler camp, and scattered vegetation/rocks. Deterministic via a fixed seed.
public static class WorldBuilder
{
    public const float PlayRadius = 34f;
    const float GroundExtent = 80f;

    // The lake clearing in the south-west: a round valley joined to the meadow by a wide neck.
    public static readonly Vector3 LobeCenter = new Vector3(-44f, 0f, -45f);
    public const float LobeRadius = 16f;
    static readonly Vector2 NeckA = new Vector2(-14f, -15f), NeckB = new Vector2(-38f, -40f);
    const float NeckHalf = 6f;
    public static readonly Vector3 LakeCenter = new Vector3(-45f, 0f, -51.5f);
    static readonly Vector2 LakeRadii = new Vector2(9f, 5.5f);
    public const float WaterLevel = -0.4f;
    const float LakeDepth = 1.7f;
    public static readonly Vector3 HutPosition = new Vector3(-49.5f, 0f, -39.5f);
    public const float HutYaw = 121f;
    public static readonly Vector3 PierRoot = new Vector3(-41.5f, 0f, -45.2f);
    public const float PierLength = 7f, PierHalfWidth = 0.8f, PierDeck = 0.25f;
    /// <summary>Where Fenn stands: the end of his pier.</summary>
    public static Vector3 FennSpot => new Vector3(PierRoot.x, PierDeck, PierRoot.z - PierLength + 0.55f);
    /// <summary>The map shows the meadow and the lake valley around this point.</summary>
    public static readonly Vector3 MapCenter = new Vector3(-13f, 0f, -13f);
    const float Cell = 2.5f;

    enum Col { None, Trunk, Convex, Mesh, Box }

    static readonly Vector3 CampCenter = new Vector3(-8f, 0f, 9f);
    // The ship is 1.6x its model size and stands 4 m further back than before, so the ramp still ends by the camp.
    public static readonly Vector3 ShipPosition = new Vector3(-15.71f, 0, 16.03f);
    public const float ShipYaw = 310f;
    public static readonly Vector3 FirePosition = new Vector3(-5f, 0, 6.5f);
    static readonly Vector3[][] Paths =
    {
        new[] { new Vector3(-3, 0, 5), new Vector3(0, 0, -6), new Vector3(4, 0, -14), new Vector3(2, 0, -24), new Vector3(-3, 0, -34), new Vector3(-5, 0, -60) },
        new[] { new Vector3(-6, 0, 10), new Vector3(-2, 0, 17), new Vector3(5, 0, 25), new Vector3(8, 0, 36), new Vector3(11, 0, 60) },
        new[] { new Vector3(0, 0, -6), new Vector3(10, 0, -4), new Vector3(20, 0, 2), new Vector3(32, 0, 4), new Vector3(60, 0, 7) },
        // down the valley to the lake: pier, and a stub to Fenn's door
        new[] { new Vector3(3, 0, -20), new Vector3(-8, 0, -20), new Vector3(-18, 0, -24), new Vector3(-27, 0, -31), new Vector3(-35, 0, -37.5f), new Vector3(-40.5f, 0, -41.5f), new Vector3(-41.5f, 0, -44.6f) },
        new[] { new Vector3(-40.5f, 0, -41.5f), new Vector3(-46.4f, 0, -41.2f) },
    };

    static System.Random rng;
    static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
    static readonly List<Vector4> occupied = new List<Vector4>();
    static Material staticMat, treeMat, grassMat;
    static Transform staticRoot, windRoot, pickupRoot;

    public static void Build()
    {
        rng = new System.Random(7);
        occupied.Clear();
        CreateMaterials();
        SetupLighting();

        var world = new GameObject("World").transform;
        staticRoot = new GameObject("Static").transform;
        staticRoot.SetParent(world);
        windRoot = new GameObject("Vegetation").transform;
        windRoot.SetParent(world);
        pickupRoot = new GameObject("Pickups").transform;
        pickupRoot.SetParent(world);

        BuildGround(world);
        BuildBoundary(world);
        BuildCamp();
        BuildCaveEntrance();
        BuildLakeside(world);
        ScatterTrees();
        ScatterRocks();
        ScatterCrates();
        ScatterShipParts();
        ScatterGolems(world);
        if (shipObject != null) ShipQuest.Create(shipObject.transform, shipParts);
        ScatterSmallStuff();

        StaticBatchingUtility.Combine(staticRoot.gameObject);
    }

    // ------------------------------------------------------------ shared helpers

    public static float GroundHeight(float x, float z)
    {
        if (z > Dungeon.ZoneZ) return Dungeon.FloorAt(x, z);
        float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 17f, EdgeDistance(x, z)));
        float n = Mathf.PerlinNoise(x * 0.055f + 10f, z * 0.055f + 20f);
        float h = t * (2f + n * 8f);
        float lake = LakeDistance(x, z);
        if (lake < 1f) h -= LakeDepth * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, -3f, lake));
        return h;
    }

    /// <summary>Signed distance (m) to the edge of the walkable land: negative inside, positive in the border hills.</summary>
    public static float EdgeDistance(float x, float z)
    {
        float main = Mathf.Sqrt(x * x + z * z) - PlayRadius;
        float lobe = new Vector2(x - LobeCenter.x, z - LobeCenter.z).magnitude - LobeRadius;
        float neck = SegmentDistance(new Vector2(x, z), NeckA, NeckB) - NeckHalf;
        return SmoothMin(main, SmoothMin(lobe, neck, 5f), 5f);
    }

    public static float EdgeDistance(Vector3 p) => EdgeDistance(p.x, p.z);

    /// <summary>Roughly metres to the lake shore: negative on the water.</summary>
    public static float LakeDistance(float x, float z)
    {
        float dx = (x - LakeCenter.x) / LakeRadii.x, dz = (z - LakeCenter.z) / LakeRadii.y;
        float k = Mathf.Sqrt(dx * dx + dz * dz);
        if (k > 3f) return 99f;
        float wobble = (Mathf.PerlinNoise(x * 0.2f + 5f, z * 0.2f + 8f) - 0.5f) * 0.22f;
        return (k - 1f - wobble) * 6f;
    }

    public static float LakeDistance(Vector3 p) => LakeDistance(p.x, p.z);

    /// <summary>Moves a point that lies outside the walkable land (or in the lake) back onto it.</summary>
    public static Vector3 ClampToLand(Vector3 p)
    {
        for (int i = 0; i < 8; i++)
        {
            float e = EdgeDistance(p.x, p.z);
            if (e <= -0.8f) break;
            const float h = 0.25f;
            var g = new Vector2(EdgeDistance(p.x + h, p.z) - EdgeDistance(p.x - h, p.z), EdgeDistance(p.x, p.z + h) - EdgeDistance(p.x, p.z - h)).normalized;
            p.x -= g.x * (e + 1f);
            p.z -= g.y * (e + 1f);
        }
        for (int i = 0; i < 8; i++)
        {
            float l = LakeDistance(p.x, p.z);
            if (l >= 0.6f) break;
            Vector2 d = new Vector2(p.x - LakeCenter.x, p.z - LakeCenter.z).normalized;
            p.x += d.x * (0.8f - l);
            p.z += d.y * (0.8f - l);
        }
        p.y = GroundHeight(p.x, p.z);
        return p;
    }

    static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return (p - (a + ab * t)).magnitude;
    }

    static float SmoothMin(float a, float b, float k)
    {
        float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
        return Mathf.Lerp(b, a, h) - k * h * (1f - h);
    }

    /// <summary>Inside the walkable land, at least margin metres from its edge.</summary>
    static bool OnLand(Vector3 p, float margin) => EdgeDistance(p.x, p.z) < -margin;
    static bool InMeadow(Vector3 p, float margin) => Flat(p) < PlayRadius - margin;

    static float PathDistance(Vector3 p)
    {
        float best = float.MaxValue;
        foreach (var path in Paths)
            for (int i = 0; i < path.Length - 1; i++)
            {
                Vector3 a = path[i], b = path[i + 1];
                Vector3 ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(new Vector3(p.x - a.x, 0, p.z - a.z), ab) / ab.sqrMagnitude);
                Vector3 c = a + ab * t;
                best = Mathf.Min(best, new Vector2(p.x - c.x, p.z - c.z).magnitude);
            }
        return best;
    }

    static float Rand(float min, float max) => min + (float)rng.NextDouble() * (max - min);
    static bool Chance(float p) => rng.NextDouble() < p;
    static float Flat(Vector3 p) => new Vector2(p.x, p.z).magnitude;

    static bool Free(Vector3 p, float radius)
    {
        foreach (var o in occupied)
            if ((new Vector2(p.x - o.x, p.z - o.z)).sqrMagnitude < (radius + o.w) * (radius + o.w))
                return false;
        return true;
    }

    static bool Reserved(Vector3 p, float pathClearance)
    {
        if (Flat(p) < 4f) return true;
        if ((p - CampCenter).magnitude < 9f) return true;
        if (LakeDistance(p) < 2.2f) return true;
        if (new Vector2(p.x - HutPosition.x, p.z - HutPosition.z).magnitude < 7.5f) return true;
        return PathDistance(p) < pathClearance;
    }

    static void Occupy(Vector3 p, float radius) => occupied.Add(new Vector4(p.x, 0, p.z, radius));

    static GameObject Spawn(string name, Vector3 pos, float yaw, float scale, Material mat, Col collider, Transform parent = null)
    {
        if (!prefabs.TryGetValue(name, out var prefab))
        {
            prefab = Resources.Load<GameObject>("Environment/" + name);
            prefabs[name] = prefab;
            if (prefab == null) Debug.LogError("Fehlendes Map-Objekt: " + name);
        }
        if (prefab == null) return null;

        pos.y = GroundHeight(pos.x, pos.z) + pos.y;
        var go = Object.Instantiate(prefab, pos, Quaternion.Euler(0, yaw, 0), parent != null ? parent : (mat == staticMat ? staticRoot : windRoot));
        go.name = name;
        go.transform.localScale *= scale;
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = mat == grassMat ? ShadowCastingMode.Off : ShadowCastingMode.On;
        }

        var meshObj = go.GetComponentInChildren<MeshFilter>().gameObject;
        switch (collider)
        {
            case Col.Trunk:
                var cap = meshObj.AddComponent<CapsuleCollider>();
                cap.radius = 0.3f;
                cap.height = 3f;
                cap.center = new Vector3(0, 1.5f, 0);
                break;
            case Col.Convex:
                meshObj.AddComponent<MeshCollider>().convex = true;
                break;
            case Col.Mesh:
                meshObj.AddComponent<MeshCollider>();
                break;
            case Col.Box:
                meshObj.AddComponent<BoxCollider>();
                break;
        }
        return go;
    }

    // ------------------------------------------------------------ look

    static void CreateMaterials()
    {
        var shader = Shader.Find("Custom/LowPolyVertexColor");
        staticMat = new Material(shader) { enableInstancing = true, name = "Static" };
        treeMat = new Material(shader) { enableInstancing = true, name = "Trees" };
        treeMat.SetFloat("_Wind", 0.006f);
        treeMat.SetFloat("_WindSpeed", 1.2f);
        grassMat = new Material(shader) { enableInstancing = true, name = "Grass" };
        grassMat.SetFloat("_Wind", 0.35f);
        grassMat.SetFloat("_WindSpeed", 2.2f);
    }

    static void SetupLighting()
    {
        var fog = new Color(0.74f, 0.85f, 0.95f);
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.46f, 0.53f, 0.64f);
        RenderSettings.ambientEquatorColor = new Color(0.38f, 0.42f, 0.38f);
        RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.16f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = fog;
        RenderSettings.fogStartDistance = 30f;
        RenderSettings.fogEndDistance = 80f;
        DynamicGI.UpdateEnvironment();

        QualitySettings.shadowDistance = 45f;

        Light sun = null;
        foreach (var l in Object.FindObjectsOfType<Light>())
            if (l.type == LightType.Directional) sun = l;
        if (sun == null)
            sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.94f, 0.84f);
        sun.intensity = 0.95f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.75f;
        sun.transform.rotation = Quaternion.Euler(48f, -38f, 0f);
        sun.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));

        var cam = Camera.main;
        if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = fog;
            cam.farClipPlane = 140f;
        }
    }

    // ------------------------------------------------------------ ground

    static System.Random colorRng;

    static void BuildGround(Transform parent)
    {
        colorRng = new System.Random(5);
        int n = Mathf.CeilToInt(GroundExtent * 2 / Cell);
        var grid = new Vector3[n + 1, n + 1];
        var jitterRng = new System.Random(11);
        for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n; j++)
            {
                float x = -GroundExtent + i * Cell;
                float z = -GroundExtent + j * Cell;
                bool edge = i == 0 || j == 0 || i == n || j == n;
                if (!edge)
                {
                    x += ((float)jitterRng.NextDouble() - 0.5f) * Cell * 0.6f;
                    z += ((float)jitterRng.NextDouble() - 0.5f) * Cell * 0.6f;
                }
                grid[i, j] = new Vector3(x, GroundHeight(x, z), z);
            }

        var verts = new List<Vector3>();
        var colors = new List<Color>();
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                Vector3 a = grid[i, j], b = grid[i, j + 1], c = grid[i + 1, j + 1], d = grid[i + 1, j];
                if ((i + j) % 2 == 0) { AddTri(verts, colors, a, b, c); AddTri(verts, colors, a, c, d); }
                else { AddTri(verts, colors, a, b, d); AddTri(verts, colors, b, c, d); }
            }

        var mesh = new Mesh { name = "Ground", indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(verts);
        mesh.SetColors(colors);
        var tris = new int[verts.Count];
        for (int k = 0; k < tris.Length; k++) tris[k] = k;
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var go = new GameObject("Ground");
        go.transform.SetParent(parent);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = staticMat;
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    static void AddTri(List<Vector3> verts, List<Color> colors, Vector3 a, Vector3 b, Vector3 c)
    {
        verts.Add(a); verts.Add(b); verts.Add(c);
        Vector3 center = (a + b + c) / 3f;
        Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
        Color col = GroundColor(center, normal);
        colors.Add(col); colors.Add(col); colors.Add(col);
    }

    static Color GroundColor(Vector3 p, Vector3 normal)
    {
        var grassDark = new Color(0.3f, 0.52f, 0.2f);
        var grass = new Color(0.38f, 0.6f, 0.23f);
        var grassLight = new Color(0.48f, 0.66f, 0.27f);
        var dirt = new Color(0.6f, 0.47f, 0.32f);
        var dirtDark = new Color(0.5f, 0.38f, 0.26f);
        var rockCol = new Color(0.52f, 0.5f, 0.48f);

        float n1 = Mathf.PerlinNoise(p.x * 0.07f + 3f, p.z * 0.07f + 7f);
        float n2 = Mathf.PerlinNoise(p.x * 0.22f + 40f, p.z * 0.22f + 90f);
        Color col = Color.Lerp(grassDark, grass, Mathf.SmoothStep(0.2f, 0.7f, n1));
        col = Color.Lerp(col, grassLight, Mathf.SmoothStep(0.62f, 0.8f, n2) * 0.8f);

        float pathW = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.1f, 2.3f, PathDistance(p)));
        float campW = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3.5f, 7f, (p - new Vector3(-5f, p.y, 6.5f)).magnitude))) * 0.85f;
        float dirtW = Mathf.Max(pathW, campW) * (p.y < 0.3f ? 1f : 0f);
        col = Color.Lerp(col, Color.Lerp(dirtDark, dirt, n2), dirtW);

        if (p.y > 0.4f)
        {
            col = Color.Lerp(col, new Color(0.46f, 0.6f, 0.26f), 0.35f);
            col = Color.Lerp(col, rockCol, Mathf.SmoothStep(0.85f, 0.65f, normal.y));
        }

        float lakeD = LakeDistance(p);
        if (lakeD < 1.6f)
        {
            var sand = new Color(0.74f, 0.66f, 0.47f);
            var mud = new Color(0.33f, 0.36f, 0.27f);
            col = lakeD < -0.6f ? mud : Color.Lerp(sand, col, Mathf.InverseLerp(0.6f, 1.6f, lakeD));
        }
        float yard = new Vector2(p.x - HutPosition.x, p.z - HutPosition.z).magnitude;
        if (yard < 6f && p.y < 0.3f) col = Color.Lerp(col, Color.Lerp(dirtDark, dirt, n2), (1f - Mathf.InverseLerp(3.5f, 6f, yard)) * 0.7f);

        float k = 1f + Mathf.Lerp(-0.03f, 0.03f, (float)colorRng.NextDouble());
        return new Color(col.r * k, col.g * k, col.b * k, 1f);
    }

    static void BuildBoundary(Transform parent)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        // Edge of the land, 1.5 m into the hills.
        Contour((x, z) => EdgeDistance(x, z) - 1.5f, -GroundExtent + 1f, GroundExtent - 1f, 1f, -4f, 10f, null, verts, tris);
        // Lake shore (a little into the water), open where the pier starts.
        Vector2 lakeMin = new Vector2(LakeCenter.x - LakeRadii.x - 3f, LakeCenter.z - LakeRadii.y - 3f);
        Contour((x, z) => LakeDistance(x, z) + 0.35f, Mathf.Min(lakeMin.x, lakeMin.y), 0f, 0.5f, -4f, 4f,
                m => Mathf.Abs(m.x - PierRoot.x) < PierHalfWidth + 0.05f && m.z < PierRoot.z + 0.5f, verts, tris,
                new Rect(lakeMin.x, lakeMin.y, (LakeRadii.x + 3f) * 2f, (LakeRadii.y + 3f) * 2f));
        // The pier's sides and end.
        float z0 = PierRoot.z - 0.9f, z1 = PierRoot.z - PierLength - 0.05f;
        foreach (float sx in new[] { -1f, 1f })
            Quad(new Vector3(PierRoot.x + sx * PierHalfWidth, 0f, z0), new Vector3(PierRoot.x + sx * PierHalfWidth, 0f, z1), -3f, 3f, verts, tris);
        Quad(new Vector3(PierRoot.x - PierHalfWidth, 0f, z1), new Vector3(PierRoot.x + PierHalfWidth, 0f, z1), -3f, 3f, verts, tris);

        var mesh = new Mesh { name = "Boundary", indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        var go = new GameObject("Boundary");
        go.transform.SetParent(parent);
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    /// <summary>Marching squares: an invisible wall along the zero line of f.</summary>
    static void Contour(System.Func<float, float, float> f, float min, float max, float step, float y0, float y1,
                        System.Func<Vector3, bool> skip, List<Vector3> verts, List<int> tris, Rect? area = null)
    {
        Rect r = area ?? new Rect(min, min, max - min, max - min);
        int nx = Mathf.CeilToInt(r.width / step), nz = Mathf.CeilToInt(r.height / step);
        var v = new float[nx + 1, nz + 1];
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
                v[i, j] = f(r.xMin + i * step, r.yMin + j * step);
        var pts = new List<Vector3>(4);
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                pts.Clear();
                float x0 = r.xMin + i * step, zz0 = r.yMin + j * step;
                void Edge(float a, float b, Vector3 pa, Vector3 pb)
                {
                    if ((a < 0f) == (b < 0f)) return;
                    pts.Add(Vector3.Lerp(pa, pb, a / (a - b)));
                }
                Vector3 c00 = new Vector3(x0, 0, zz0), c10 = new Vector3(x0 + step, 0, zz0), c11 = new Vector3(x0 + step, 0, zz0 + step), c01 = new Vector3(x0, 0, zz0 + step);
                Edge(v[i, j], v[i + 1, j], c00, c10);
                Edge(v[i + 1, j], v[i + 1, j + 1], c10, c11);
                Edge(v[i + 1, j + 1], v[i, j + 1], c11, c01);
                Edge(v[i, j + 1], v[i, j], c01, c00);
                for (int k = 0; k + 1 < pts.Count; k += 2)
                {
                    if (skip != null && skip((pts[k] + pts[k + 1]) * 0.5f)) continue;
                    Quad(pts[k], pts[k + 1], y0, y1, verts, tris);
                }
            }
    }

    static void Quad(Vector3 a, Vector3 b, float y0, float y1, List<Vector3> verts, List<int> tris)
    {
        int s = verts.Count;
        verts.Add(new Vector3(a.x, y0, a.z)); verts.Add(new Vector3(a.x, y1, a.z));
        verts.Add(new Vector3(b.x, y1, b.z)); verts.Add(new Vector3(b.x, y0, b.z));
        tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3, s, s + 2, s + 1, s, s + 3, s + 2 });
    }

    // ------------------------------------------------------------ camp

    static void BuildCamp()
    {
        // Not statically batched: the roof and the interior are switched on and off.
        var shipRoot = new GameObject("Ship").transform;
        shipRoot.SetParent(staticRoot.parent);
        float s = ShipInterior.Scale;
        Occupy(ShipPosition, 10.5f);
        Quaternion shipYaw = Quaternion.Euler(0f, ShipYaw, 0f);
        Occupy(ShipPosition + shipYaw * new Vector3(0f, 0f, -10.8f), 2.6f);
        shipObject = Spawn("smuggler_ship", ShipPosition, ShipYaw, s, staticMat, Col.Mesh, shipRoot);
        var roof = Spawn("ship_roof", ShipPosition, ShipYaw, s, staticMat, Col.Mesh, shipRoot);   // solid even when hidden
        var inside = Spawn("ship_interior", ShipPosition, ShipYaw, 1f, staticMat, Col.Mesh, shipRoot);
        if (shipObject != null) ShipInterior.Create(shipObject.transform, roof, inside);
        Place("cargo_stack", new Vector3(-12.8f, 0, 5.6f), 20f, 1f, staticMat, Col.Convex, 1.5f);
        Place("barrel_0", new Vector3(-11.8f, 0, 5.2f), 0f, 1f, staticMat, Col.Convex, 0.5f);
        Place("barrel_0", new Vector3(-5.6f, 0, 13.2f), 40f, 1f, staticMat, Col.Convex, 0.5f);
        Place("cargo_stack", new Vector3(-4.5f, 0, 13.8f), 160f, 0.85f, staticMat, Col.Convex, 1.4f);

        var fire = FirePosition;
        Place("campfire", fire, 0f, 1f, staticMat, Col.None, 1f);
        var flame = Spawn("campfire_flame", fire + Vector3.up * 0.05f, 0f, 1f, staticMat, Col.None, null);
        flame.transform.SetParent(null);
        var lightGo = new GameObject("FireLight");
        lightGo.transform.position = fire + Vector3.up * 0.9f;
        var fireLight = lightGo.AddComponent<Light>();
        fireLight.type = LightType.Point;
        fireLight.color = new Color(1f, 0.6f, 0.25f);
        fireLight.range = 7f;
        var flicker = flame.AddComponent<CampfireFlicker>();
        flicker.fireLight = fireLight;
        var burn = new GameObject("FireHazard");
        burn.transform.position = fire + Vector3.up * 0.4f;
        var burnZone = burn.AddComponent<SphereCollider>();
        burnZone.isTrigger = true;
        burnZone.radius = 0.55f;
        burn.AddComponent<Hazard>();

        Place("log_0", fire + new Vector3(0.2f, 0, 2.1f), 8f, 0.85f, staticMat, Col.Convex, 1f);
        Place("log_0", fire + new Vector3(-2.1f, 0, -0.6f), 75f, 0.85f, staticMat, Col.Convex, 1f);
        Place("stump_0", fire + new Vector3(1.9f, 0, -1.2f), 30f, 1f, staticMat, Col.Convex, 0.5f);

        Place("lantern_post", new Vector3(-1.8f, 0, 9.5f), 200f, 1f, staticMat, Col.Box, 0.4f);
        Place("lantern_post", new Vector3(-9f, 0, 3.2f), 140f, 1f, staticMat, Col.Box, 0.4f);
        Place("signpost", new Vector3(2.2f, 0, -4.2f), 35f, 1f, staticMat, Col.Box, 0.4f);

        // Loot crates: one right in view of the spawn point, two in the camp.
        SpawnCrate(new Vector3(-2.6f, 0, 3.4f), 150f);
        SpawnCrate(new Vector3(-9.6f, 0, 6.2f), 75f);
        SpawnCrate(new Vector3(-2.6f, 0, 12.4f), 200f);

        // Fence line along the east path
        var path = Paths[2];
        for (float t = 0.5f; t < 2.6f; t += 0.19f)
        {
            int seg = Mathf.FloorToInt(t);
            Vector3 a = path[seg], b = path[seg + 1];
            Vector3 dir = (b - a).normalized;
            Vector3 p = Vector3.Lerp(a, b, t - seg) - Vector3.Cross(Vector3.up, dir) * 2.4f;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg - 90f;
            if ((int)(t * 10) % 7 != 0 && PathDistance(p) > 2f)
                Place(Chance(0.5f) ? "fence_0" : "fence_1", p, yaw + Rand(-3, 3), 1f, staticMat, Col.Box, 1f);
        }
    }

    static GameObject Place(string name, Vector3 pos, float yaw, float scale, Material mat, Col col, float radius)
    {
        Occupy(pos, radius);
        return Spawn(name, pos, yaw, scale, mat, col);
    }

    // The timbered mouth of the pirate cave at the end of the north path (the cave itself is Dungeon.cs).
    static void BuildCaveEntrance()
    {
        Quaternion yaw = Quaternion.Euler(0f, Dungeon.EntranceYaw, 0f);
        Occupy(Dungeon.EntrancePosition, 4.5f);
        Occupy(Dungeon.EntrancePosition + yaw * new Vector3(0f, 0f, -3f), 5.5f);
        var go = Spawn("cave_entrance", Dungeon.EntrancePosition, Dungeon.EntranceYaw, 1f, staticMat, Col.Mesh);
        Dungeon.Create(go);
    }

    // ------------------------------------------------------------ the lake clearing

    static Vector3 HutLocal(float x, float z) => HutPosition + Quaternion.Euler(0f, HutYaw, 0f) * new Vector3(x, 0f, z);

    static void BuildLakeside(Transform world)
    {
        var root = new GameObject("Lakeside").transform;
        root.SetParent(world);
        int mask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));

        // Fenn's cabin: solid walls, chimney, porch posts, bench and barrel; warm lights in the window and the lantern.
        Occupy(HutPosition, 4.4f);
        var hut = Spawn("lake_hut", HutPosition, HutYaw, 1f, staticMat, Col.None);
        if (hut != null)
        {
            Box(hut.transform, new Vector3(0f, 1.4f, 0f), new Vector3(4.7f, 2.8f, 3.9f));
            Box(hut.transform, new Vector3(2.55f, 2.2f, -0.8f), new Vector3(0.7f, 4.4f, 0.72f));
            foreach (float x in new[] { -0.95f, 0.95f }) Box(hut.transform, new Vector3(x, 1f, 2.9f), new Vector3(0.18f, 2f, 0.18f));
            Box(hut.transform, new Vector3(1.35f, 0.25f, 2.15f), new Vector3(1.05f, 0.5f, 0.4f));
            Box(hut.transform, new Vector3(-1.75f, 0.35f, 2.2f), new Vector3(0.46f, 0.7f, 0.46f));
            var smoke = new GameObject("ChimneySmoke").AddComponent<ChimneySmoke>();
            smoke.transform.position = hut.transform.TransformPoint(new Vector3(2.55f, 4.6f, -0.8f));
            foreach (var (pos, range, intensity) in new[] { (new Vector3(-1.35f, 1.25f, 2.35f), 4.5f, 0.9f), (new Vector3(-0.6f, 1.6f, 2.95f), 4f, 1.1f) })
            {
                var l = new GameObject("HutLight").AddComponent<Light>();
                l.transform.SetParent(root, false);
                l.transform.position = hut.transform.TransformPoint(pos);
                l.type = LightType.Point;
                l.color = new Color(1f, 0.72f, 0.4f);
                l.range = range;
                l.intensity = intensity;
                l.shadows = LightShadows.None;
                l.cullingMask = mask;
            }
        }
        Place("woodpile", HutLocal(3.4f, 1.3f), HutYaw + 90f, 1f, staticMat, Col.Box, 1.4f);
        Place("barrel_0", HutLocal(-2.7f, 1.7f), 20f, 1f, staticMat, Col.Convex, 0.5f);
        Place("barrel_0", HutLocal(-3.2f, 1.1f), 70f, 0.9f, staticMat, Col.Convex, 0.5f);
        Place("veggie_patch", HutLocal(0.3f, -4.4f), HutYaw, 1f, staticMat, Col.None, 1.6f);
        Place("drying_rack", new Vector3(-47.8f, 0f, -44.6f), 28f, 1f, staticMat, Col.Box, 1.1f);
        Place("lantern_post", new Vector3(-29.5f, 0f, -34.2f), 230f, 1f, staticMat, Col.Box, 0.4f);
        Place("lantern_post", new Vector3(-39.2f, 0f, -44f), 200f, 1f, staticMat, Col.Box, 0.4f);
        Place("signpost", new Vector3(-0.6f, 0f, -22.2f), 250f, 1f, staticMat, Col.Box, 0.4f);
        Place("stump_0", new Vector3(-37.6f, 0f, -45.8f), 10f, 1f, staticMat, Col.Convex, 0.5f);

        // The pier, out over the water; the rowboat tied up beside it.
        for (float d = 0f; d <= PierLength; d += 1.5f) Occupy(PierRoot + Vector3.back * d, 1.2f);
        Spawn("lake_pier", PierRoot, 180f, 1f, staticMat, Col.Mesh);
        var boat = Spawn("boat", new Vector3(-39.1f, 0f, -49.6f), 172f, 0.75f, staticMat, Col.None, root);
        if (boat != null)
        {
            boat.transform.position = new Vector3(-39.1f, WaterLevel - 0.12f, -49.6f);
            boat.AddComponent<WaterBob>().amount = 0.035f;
        }

        BuildLakeWater(root);

        // Reeds around the shore (not at the pier or the boat), lily pads on the water.
        var lrng = new System.Random(919);
        float LR(float a, float b) => a + (float)lrng.NextDouble() * (b - a);
        for (float a = 0f; a < Mathf.PI * 2f; a += 0.2f)
        {
            float k = LR(0.98f, 1.1f);
            var p = new Vector3(LakeCenter.x + Mathf.Cos(a) * LakeRadii.x * k, 0f, LakeCenter.z + Mathf.Sin(a) * LakeRadii.y * k);
            if (Mathf.Abs(p.x - PierRoot.x) < 2.6f && p.z > LakeCenter.z) continue;
            if ((p - new Vector3(-39.1f, 0f, -49.6f)).magnitude < 3f) continue;
            if (lrng.NextDouble() < 0.4) continue;
            Spawn(lrng.NextDouble() < 0.6 ? "reeds_0" : "reeds_1", p, LR(0f, 360f), LR(0.8f, 1.25f), grassMat, Col.None);
        }
        for (int i = 0, placed = 0; i < 60 && placed < 6; i++)
        {
            var p = new Vector3(LakeCenter.x + LR(-7f, 7f), 0f, LakeCenter.z + LR(-4f, 4f));
            float l = LakeDistance(p);
            if (l > -1.2f || l < -4f || Mathf.Abs(p.x - PierRoot.x) < 2f) continue;
            var pads = Spawn("lily_pads", p, LR(0f, 360f), LR(0.8f, 1.2f), staticMat, Col.None, root);
            if (pads != null) pads.transform.position = new Vector3(p.x, WaterLevel + 0.035f, p.z);
            placed++;
        }

        Fenn.Create(FennSpot, 180f, new Vector3(PierRoot.x + 0.25f, WaterLevel, PierRoot.z - PierLength - 3.6f), root);
    }

    static void Box(Transform parent, Vector3 center, Vector3 size)
    {
        var b = parent.gameObject.AddComponent<BoxCollider>();
        b.center = center;
        b.size = size;
    }

    /// <summary>The lake surface: a flat low-poly sheet, deeper blue towards the middle, bobbing a little.</summary>
    static void BuildLakeWater(Transform parent)
    {
        const float step = 1.1f;
        float x0 = LakeCenter.x - LakeRadii.x - 2f, z0 = LakeCenter.z - LakeRadii.y - 2f;
        int nx = Mathf.CeilToInt((LakeRadii.x + 2f) * 2f / step), nz = Mathf.CeilToInt((LakeRadii.y + 2f) * 2f / step);
        var wrng = new System.Random(31);
        var grid = new Vector3[nx + 1, nz + 1];
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
                grid[i, j] = new Vector3(x0 + i * step + ((float)wrng.NextDouble() - 0.5f) * 0.4f, 0f, z0 + j * step + ((float)wrng.NextDouble() - 0.5f) * 0.4f);
        var verts = new List<Vector3>();
        var colors = new List<Color>();
        var deep = new Color(0.12f, 0.33f, 0.47f, 0.88f);
        var shallow = new Color(0.32f, 0.62f, 0.66f, 0.88f);
        void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 m = (a + b + c) / 3f;
            float l = LakeDistance(m);
            if (l > 1.2f) return;
            Color col = Color.Lerp(deep, shallow, Mathf.InverseLerp(-3.5f, 0.3f, l));
            if (wrng.NextDouble() < 0.12) col = Color.Lerp(col, new Color(0.75f, 0.9f, 0.95f, 0.8f), 0.35f);
            float k = 1f + ((float)wrng.NextDouble() - 0.5f) * 0.06f;
            col = new Color(col.r * k, col.g * k, col.b * k, col.a);
            verts.Add(a); verts.Add(b); verts.Add(c);
            colors.Add(col); colors.Add(col); colors.Add(col);
        }
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                Vector3 a = grid[i, j], b = grid[i, j + 1], c = grid[i + 1, j + 1], d = grid[i + 1, j];
                Tri(a, b, c);
                Tri(a, c, d);
            }
        var mesh = new Mesh { name = "LakeWater" };
        mesh.SetVertices(verts);
        mesh.SetColors(colors);
        var idx = new int[verts.Count];
        for (int k = 0; k < idx.Length; k++) idx[k] = k;
        mesh.SetTriangles(idx, 0);
        mesh.RecalculateNormals();
        var go = new GameObject("LakeWater");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(0f, WaterLevel, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Fx.PropMaterial;
        r.shadowCastingMode = ShadowCastingMode.Off;
        go.AddComponent<WaterBob>().amount = 0.012f;
    }

    static void SpawnCrate(Vector3 p, float yaw)
    {
        Occupy(p, 1.1f);
        var go = Spawn("loot_crate", p, yaw, 1f, staticMat, Col.Box, pickupRoot);
        if (go == null) return;
        var lid = Spawn("loot_crate_lid", p, yaw, 1f, staticMat, Col.None, pickupRoot);
        var crate = go.AddComponent<LootCrate>();
        if (lid != null)
        {
            lid.transform.SetParent(go.transform, true);
            lid.transform.localPosition = new Vector3(0f, 0.55f, -0.31f);
            lid.transform.localRotation = Quaternion.identity;
            crate.lid = lid.transform;
        }
    }

    static void ScatterCrates()
    {
        // Separate random stream so adding crates doesn't reshuffle the rest of the map.
        crateSpots.Clear();
        var crng = new System.Random(4242);
        float R(float a, float b) => a + (float)crng.NextDouble() * (b - a);
        for (int i = 0, placed = 0; i < 400 && placed < 7; i++)
        {
            var p = new Vector3(R(-PlayRadius, PlayRadius), 0, R(-PlayRadius, PlayRadius));
            float d = PathDistance(p);
            if (Flat(p) < 9f || Flat(p) > PlayRadius - 3f || d < 2.2f || d > 7f || !Free(p, 1.6f)) continue;
            if ((p - CampCenter).magnitude < 9f) continue;
            bool farFromOthers = true;
            foreach (var c in crateSpots) if ((c - p).sqrMagnitude < 100f) farFromOthers = false;
            if (!farFromOthers) continue;
            crateSpots.Add(p);
            placed++;
            SpawnCrate(p, R(0, 360));
        }
    }

    static readonly List<Vector3> crateSpots = new List<Vector3>();

    // Stone creatures: most sleep under rubble mounds and climb out when the player comes close,
    // a few already roam the meadow.
    static void ScatterGolems(Transform world)
    {
        var root = new GameObject("Enemies").transform;
        root.SetParent(world);
        var grng = new System.Random(1313);
        float R(float a, float b) => a + (float)grng.NextDouble() * (b - a);
        var spots = new List<Vector3>();
        // Every ship part is guarded by a sleeping stone creature close by.
        foreach (var part in shipParts)
        {
            Vector3 at = part.pickup.transform.position;
            for (int k = 0; k < 30; k++)
            {
                float a = R(0f, Mathf.PI * 2f), r = R(2.8f, 3.8f);
                var g = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                if (!Free(g, 1.0f) || Flat(g) > PlayRadius - 2f) continue;
                Occupy(g, 1.0f);
                spots.Add(g);
                g.y = GroundHeight(g.x, g.z) + 0.02f;
                StoneGolem.Spawn(g, R(0, 360), false, false, root);
                break;
            }
        }
        int dormant = 0, awake = 0;
        for (int i = 0; i < 2000 && (dormant < 14 || awake < 6); i++)
        {
            var p = new Vector3(R(-PlayRadius, PlayRadius), 0, R(-PlayRadius, PlayRadius));
            bool wantAwake = awake < 6 && (dormant >= 14 || grng.NextDouble() < 0.3);
            float minR = wantAwake ? 16f : 11f;
            if (Flat(p) < minR || Flat(p) > PlayRadius - 3f || PathDistance(p) < 1.6f || !Free(p, 1.4f)) continue;
            if ((p - CampCenter).magnitude < 10f) continue;
            bool crowded = false;
            foreach (var s in spots) if ((s - p).sqrMagnitude < 36f) crowded = true;
            if (crowded) continue;
            spots.Add(p);
            if (!wantAwake) Occupy(p, 1.0f);
            p.y = GroundHeight(p.x, p.z) + 0.02f;
            bool big = wantAwake ? awake == 2 : dormant == 5;
            StoneGolem.Spawn(p, R(0, 360), wantAwake, big, root);
            if (wantAwake) awake++; else dormant++;
        }
    }

    static GameObject shipObject;
    static readonly List<(ItemId id, Pickupable pickup)> shipParts = new List<(ItemId, Pickupable)>();

    // The four spare parts of the ship quest, far apart in different corners of the meadow.
    static void ScatterShipParts()
    {
        shipParts.Clear();
        var prng = new System.Random(777);
        float R(float a, float b) => a + (float)prng.NextDouble() * (b - a);
        (ItemId id, string model, float angle)[] defs =
        {
            (ItemId.ShipCore, "part_core", 25f), (ItemId.ShipCoil, "part_coil", 80f),
            (ItemId.ShipNav, "part_nav", 205f), (ItemId.ShipPlate, "part_plate", 300f),
        };
        foreach (var d in defs)
        {
            for (int i = 0; i < 300; i++)
            {
                float a = (d.angle + R(-18f, 18f)) * Mathf.Deg2Rad, r = R(19f, 28f);
                var p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                if (!Free(p, 1.3f) || (p - CampCenter).magnitude < 14f || (p - ShipPosition).magnitude < 14f) continue;
                Occupy(p, 0.9f);
                var go = Spawn(d.model, p, R(0, 360), 1f, staticMat, Col.None, pickupRoot);
                if (go == null) break;
                go.name = "ShipPart " + d.model;
                var pick = go.AddComponent<Pickupable>();
                pick.item = d.id;
                pick.amount = 1;
                pick.permanent = true;
                go.AddComponent<QuestPartBeacon>().color = Items.Get(d.id).accent;
                shipParts.Add((d.id, pick));
                break;
            }
        }
    }

    static void SpawnMushroom(Vector3 p, bool glow)
    {
        Occupy(p, 0.35f);
        var go = Spawn(glow ? "mushroom_glow" : "mushroom_red", p, Rand(0, 360), Rand(0.95f, 1.25f), staticMat, Col.None, pickupRoot);
        if (go == null) return;
        var pick = go.AddComponent<Pickupable>();
        pick.item = glow ? ItemId.GlowMushroom : ItemId.RedMushroom;
        pick.amount = 3;
    }

    // ------------------------------------------------------------ scatter

    static readonly List<Vector3> treePositions = new List<Vector3>();

    static void ScatterTrees()
    {
        treePositions.Clear();
        const float step = 3.4f;
        for (float gx = -GroundExtent + 2; gx < GroundExtent - 2; gx += step)
            for (float gz = -GroundExtent + 2; gz < GroundExtent - 2; gz += step)
            {
                var p = new Vector3(gx + Rand(-1.3f, 1.3f), 0, gz + Rand(-1.3f, 1.3f));
                float r = Flat(p);
                float e = EdgeDistance(p.x, p.z);
                if (e > 29f || Reserved(p, 3f)) continue;
                float forest = Mathf.PerlinNoise(p.x * 0.05f + 3f, p.z * 0.05f + 9f);
                bool land = e < 0f;
                float prob = land
                    ? (r < PlayRadius
                        ? Mathf.Lerp(0.05f, 0.45f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 32f, r)))
                        : Mathf.Lerp(0.04f, 0.5f, Mathf.InverseLerp(-7f, -1f, e))) * (0.4f + forest * 1.2f)
                    : 0.8f;
                if (!Chance(prob) || !Free(p, 1.3f)) continue;

                bool pine = Chance(Mathf.Lerp(0.25f, 0.7f, Mathf.InverseLerp(20f, 55f, r)));
                string name = (pine ? "tree_pine_" : "tree_round_") + rng.Next(3);
                float scale = Rand(0.85f, 1.25f) * (land ? 1f : 1.2f);
                Occupy(p, 1.1f);
                Spawn(name, p, Rand(0, 360), scale, treeMat, e < 2f ? Col.Trunk : Col.None);
                if (land) treePositions.Add(p);
            }
    }

    static void ScatterRocks()
    {
        int clusters = 0;
        for (int tries = 0; tries < 400 && clusters < 16; tries++)
        {
            float a = Rand(0, Mathf.PI * 2), r = Rand(7f, PlayRadius - 2f);
            var c = new Vector3(Mathf.Sin(a) * r, 0, Mathf.Cos(a) * r);
            if (Reserved(c, 3f) || !Free(c, 2f)) continue;
            clusters++;
            Place("rock_big_" + rng.Next(4), c, Rand(0, 360), Rand(0.7f, 1.5f), staticMat, Col.Convex, 1.4f);
            int small = rng.Next(1, 4);
            for (int k = 0; k < small; k++)
            {
                var p = c + Quaternion.Euler(0, Rand(0, 360), 0) * Vector3.forward * Rand(1.4f, 2.6f);
                if (!Reserved(p, 1.6f) && Free(p, 0.5f))
                    Place("rock_small_" + rng.Next(4), p, Rand(0, 360), Rand(0.7f, 1.4f), staticMat, Col.Convex, 0.5f);
            }
            if (Chance(0.6f))
                Spawn("pebbles_" + rng.Next(2), c + Quaternion.Euler(0, Rand(0, 360), 0) * Vector3.forward * Rand(1.5f, 3f), Rand(0, 360), 1f, staticMat, Col.None);
            if (Chance(0.4f))
            {
                var p = c + Quaternion.Euler(0, Rand(0, 360), 0) * Vector3.forward * Rand(1.3f, 2.2f);
                if (Free(p, 0.5f))
                    Place(Chance(0.6f) ? "crystal_cyan" : "crystal_purple", p, Rand(0, 360), Rand(0.8f, 1.3f), staticMat, Col.Convex, 0.5f);
            }
        }

        for (int i = 0; i < 26; i++)
        {
            float a = Rand(0, Mathf.PI * 2), r = Rand(PlayRadius + 3f, GroundExtent - 10f);
            var p = new Vector3(Mathf.Sin(a) * r, -0.3f, Mathf.Cos(a) * r);
            if (EdgeDistance(p.x, p.z) > 3f && Free(p, 2f))
                Place("rock_big_" + rng.Next(4), p, Rand(0, 360), Rand(1.5f, 2.8f), staticMat, Col.None, 2f);
        }
    }

    static void ScatterSmallStuff()
    {
        for (int i = 0, placed = 0; i < 900 && placed < 86; i++)
        {
            var p = new Vector3(Rand(-60f, PlayRadius), 0, Rand(-61f, PlayRadius));
            if (!OnLand(p, 1f) || Reserved(p, 2.2f) || !Free(p, 0.8f)) continue;
            if (Mathf.PerlinNoise(p.x * 0.05f + 3f, p.z * 0.05f + 9f) < 0.4f && !Chance(0.3f)) continue;
            placed++;
            Place("bush_" + rng.Next(3), p, Rand(0, 360), Rand(0.8f, 1.3f), treeMat, Col.None, 0.7f);
        }

        for (int i = 0, placed = 0; i < 200 && placed < 8; i++)
        {
            var p = new Vector3(Rand(-30, 30), 0, Rand(-30, 30));
            if (Flat(p) < 8 || Flat(p) > PlayRadius - 2 || Reserved(p, 2.5f) || !Free(p, 1.3f)) continue;
            placed++;
            if (Chance(0.6f)) Place("log_0", p, Rand(0, 360), Rand(0.9f, 1.2f), staticMat, Col.Convex, 1.3f);
            else Place("stump_0", p, Rand(0, 360), Rand(0.9f, 1.3f), staticMat, Col.Convex, 0.5f);
        }

        // Mushrooms grow in the shade next to trees and out in the meadow; they can be picked up and grow back.
        int mushrooms = 0;
        foreach (var t in treePositions)
        {
            if (!Chance(0.3f)) continue;
            var p = t + Quaternion.Euler(0, Rand(0, 360), 0) * Vector3.forward * Rand(1.0f, 1.6f);
            if (PathDistance(p) < 1.2f || !OnLand(p, 0.5f) || LakeDistance(p) < 1.5f || !Free(p, 0.35f)) continue;
            SpawnMushroom(p, Chance(0.3f));
            mushrooms++;
        }
        for (int i = 0; i < 400 && mushrooms < 70; i++)
        {
            var p = new Vector3(Rand(-60f, PlayRadius), 0, Rand(-61f, PlayRadius));
            if (!OnLand(p, 2f) || Flat(p) < 5f || Reserved(p, 1.5f) || PathDistance(p) < 1.5f || !Free(p, 0.6f)) continue;
            SpawnMushroom(p, Chance(0.35f));
            mushrooms++;
        }

        string[] flowerKinds = { "flower_yellow", "flower_purple", "flower_white", "flower_pink" };
        for (int i = 0, patches = 0; i < 400 && patches < 46; i++)
        {
            var c = new Vector3(Rand(-60f, PlayRadius), 0, Rand(-61f, PlayRadius));
            if (!OnLand(c, 1f) || PathDistance(c) < 1.8f || (c - CampCenter).magnitude < 6f || LakeDistance(c) < 2f) continue;
            patches++;
            string kind = flowerKinds[rng.Next(flowerKinds.Length)];
            int count = rng.Next(4, 9);
            for (int k = 0; k < count; k++)
            {
                var p = c + new Vector3(Rand(-1.6f, 1.6f), 0, Rand(-1.6f, 1.6f));
                if (PathDistance(p) > 1.4f && LakeDistance(p) > 1f)
                    Spawn(kind, p, Rand(0, 360), Rand(0.8f, 1.3f), grassMat, Col.None);
            }
        }

        for (int i = 0; i < 2400; i++)
        {
            var p = new Vector3(Rand(-64, 46), 0, Rand(-64, 46));
            float r = Flat(p);
            if (EdgeDistance(p.x, p.z) > 12f || r < 1.5f || LakeDistance(p) < 0.6f) continue;
            float d = PathDistance(p);
            if (d < 1.0f) continue;
            float clump = Mathf.PerlinNoise(p.x * 0.15f + 70f, p.z * 0.15f + 20f);
            if (clump < 0.45f && !Chance(d < 2.4f ? 0.6f : 0.2f)) continue;
            Spawn("grass_" + rng.Next(3), p, Rand(0, 360), Rand(0.75f, 1.4f), grassMat, Col.None);
        }
    }
}
