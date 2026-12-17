using System;
using UnityEngine;

// Procedurally drawn, anti-aliased UI sprites (rounded panels, icons, vignette), so the HUD needs no image files.
public static class UiSprites
{
    static Sprite rounded, outline, circle, heart, bolt, vignette, glow, keycap;

    /// <summary>White rounded rectangle, 9-sliced.</summary>
    public static Sprite Rounded => rounded ? rounded : rounded = RoundedRect(64, 14f, 0f);
    /// <summary>White rounded outline (3px), 9-sliced.</summary>
    public static Sprite Outline => outline ? outline : outline = RoundedRect(64, 16f, 3f);
    public static Sprite Keycap => keycap ? keycap : keycap = RoundedRect(48, 9f, 0f);
    public static Sprite Circle => circle ? circle : circle = Draw(64, (x, y) => Smooth(0.5f - (Mathf.Sqrt(x * x + y * y) * 32f - 30.5f)), 0);

    public static Sprite Heart => heart ? heart : heart = Supersampled(64, (x, y) =>
    {
        // Classic implicit heart curve, scaled to the sprite.
        float hx = x * 1.32f, hy = y * 1.32f + 0.18f;
        float a = hx * hx + hy * hy - 1f;
        return a * a * a - hx * hx * hy * hy * hy <= 0f;
    });

    public static Sprite Bolt => bolt ? bolt : bolt = Supersampled(64, (x, y) => InPolygon(x, y, BoltShape));

    /// <summary>Soft radial falloff, transparent center to opaque edges.</summary>
    public static Sprite Vignette => vignette ? vignette : vignette = Draw(128, (x, y) =>
    {
        float d = Mathf.Sqrt(x * x + y * y) / 1.2f;
        return Mathf.Pow(Mathf.Clamp01((d - 0.45f) / 0.55f), 1.6f);
    }, 0);

    /// <summary>Soft round glow, opaque center to transparent edge.</summary>
    public static Sprite Glow => glow ? glow : glow = Draw(64, (x, y) =>
    {
        float d = Mathf.Sqrt(x * x + y * y);
        return Mathf.Pow(Mathf.Clamp01(1f - d), 2f);
    }, 0);

    static Sprite arrow, diamond, ring;

    /// <summary>Navigation arrow pointing up.</summary>
    public static Sprite Arrow => arrow ? arrow : arrow = Supersampled(64, (x, y) => InPolygon(x, y, ArrowShape));
    public static Sprite Diamond => diamond ? diamond : diamond = Supersampled(64, (x, y) => Mathf.Abs(x) + Mathf.Abs(y) <= 0.9f);
    /// <summary>Thin circle outline.</summary>
    public static Sprite Ring => ring ? ring : ring = Supersampled(64, (x, y) =>
    {
        float d = Mathf.Sqrt(x * x + y * y);
        return d <= 0.95f && d >= 0.74f;
    });

    static readonly Vector2[] ArrowShape =
    {
        new Vector2(0f, 0.95f), new Vector2(0.72f, -0.78f), new Vector2(0f, -0.38f), new Vector2(-0.72f, -0.78f),
    };

    static readonly Vector2[] BoltShape =
    {
        new Vector2(0.18f, 0.95f), new Vector2(-0.52f, -0.08f), new Vector2(-0.04f, -0.08f),
        new Vector2(-0.22f, -0.95f), new Vector2(0.55f, 0.12f), new Vector2(0.06f, 0.12f),
    };

    static float Smooth(float v) => Mathf.Clamp01(v);

    static Sprite RoundedRect(int size, float radius, float thickness)
    {
        float half = size / 2f - 1f;
        var tex = NewTexture(size);
        var px = new Color32[size * size];
        for (int j = 0; j < size; j++)
        for (int i = 0; i < size; i++)
        {
            float x = i + 0.5f - size / 2f, y = j + 0.5f - size / 2f;
            float qx = Mathf.Abs(x) - half + radius, qy = Mathf.Abs(y) - half + radius;
            float d = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - radius;
            float a = Mathf.Clamp01(0.5f - d);
            if (thickness > 0f) a *= Mathf.Clamp01(d + thickness + 0.5f);
            px[j * size + i] = new Color32(255, 255, 255, (byte)(a * 255));
        }
        tex.SetPixels32(px);
        tex.Apply();
        float border = radius + 2f;
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(border, border, border, border));
    }

    /// <summary>alpha(x, y) with x, y in [-1, 1].</summary>
    static Sprite Draw(int size, Func<float, float, float> alpha, int border)
    {
        var tex = NewTexture(size);
        var px = new Color32[size * size];
        for (int j = 0; j < size; j++)
        for (int i = 0; i < size; i++)
        {
            float x = (i + 0.5f) / size * 2f - 1f, y = (j + 0.5f) / size * 2f - 1f;
            px[j * size + i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(x, y)) * 255));
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    static Sprite Supersampled(int size, Func<float, float, bool> inside)
    {
        const int n = 4;
        return Draw(size, (x, y) =>
        {
            int hits = 0;
            float step = 2f / size / n;
            for (int a = 0; a < n; a++)
            for (int b = 0; b < n; b++)
                if (inside(x + (a - 1.5f) * step, y + (b - 1.5f) * step)) hits++;
            return hits / (float)(n * n);
        }, 0);
    }

    static bool InPolygon(float x, float y, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if ((poly[i].y > y) != (poly[j].y > y) &&
                x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        }
        return inside;
    }

    static Texture2D NewTexture(int size) => new Texture2D(size, size, TextureFormat.RGBA32, false)
    {
        filterMode = FilterMode.Bilinear,
        wrapMode = TextureWrapMode.Clamp,
    };
}
