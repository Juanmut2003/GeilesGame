using System.Collections.Generic;
using UnityEngine;

// Renders each item's 3D model once into a transparent sprite for the hotbar.
public static class ItemIcons
{
    public const int Layer = 31;
    const int Size = 128;
    static readonly Dictionary<ItemId, Sprite> cache = new Dictionary<ItemId, Sprite>();

    public static Sprite Get(ItemId id)
    {
        if (id == ItemId.None) return null;
        if (!cache.TryGetValue(id, out var sprite))
            cache[id] = sprite = Render(Items.Get(id));
        return sprite;
    }

    static Sprite Render(ItemData data)
    {
        var stage = new GameObject("IconStage").transform;
        stage.position = new Vector3(0, -500f, 0);

        var model = Fx.SpawnModel(data.model, stage);
        if (model == null)
        {
            Object.Destroy(stage.gameObject);
            return null;
        }
        model.transform.localRotation = Quaternion.Euler(0, data.iconYaw, 0);
        foreach (var t in model.GetComponentsInChildren<Transform>()) t.gameObject.layer = Layer;
        foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var bounds = new Bounds(model.transform.position, Vector3.zero);
        foreach (var r in model.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);

        var key = new GameObject("IconKey").AddComponent<Light>();
        key.transform.SetParent(stage, false);
        key.type = LightType.Directional;
        key.cullingMask = 1 << Layer;
        key.intensity = 1.05f;
        key.color = new Color(1f, 0.96f, 0.9f);
        key.transform.rotation = Quaternion.Euler(40f, -30f, 0f);

        var cam = new GameObject("IconCamera").AddComponent<Camera>();
        cam.transform.SetParent(stage, false);
        cam.enabled = false;
        cam.cullingMask = 1 << Layer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.fieldOfView = 20f;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 20f;
        float radius = bounds.extents.magnitude;
        float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.98f;
        cam.transform.position = bounds.center + new Vector3(0f, 0.75f, -1f).normalized * dist;
        cam.transform.LookAt(bounds.center);

        var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
        cam.targetTexture = rt;
        bool fog = RenderSettings.fog;
        RenderSettings.fog = false;

        // Render on black and on white: the difference gives exact coverage even for glowing faces.
        Color[] black = Capture(cam, rt, Color.black);
        Color[] white = Capture(cam, rt, Color.white);
        RenderSettings.fog = fog;

        var px = new Color[Size * Size];
        for (int i = 0; i < px.Length; i++)
        {
            float a = Mathf.Clamp01(1f - (white[i].g - black[i].g));
            px[i] = a > 0.001f
                ? new Color(Mathf.Clamp01(black[i].r / a), Mathf.Clamp01(black[i].g / a), Mathf.Clamp01(black[i].b / a), a)
                : Color.clear;
        }
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels(px);
        tex.Apply();

        cam.targetTexture = null;
        rt.Release();
        Object.Destroy(rt);
        // Destroy only happens at the end of the frame: hide the stage now, or the next icon rendered in
        // the same frame (a crate full of loot) would show this model too.
        stage.gameObject.SetActive(false);
        Object.Destroy(stage.gameObject);
        return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
    }

    static Color[] Capture(Camera cam, RenderTexture rt, Color background)
    {
        cam.backgroundColor = background;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        var px = tex.GetPixels();
        Object.Destroy(tex);
        return px;
    }
}
