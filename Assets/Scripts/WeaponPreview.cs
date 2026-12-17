using UnityEngine;

// The gun in the weapon info panel: its model on a slow turntable far below the map, filmed into a
// RenderTexture by its own camera (same hidden layer as the character preview, far enough apart that
// neither camera sees the other stage). A coloured rim light shows the gun's rarity.
public class WeaponPreview : MonoBehaviour
{
    const int Width = 800, Height = 340;
    static readonly Vector3 StagePos = new Vector3(80f, -300f, 0f);

    public RenderTexture Texture { get; private set; }

    Transform pivot;
    Camera cam;
    Light rim;
    GameObject model;
    ItemId shown;
    float yaw = 20f;

    public static WeaponPreview Create()
    {
        var go = new GameObject("WeaponPreview");
        var p = go.AddComponent<WeaponPreview>();
        p.Build();
        return p;
    }

    void Build()
    {
        transform.position = StagePos;
        pivot = new GameObject("Pivot").transform;
        pivot.SetParent(transform, false);

        Texture = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "WeaponRT" };
        cam = new GameObject("WeaponCamera").AddComponent<Camera>();
        cam.transform.SetParent(transform, false);
        cam.transform.localPosition = new Vector3(0f, 0.32f, -1.6f);
        cam.transform.LookAt(transform.position);
        cam.fieldOfView = 26f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 6f;
        cam.cullingMask = 1 << CharacterPreview.Layer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.targetTexture = Texture;
        cam.enabled = false;

        AddLight(Quaternion.Euler(35f, 25f, 0f), new Color(1f, 0.95f, 0.88f), 0.9f, LightType.Directional);
        AddLight(Quaternion.Euler(15f, 200f, 0f), new Color(0.6f, 0.75f, 1f), 0.35f, LightType.Directional);
        rim = AddLight(Quaternion.identity, Color.white, 2.2f, LightType.Point);
        rim.transform.localPosition = new Vector3(0f, 0.5f, 0.6f);
        rim.range = 2.5f;
        gameObject.SetActive(false);
    }

    Light AddLight(Quaternion rotation, Color color, float intensity, LightType type)
    {
        var l = new GameObject("Light").AddComponent<Light>();
        l.transform.SetParent(transform, false);
        l.transform.rotation = rotation;
        l.type = type;
        l.color = color;
        l.intensity = intensity;
        l.cullingMask = 1 << CharacterPreview.Layer;
        l.shadows = LightShadows.None;
        return l;
    }

    public void Show(WeaponState gun)
    {
        bool on = gun != null;
        gameObject.SetActive(on);
        cam.enabled = on;
        if (!on) return;
        rim.color = gun.Color;
        if (gun.id == shown && model != null) return;
        if (model != null) Destroy(model);
        shown = gun.id;
        model = Fx.SpawnModel(gun.Data.model, pivot);
        if (model == null) return;
        foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = CharacterPreview.Layer;
        foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // Fit: the length fills about 1.25 m of the view and the height at most 0.5 m, centred on the pivot.
        pivot.localRotation = Quaternion.identity;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;
        var b = Bounds();
        float k = Mathf.Min(1.25f / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z)), 0.5f / Mathf.Max(0.01f, b.size.y));
        model.transform.localScale = Vector3.one * k;
        b = Bounds();
        model.transform.position -= b.center - pivot.position;
    }

    Bounds Bounds()
    {
        var b = new Bounds(pivot.position, Vector3.zero);
        bool first = true;
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    void LateUpdate()
    {
        yaw += Time.unscaledDeltaTime * 22f;
        pivot.localRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 90f, 0f);
    }

    void OnDestroy()
    {
        if (Texture != null) Texture.Release();
    }
}
