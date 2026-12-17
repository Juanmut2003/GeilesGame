using System.Collections.Generic;
using UnityEngine;

// A second cowboy on his own little stage far below the map, filmed by a private camera into a
// RenderTexture for the inventory screen. Holds whatever the player has selected; drag to turn him.
public class CharacterPreview : MonoBehaviour
{
    public const int Layer = 30;
    const int Width = 520, Height = 720;

    public RenderTexture Texture { get; private set; }
    public float Yaw { get; set; } = 28f;

    Transform stage, model;
    Camera cam;
    CowboyAnimator anim;
    GameObject held;
    ItemId heldId;
    Inventory inventory;
    float idleSpin;

    public static CharacterPreview Create(Inventory inventory)
    {
        var go = new GameObject("CharacterPreview");
        var p = go.AddComponent<CharacterPreview>();
        p.inventory = inventory;
        p.Build();
        return p;
    }

    void Build()
    {
        stage = transform;
        stage.position = new Vector3(0f, -300f, 0f);

        var prefab = Resources.Load<GameObject>("Models/SpaceCowboy");
        if (prefab != null)
        {
            model = Instantiate(prefab, stage, false).transform;
            model.name = "PreviewCowboy";
            anim = model.gameObject.AddComponent<CowboyAnimator>();
            Outfit.Attach(model.gameObject, inventory, false);
        }

        var pedestal = new GameObject("Pedestal");
        pedestal.transform.SetParent(stage, false);
        pedestal.AddComponent<MeshFilter>().sharedMesh = PedestalMesh();
        pedestal.AddComponent<MeshRenderer>().sharedMaterial = Fx.PropMaterial;

        AddLight("Key", Quaternion.Euler(40f, 200f, 0f), new Color(1f, 0.94f, 0.84f), 0.78f, true);
        AddLight("Rim", Quaternion.Euler(25f, 20f, 0f), new Color(0.45f, 0.85f, 1f), 0.65f, false);
        AddLight("Fill", Quaternion.Euler(10f, 120f, 0f), new Color(1f, 0.7f, 0.5f), 0.18f, false);

        Texture = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "PreviewRT" };
        cam = new GameObject("PreviewCamera").AddComponent<Camera>();
        cam.transform.SetParent(stage, false);
        cam.transform.localPosition = new Vector3(0f, 1.05f, 4.1f);
        cam.transform.LookAt(stage.position + new Vector3(0f, 0.93f, 0f));
        cam.fieldOfView = 31f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 20f;
        cam.cullingMask = 1 << Layer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.targetTexture = Texture;
        cam.enabled = false;

        foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        gameObject.SetActive(false);
    }

    void AddLight(string name, Quaternion rotation, Color color, float intensity, bool shadows)
    {
        var l = new GameObject(name).AddComponent<Light>();
        l.transform.SetParent(stage, false);
        l.transform.rotation = rotation;
        l.type = LightType.Directional;
        l.color = color;
        l.intensity = intensity;
        l.cullingMask = 1 << Layer;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
    }

    public void Show(bool visible)
    {
        gameObject.SetActive(visible);
        if (cam != null) cam.enabled = visible;
    }

    public void Turn(float degrees)
    {
        Yaw += degrees;
        idleSpin = 0f;
    }

    void LateUpdate()
    {
        if (model == null) return;
        idleSpin += Time.unscaledDeltaTime;
        if (idleSpin > 4f) Yaw += Time.unscaledDeltaTime * 8f;   // slow turntable when left alone
        model.localRotation = Quaternion.Euler(0f, Yaw, 0f);

        ItemId want = inventory.SelectedSlot.Empty ? ItemId.None : inventory.SelectedSlot.id;
        if (want != heldId && anim != null && anim.HandSocket != null)
        {
            if (held != null) Destroy(held);
            heldId = want;
            held = want == ItemId.None ? null : Items.AttachToHand(want, anim.HandSocket);
            if (held != null)
                foreach (var t in held.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        }
    }

    void OnDestroy()
    {
        if (Texture != null) Texture.Release();
    }

    static Mesh PedestalMesh()
    {
        // A low disc with a glowing cyan rim, in the game's vertex-color style.
        const int n = 48;
        const float r0 = 0.62f, r1 = 0.7f, h = 0.05f;
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        Color top = new Color(0.16f, 0.18f, 0.24f, 1f);
        Color side = new Color(0.1f, 0.11f, 0.15f, 1f);
        Color glow = new Color(0.3f, 0.92f, 1f, 0.35f);

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {
            int i = verts.Count;
            verts.AddRange(new[] { a, b, c, d });
            cols.AddRange(new[] { col, col, col, col });
            tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }

        for (int k = 0; k < n; k++)
        {
            float a0 = k * Mathf.PI * 2f / n, a1 = (k + 1) * Mathf.PI * 2f / n;
            Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            Vector3 up = Vector3.up * h;
            int c = verts.Count;
            verts.AddRange(new[] { up, d1 * r0 + up, d0 * r0 + up });
            cols.AddRange(new[] { top, top, top });
            tris.AddRange(new[] { c, c + 1, c + 2 });
            Quad(d0 * r0 + up, d1 * r0 + up, d1 * r1 + up, d0 * r1 + up, glow);
            Quad(d0 * r1 + up, d1 * r1 + up, d1 * r1, d0 * r1, side);
        }
        var m = new Mesh { name = "Pedestal" };
        m.SetVertices(verts);
        m.SetColors(cols);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
