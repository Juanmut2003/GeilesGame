using UnityEngine;

// One-shot particle bursts (crumbs, sparkles) made of tiny low-poly cubes in the game's vertex-color style.
public static class Fx
{
    static Material propMaterial;
    static Mesh cube;

    /// <summary>Unlit-wind version of the low-poly vertex color material, for loose props and held items.</summary>
    public static Material PropMaterial
    {
        get
        {
            if (propMaterial == null)
            {
                propMaterial = new Material(Shader.Find("Custom/LowPolyVertexColor")) { name = "Props", enableInstancing = true };
                propMaterial.SetFloat("_Wind", 0f);
            }
            return propMaterial;
        }
    }

    public static GameObject SpawnModel(string model, Transform parent)
    {
        var prefab = Resources.Load<GameObject>("Environment/" + model);
        if (prefab == null)
        {
            Debug.LogError("Modell fehlt: " + model);
            return null;
        }
        var go = Object.Instantiate(prefab, parent, false);
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            r.sharedMaterial = PropMaterial;
        return go;
    }

    /// <summary>A box mesh centred on the origin with one vertex color (alpha below 1 glows).</summary>
    public static Mesh ColoredBox(Vector3 size, Color color)
    {
        if (cube == null) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var m = Object.Instantiate(cube);
        var v = m.vertices;
        for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], size);
        m.vertices = v;
        var c = new Color[v.Length];
        for (int i = 0; i < c.Length; i++) c[i] = color;
        m.colors = c;
        m.RecalculateBounds();
        return m;
    }

    /// <summary>A short-lived point light that fades out (muzzle flashes, impacts).</summary>
    public static void Flash(Vector3 position, Color color, float intensity, float range, float duration)
    {
        var go = new GameObject("Flash");
        go.transform.position = position;
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = range;
        light.intensity = intensity;
        light.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        go.AddComponent<FadeLight>().Init(intensity, duration);
    }

    /// <summary>Alpha below 1 in the colors makes the particles glow.</summary>
    public static void Burst(Vector3 position, Color a, Color b, int count, float speed, float size,
                             float gravity, float lifetime, float spread = 0.05f)
    {
        if (cube == null) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        var go = new GameObject("Fx");
        go.transform.position = position;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.startRotation3D = true;
        main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = spread;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.7f, 0.85f), new Keyframe(1f, 0f)));

        var rotation = ps.rotationOverLifetime;
        rotation.enabled = true;
        rotation.separateAxes = true;
        rotation.x = new ParticleSystem.MinMaxCurve(-6f, 6f);
        rotation.y = new ParticleSystem.MinMaxCurve(-6f, 6f);

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = cube;
        renderer.sharedMaterial = PropMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        ps.Play();
        Object.Destroy(go, lifetime + 0.3f);
    }
}
