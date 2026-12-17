using System.Collections.Generic;
using UnityEngine;

/// <summary>Loot tiers. Every gun is its own copy with a rolled rarity: higher tiers hit harder, shoot a little
/// faster and open more mod slots. Armour and mods carry a fixed tier.</summary>
public enum Rarity { None, Common, Uncommon, Rare, Epic, Legendary, Mythic }

/// <summary>The four mod slots of a gun, unlocked in this order by its rarity.</summary>
public enum ModSlot { None, Barrel, Optic, Cell, Core }

public static class Rarities
{
    public static string Name(Rarity r) => r switch
    {
        Rarity.Common => "Gewöhnlich",
        Rarity.Uncommon => "Ungewöhnlich",
        Rarity.Rare => "Selten",
        Rarity.Epic => "Episch",
        Rarity.Legendary => "Legendär",
        Rarity.Mythic => "Mythisch",
        _ => "",
    };

    public static Color Color(Rarity r) => r switch
    {
        Rarity.Common => new Color(0.78f, 0.8f, 0.84f),
        Rarity.Uncommon => new Color(0.38f, 0.9f, 0.38f),
        Rarity.Rare => new Color(0.32f, 0.62f, 1f),
        Rarity.Epic => new Color(0.74f, 0.42f, 1f),
        Rarity.Legendary => new Color(1f, 0.6f, 0.15f),
        Rarity.Mythic => new Color(0.25f, 1f, 0.85f),
        _ => UnityEngine.Color.white,
    };

    /// <summary>Damage multiplier of a gun of this tier.</summary>
    public static float Damage(Rarity r) => r switch
    {
        Rarity.Uncommon => 1.12f,
        Rarity.Rare => 1.25f,
        Rarity.Epic => 1.42f,
        Rarity.Legendary => 1.65f,
        _ => 1f,
    };

    /// <summary>Fire rate multiplier of a gun of this tier.</summary>
    public static float Rate(Rarity r) => r switch
    {
        Rarity.Uncommon => 1.03f,
        Rarity.Rare => 1.06f,
        Rarity.Epic => 1.1f,
        Rarity.Legendary => 1.15f,
        _ => 1f,
    };

    /// <summary>Open mod slots: Lauf from Gewöhnlich, Visier from Ungewöhnlich, Zelle from Selten, Kern from Legendär.</summary>
    public static int ModSlots(Rarity r) => r switch
    {
        Rarity.Common => 1,
        Rarity.Uncommon => 2,
        Rarity.Rare => 3,
        Rarity.Epic => 3,
        Rarity.Legendary => 4,
        Rarity.Mythic => 4,
        _ => 0,
    };

    /// <summary>The lowest tier that opens a slot.</summary>
    public static Rarity Unlocks(ModSlot s) => s switch
    {
        ModSlot.Barrel => Rarity.Common,
        ModSlot.Optic => Rarity.Uncommon,
        ModSlot.Cell => Rarity.Rare,
        _ => Rarity.Legendary,
    };

    public static string SlotName(ModSlot s) => s switch
    {
        ModSlot.Barrel => "Lauf",
        ModSlot.Optic => "Visier",
        ModSlot.Cell => "Zelle",
        ModSlot.Core => "Kern",
        _ => "",
    };

    static readonly float[] Weights = { 0f, 50f, 28f, 14f, 6f, 2f };

    /// <summary>A random tier for a gun found in the world, at least <paramref name="min"/> (Mythisch never rolls).</summary>
    public static Rarity Roll(Rarity min = Rarity.Common)
    {
        float total = 0f;
        for (int i = (int)min; i <= (int)Rarity.Legendary; i++) total += Weights[i];
        float r = Random.value * total;
        for (int i = (int)min; i <= (int)Rarity.Legendary; i++)
        {
            if (r < Weights[i]) return (Rarity)i;
            r -= Weights[i];
        }
        return Rarity.Legendary;
    }
}

/// <summary>What a gun does per shot after its rarity, quality roll and mods.</summary>
public struct WeaponStats
{
    public float damage;          // per bolt
    public float fireInterval;
    public float boltSpeed;
    public float fan;             // degrees between neighbouring bolts
    public float jitter;          // random spread of automatic fire (± degrees)
    public int pellets;
    public int pierce;
    public float ammoSave;        // chance a shot costs nothing
    public float crit;            // chance of a double-damage bolt
    public float burn;            // share of a hit's damage burnt in over 3 s

    public float Rate => 1f / fireInterval;
    public float Dps => damage * pellets * Rate * (1f + crit) * (1f + burn);
    public float Spread => Mathf.Max(jitter * 2f, fan * (pellets - 1));
}

/// <summary>One gun in the world: its tier, a small quality roll and the mods in its four slots.</summary>
public class WeaponState
{
    public ItemId id;
    public Rarity rarity;
    public float quality = 1f;
    public readonly ItemId[] mods = new ItemId[4];

    public ItemData Data => Items.Get(id);
    public int OpenSlots => Rarities.ModSlots(rarity);
    public bool IsOpen(ModSlot s) => s != ModSlot.None && (int)s <= OpenSlots;
    public ItemId Mod(ModSlot s) => mods[(int)s - 1];
    public string Name => rarity == Rarity.Legendary && Data.legendaryName != null ? Data.legendaryName : Data.name;
    public Color Color => Rarities.Color(rarity);

    public static WeaponState Create(ItemId id, Rarity rarity = Rarity.None)
    {
        var data = Items.Get(id);
        if (rarity == Rarity.None) rarity = data.mythic ? Rarity.Mythic : Rarity.Common;
        return new WeaponState
        {
            id = id,
            rarity = rarity,
            quality = data.mythic ? 1f : Random.Range(0.95f, 1.05f),
        };
    }

    /// <summary>The gun's numbers; <paramref name="withMods"/> false gives the bare gun (the info panel shows what mods add).</summary>
    public WeaponStats Stats(bool withMods = true)
    {
        var d = Data;
        var s = new WeaponStats
        {
            damage = d.damage * Rarities.Damage(rarity) * quality,
            fireInterval = d.fireInterval / Rarities.Rate(rarity),
            boltSpeed = d.boltSpeed,
            fan = d.pellets > 1 ? d.spread : 0f,
            jitter = d.automatic ? 1.6f : 0f,
            pellets = Mathf.Max(1, d.pellets),
            pierce = d.pierce,
        };
        if (!withMods) return s;
        float dmg = 0f, rate = 0f, speed = 0f, pelletDamage = 1f, spread = 1f;
        foreach (var m in mods)
        {
            if (m == ItemId.None) continue;
            var md = Items.Get(m);
            dmg += md.modDamage;
            rate += md.modRate;
            speed += md.modSpeed;
            pelletDamage *= md.modPelletDamage;
            spread *= md.modSpread;
            s.pellets += md.modPellets;
            if (md.modPellets > 0 && s.fan <= 0f) s.fan = 7f;
            s.pierce += md.modPierce;
            s.ammoSave = Mathf.Max(s.ammoSave, md.modAmmoSave);
            s.crit += md.modCrit;
            s.burn += md.modBurn;
        }
        s.damage *= (1f + dmg) * pelletDamage;
        s.fireInterval /= 1f + rate;
        s.boltSpeed *= 1f + speed;
        s.fan *= spread;
        s.jitter *= spread;
        return s;
    }

    /// <summary>Puts a mod into its slot; returns the mod that was there (None if it was empty).</summary>
    public ItemId Install(ItemId mod)
    {
        var slot = Items.Get(mod).modSlot;
        int k = (int)slot - 1;
        var old = mods[k];
        mods[k] = mod;
        return old;
    }

    public ItemId Remove(ModSlot slot)
    {
        int k = (int)slot - 1;
        var old = mods[k];
        mods[k] = ItemId.None;
        return old;
    }
}

/// <summary>Glutkern: an enemy hit by an ember bolt smoulders for a few seconds.</summary>
public class Burning : MonoBehaviour
{
    IDamageable target;
    float perTick, until, next;

    public static void Apply(IDamageable target, float total, float seconds = 3f)
    {
        var mb = target as MonoBehaviour;
        if (mb == null || total <= 0f) return;
        var b = mb.GetComponent<Burning>();
        if (b == null) b = mb.gameObject.AddComponent<Burning>();
        b.target = target;
        b.perTick = Mathf.Max(b.Remaining, total) / (seconds / 0.5f);
        b.until = Time.time + seconds;
        b.next = Time.time + 0.5f;
    }

    float Remaining => until > Time.time ? perTick * (until - Time.time) / 0.5f : 0f;

    void Update()
    {
        var enemy = target as IEnemy;
        if (target == null || Time.time > until || (enemy != null && !enemy.Alive))
        {
            Destroy(this);
            return;
        }
        Vector3 at = transform.position + Vector3.up * (1f + 0.4f * Mathf.Sin(Time.time * 7f));
        if (Random.value < 0.35f)
            Fx.Burst(at, new Color(1f, 0.45f, 0.1f, 0.5f), new Color(1f, 0.85f, 0.4f, 0f), 2, 0.8f, 0.04f, -0.6f, 0.5f, 0.15f);
        if (Time.time < next) return;
        next += 0.5f;
        target.TakeDamage(perTick, at, Vector3.up);
    }
}

public static class WeaponMods
{
    public static readonly ItemId[] All =
    {
        ItemId.ModFocusBarrel, ItemId.ModSplitBarrel, ItemId.ModPrecisionScope, ItemId.ModBountySight,
        ItemId.ModQuickCell, ItemId.ModSaverCell, ItemId.ModPierceCore, ItemId.ModEmberCore,
    };

    /// <summary>A random mod, rarer ones less often.</summary>
    public static ItemId Roll()
    {
        float total = 0f;
        foreach (var id in All) total += Weight(Items.Get(id).rarity);
        float r = Random.value * total;
        foreach (var id in All)
        {
            float w = Weight(Items.Get(id).rarity);
            if (r < w) return id;
            r -= w;
        }
        return All[0];
    }

    static float Weight(Rarity r) => r switch
    {
        Rarity.Common => 30f,
        Rarity.Uncommon => 22f,
        Rarity.Rare => 13f,
        Rarity.Epic => 7f,
        _ => 3f,
    };

    /// <summary>The mod's effect in one line, for tooltips and the gun panel.</summary>
    public static string Effect(ItemData m)
    {
        var parts = new List<string>();
        if (m.modDamage != 0f) parts.Add($"Schaden +{Mathf.RoundToInt(m.modDamage * 100f)} %");
        if (m.modPellets != 0) parts.Add($"+{m.modPellets} Strahlen");
        if (m.modPelletDamage != 1f) parts.Add($"Schaden je Strahl −{Mathf.RoundToInt((1f - m.modPelletDamage) * 100f)} %");
        if (m.modSpread != 1f) parts.Add($"Streuung −{Mathf.RoundToInt((1f - m.modSpread) * 100f)} %");
        if (m.modSpeed != 0f) parts.Add($"Strahltempo +{Mathf.RoundToInt(m.modSpeed * 100f)} %");
        if (m.modRate != 0f) parts.Add($"Feuerrate +{Mathf.RoundToInt(m.modRate * 100f)} %");
        if (m.modAmmoSave != 0f) parts.Add($"{Mathf.RoundToInt(m.modAmmoSave * 100f)} % Chance: Schuss kostet nichts");
        if (m.modCrit != 0f) parts.Add($"{Mathf.RoundToInt(m.modCrit * 100f)} % Chance: doppelter Schaden");
        if (m.modPierce != 0) parts.Add($"durchschlägt +{m.modPierce} Gegner");
        if (m.modBurn != 0f) parts.Add($"Treffer brennen nach (+{Mathf.RoundToInt(m.modBurn * 100f)} % über 3 s)");
        return string.Join(" · ", parts);
    }
}
