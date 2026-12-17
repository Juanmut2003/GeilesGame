using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Loot that falls out of a defeated stone creature: hops out of the rubble, lands, then hovers and turns
// slowly with a soft glow until it is picked up (E). Vanishes after a few minutes.
public class ItemDrop : MonoBehaviour
{
    public const float Lifetime = 240f;
    const float Size = 3.2f;   // item models are hand-sized

    // Everything except weapons and mushrooms (and the quest parts).
    static readonly (ItemId id, int min, int max, float weight)[] Table =
    {
        (ItemId.Scrap, 1, 3, 30f), (ItemId.Snack, 1, 1, 16f), (ItemId.EnergyDrink, 1, 1, 12f),
        (ItemId.PistolAmmo, 5, 10, 12f), (ItemId.RifleAmmo, 8, 15, 12f), (ItemId.Bandage, 1, 1, 9f),
        (ItemId.Grenade, 1, 1, 9f),
    };

    public static int Dropped { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Dropped = 0;

    Pickupable pickup;
    Transform visual;
    Light glow;
    float born, spin;
    bool mythic, keep;
    LineRenderer beam;

    /// <summary>A piece of the Sternfahrer set the player has not found yet (not carried, worn, stashed,
    /// lying on the ground or waiting in a crate), or None once the set is complete.</summary>
    public static ItemId RareWear()
    {
        var inventory = FindObjectOfType<Inventory>();
        var free = new List<ItemId>();
        foreach (var id in Items.StarSet)
        {
            if (inventory != null && inventory.Owns(id)) continue;
            if (LootCrate.AnyCrateHolds(id)) continue;
            bool lying = false;
            foreach (var p in FindObjectsOfType<Pickupable>())
                if (p.item == id && p.Available) lying = true;
            if (!lying) free.Add(id);
        }
        return free.Count == 0 ? ItemId.None : free[Random.Range(0, free.Count)];
    }

    /// <summary>With the given chance a gun of a random rarity (at least <paramref name="min"/>) hops out.</summary>
    public static void MaybeDropGun(Vector3 at, float chance, Rarity min = Rarity.Common)
    {
        if (Random.value >= chance) return;
        var id = Random.value < 0.55f ? ItemId.LaserPistol : ItemId.LaserRifle;
        float a = Random.Range(0f, 360f) * Mathf.Deg2Rad;
        Spawn(id, 1, at + Vector3.up * 0.9f, at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.2f, WeaponState.Create(id, Rarities.Roll(min)));
    }

    /// <summary>With the given chance a random weapon mod hops out.</summary>
    public static void MaybeDropMod(Vector3 at, float chance)
    {
        if (Random.value >= chance) return;
        float a = Random.Range(0f, 360f) * Mathf.Deg2Rad;
        Spawn(WeaponMods.Roll(), 1, at + Vector3.up * 0.9f, at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.9f);
    }

    /// <summary>With the given chance, a missing Sternfahrer piece hops out next to the other loot.</summary>
    public static void MaybeDropRareWear(Vector3 at, float chance)
    {
        if (Random.value >= chance) return;
        var id = RareWear();
        if (id == ItemId.None) return;
        float a = Random.Range(0f, 360f) * Mathf.Deg2Rad;
        Spawn(id, 1, at + Vector3.up * 0.9f, at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.1f);
    }

    /// <summary>A legendary drop: a pillar of light, a stronger glow, and it never despawns.</summary>
    public void MakeMythic()
    {
        mythic = true;
        glow.range = 5f;
        MakeBeam(Items.Get(pickup.item).accent, 9f, 0.55f);
    }

    /// <summary>A pillar of light over a valuable drop (epic and better guns).</summary>
    void MakeBeam(Color c, float height, float width)
    {
        var go = new GameObject("Beam");
        go.transform.SetParent(transform, false);
        beam = go.AddComponent<LineRenderer>();
        beam.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "MythicBeam" };
        beam.useWorldSpace = false;
        beam.positionCount = 2;
        beam.SetPosition(0, Vector3.zero);
        beam.SetPosition(1, Vector3.up * height);
        beam.widthCurve = new AnimationCurve(new Keyframe(0f, width), new Keyframe(1f, width * 0.2f));
        beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beam.startColor = new Color(c.r, c.g, c.b, 0.55f);
        beam.endColor = new Color(c.r, c.g, c.b, 0f);
    }

    /// <summary>A small creature drops one thing most of the time, a big one two or three.</summary>
    public static void DropLoot(Vector3 at, bool big)
    {
        int count = big ? (Random.value < 0.5f ? 3 : 2) : (Random.value < 0.8f ? 1 : 0) + (Random.value < 0.25f ? 1 : 0);
        float start = Random.Range(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            var (id, min, max, _) = Roll();
            float a = (start + i * 360f / Mathf.Max(1, count) + Random.Range(-25f, 25f)) * Mathf.Deg2Rad;
            Vector3 land = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Random.Range(0.6f, 1.3f);
            Spawn(id, Random.Range(min, max + 1), at + Vector3.up * 0.8f, land);
        }
    }

    static (ItemId, int, int, float) Roll()
    {
        float total = 0f;
        foreach (var e in Table) total += e.weight;
        float r = Random.value * total;
        foreach (var e in Table)
        {
            if (r < e.weight) return e;
            r -= e.weight;
        }
        return Table[0];
    }

    public static ItemDrop Spawn(ItemId id, int amount, Vector3 from, Vector3 land, WeaponState gun = null)
    {
        var data = Items.Get(id);
        if (data.use == ItemUse.Weapon && gun == null) gun = WeaponState.Create(id);
        land.y = WorldBuilder.GroundHeight(land.x, land.z);
        var go = new GameObject("Drop " + data.name);
        go.transform.position = land;
        var visual = new GameObject("Visual").transform;
        visual.SetParent(go.transform, false);
        var model = Fx.SpawnModel(data.model, visual);
        if (model != null)
        {
            model.transform.localScale = Vector3.one * Size;
            // Stand the model on its middle so it turns around itself.
            var b = new Bounds(model.transform.position, Vector3.zero);
            foreach (var r in model.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            model.transform.position -= new Vector3(b.center.x - visual.position.x, b.center.y - visual.position.y, b.center.z - visual.position.z);
        }
        var drop = go.AddComponent<ItemDrop>();
        drop.visual = visual;
        drop.pickup = go.AddComponent<Pickupable>();   // after the model: it collects the renderers in Awake
        drop.pickup.item = id;
        drop.pickup.amount = amount;
        drop.pickup.permanent = true;
        drop.pickup.gun = gun;
        // Armour, guns and mods stay until they are picked up.
        drop.keep = data.rare || gun != null || data.use == ItemUse.Mod;
        Rarity rarity = gun != null ? gun.rarity : data.rarity;
        drop.glow = new GameObject("Glow").AddComponent<Light>();
        drop.glow.transform.SetParent(go.transform, false);
        drop.glow.transform.localPosition = Vector3.up * 0.5f;
        drop.glow.type = LightType.Point;
        drop.glow.color = rarity > Rarity.Common ? Rarities.Color(rarity) : data.accent;
        drop.glow.range = 2.4f;
        drop.glow.intensity = 0f;
        drop.glow.shadows = LightShadows.None;
        drop.glow.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        drop.born = Time.time;
        drop.spin = Random.Range(0f, 360f);
        if (gun != null && gun.rarity >= Rarity.Epic && gun.rarity < Rarity.Mythic)
        {
            drop.glow.range = 3.6f;
            drop.MakeBeam(Rarities.Color(gun.rarity), gun.rarity == Rarity.Legendary ? 7f : 5f, gun.rarity == Rarity.Legendary ? 0.45f : 0.32f);
        }
        drop.StartCoroutine(drop.Hop(from, land));
        Dropped++;
        return drop;
    }

    IEnumerator Hop(Vector3 from, Vector3 land)
    {
        const float T = 0.55f;
        for (float t = 0f; t < T; t += Time.deltaTime)
        {
            float u = t / T;
            Vector3 p = Vector3.Lerp(from, land + Vector3.up * 0.35f, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.9f;
            if (visual != null) visual.position = p;
            spin += Time.deltaTime * 540f;
            yield return null;
        }
        Sfx.Play(Sfx.Clink, 0.3f);
        Color c = Items.Get(pickup.item).accent;
        Fx.Burst(land + Vector3.up * 0.1f, new Color(c.r, c.g, c.b, 0.2f), new Color(1f, 1f, 0.9f, 0.3f), 8, 1.2f, 0.03f, 0.2f, 0.5f, 0.1f);
    }

    void Update()
    {
        if (pickup == null || !pickup.Available)
        {
            if (glow != null) glow.intensity = Mathf.MoveTowards(glow.intensity, 0f, Time.deltaTime * 6f);
            if (beam != null) beam.enabled = false;
            return;
        }
        if (beam != null)
        {
            float w = 0.85f + 0.15f * Mathf.Sin((Time.time - born) * 4f);
            beam.widthMultiplier = w;
        }
        float age = Time.time - born;
        if (age > 0.55f && visual != null)
        {
            spin += Time.deltaTime * 70f;
            visual.localPosition = Vector3.up * (0.35f + 0.06f * Mathf.Sin(age * 2.6f));
        }
        if (visual != null) visual.localRotation = Quaternion.Euler(0f, spin, 0f);
        glow.intensity = (mythic ? 3f : keep ? 2.2f : 1.5f) + 0.4f * Mathf.Sin(age * 3f);
        if (mythic || keep) return;
        // Blink for the last 20 s, then go.
        if (age > Lifetime - 20f && visual != null)
            visual.gameObject.SetActive(Mathf.Repeat(age * (age > Lifetime - 6f ? 6f : 2.5f), 1f) > 0.3f);
        if (age > Lifetime) Destroy(gameObject);
    }
}
