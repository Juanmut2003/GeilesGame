using System.Collections.Generic;
using UnityEngine;

public enum ItemId
{
    None, RedMushroom, GlowMushroom, Bandage, LaserPistol, ShipCore, ShipCoil, ShipNav, ShipPlate, LaserRifle, PistolAmmo, RifleAmmo,
    Scrap, Snack, EnergyDrink, Grenade, MythicRifle,
    CowboyHat, Duster, LeatherGloves, Trousers, CowboyBoots,
    StarHelmet, PlateVest, PowerGloves, ServoLegs, RocketBoots,
    ModFocusBarrel, ModSplitBarrel, ModPrecisionScope, ModBountySight, ModQuickCell, ModSaverCell, ModPierceCore, ModEmberCore,
}

/// <summary>What F / right click does with the item.</summary>
public enum ItemUse { None, Eat, Bandage, Weapon, Ammo, Throw, Wear, Mod }

/// <summary>The five armour slots of the character (Kopf, Oberkörper, Hände, Beine, Füße).</summary>
public enum WearSlot { None, Head, Chest, Hands, Legs, Feet }

public class ItemData
{
    public ItemId id;
    public string name;
    public string description;
    public string model;         // Resources/Environment/<model>, held in the hand and rendered as the icon
    public int maxStack = 16;
    public Color accent = Color.white;
    public ItemUse use;

    // How the model sits in the right fist (local to CowboyAnimator.HandSocket, in metres).
    public Vector3 holdPosition = new Vector3(0f, -0.06f, 0f);
    public Quaternion holdRotation = Quaternion.identity;
    public float holdScale = 1.1f;
    public float iconYaw = 200f;   // turn of the model in its hotbar icon

    // Healing / food effects
    public float heal;           // health restored over healSeconds
    public float healSeconds = 2.5f;
    public float stamina;        // stamina restored instantly
    public float boostSeconds;   // seconds without stamina cost

    // Weapons
    public ItemId ammo;                 // consumed one per shot
    public bool automatic;              // keeps firing while the button is held
    public float fireInterval = 0.2f;
    public float damage = 20f;
    public Color boltColor = new Color(0.35f, 1f, 0.42f);
    public float boltSpeed = 42f;
    public Vector3 muzzle;              // in the model's space
    public bool twoHanded;              // shouldered with both hands (AimRifle clip)
    /// <summary>Two-handed guns: where the left fist closes around the gun (model space).</summary>
    public Vector3 supportGrip;
    // Mythic weapons
    public bool mythic;                 // rarest tier: own colour, glowing slot, banner when found
    public int pellets = 1;             // bolts per shot, fanned out
    public float spread;                // degrees between neighbouring pellets
    public int pierce;                  // enemies a bolt flies through
    public int charges;                 // > 0: no ammo, a drum that refills itself
    public float chargeSeconds = 1f;    // per charge
    /// <summary>Eat clip, but it is drunk (gulps instead of crunches).</summary>
    public bool drink;
    /// <summary>Crafting material, no use yet.</summary>
    public bool material;

    // Clothing and armour
    public WearSlot wearSlot;
    public string wearModel;            // the "Wear_<name>" mesh of the cowboy that shows it
    public int armor;                   // each point takes 2 % off incoming damage
    public string perk;                 // the piece's extra, shown in the tooltip
    public float jumpBonus;             // + share of jump height
    public bool noFallDamage;
    public float damageBonus;           // + share of weapon damage
    public float runCostFactor = 1f;    // stamina cost of running
    public bool headLamp;
    /// <summary>Part of the Sternfahrer set: rarer, blue-violet rim.</summary>
    public bool rare;

    /// <summary>Loot tier of armour and mods (guns roll their own, see WeaponState).</summary>
    public Rarity rarity;
    /// <summary>Name of a legendary copy of this gun.</summary>
    public string legendaryName;

    // Weapon mods
    public ModSlot modSlot;
    public float modDamage, modRate, modSpeed, modAmmoSave, modCrit, modBurn;
    public float modPelletDamage = 1f, modSpread = 1f;
    public int modPellets, modPierce;

    public bool Edible => use == ItemUse.Eat;
    /// <summary>Spare part for the ship quest.</summary>
    public bool shipPart;

    public string UseHint => use switch
    {
        ItemUse.Eat => drink ? "F trinken" : "F essen",
        ItemUse.Throw => "Maus zielen · Linksklick werfen",
        ItemUse.Bandage => "F anlegen",
        ItemUse.Weapon => automatic ? "Maus zielen · Linksklick halten" : "Maus zielen · Linksklick schießen",
        ItemUse.Ammo => "Wird beim Schießen verbraucht",
        ItemUse.Wear => "Rechtsklick: anziehen",
        ItemUse.Mod => "Waffe im Inventar anklicken und den Mod in den Slot ziehen",
        _ => shipPart ? "Zum Schiff bringen" : material ? "Material · wird später gebraucht" : "",
    };
}

public static class Items
{
    static readonly Dictionary<ItemId, ItemData> all = new Dictionary<ItemId, ItemData>
    {
        [ItemId.RedMushroom] = new ItemData
        {
            id = ItemId.RedMushroom,
            name = "Rotkappe",
            description = "Heilt 15 Leben",
            model = "item_mushroom_red",
            accent = new Color(1f, 0.42f, 0.36f),
            use = ItemUse.Eat,
            heal = 15f,
        },
        [ItemId.GlowMushroom] = new ItemData
        {
            id = ItemId.GlowMushroom,
            name = "Leuchtpilz",
            description = "+40 Ausdauer · 12 s unermüdlich",
            model = "item_mushroom_glow",
            accent = new Color(0.4f, 0.95f, 1f),
            use = ItemUse.Eat,
            stamina = 40f,
            boostSeconds = 12f,
        },
        [ItemId.Bandage] = new ItemData
        {
            id = ItemId.Bandage,
            name = "Verband",
            description = "Heilt 35 Leben über 4 s",
            model = "item_bandage",
            maxStack = 8,
            accent = new Color(0.96f, 0.93f, 0.86f),
            use = ItemUse.Bandage,
            holdPosition = new Vector3(0f, -0.05f, 0.01f),
            holdScale = 1f,
            heal = 35f,
            healSeconds = 4f,
        },
        [ItemId.LaserPistol] = new ItemData
        {
            id = ItemId.LaserPistol,
            name = "Laserpistole",
            description = "Graue Strahlenwaffe, verschießt grüne Laser · ein Schuss pro Klick",
            model = "item_pistol",
            maxStack = 1,
            accent = new Color(0.45f, 1f, 0.5f),
            use = ItemUse.Weapon,
            // Socket axes match the body in the rest pose: barrel forward (+Z), grip down along the fingers.
            // While aiming, PlayerWeapon turns the gun onto the aim line.
            holdPosition = new Vector3(0f, -0.012f, 0.012f),
            holdScale = 1f,
            iconYaw = 70f,
            legendaryName = "Kometenschweif",
            ammo = ItemId.PistolAmmo,
            fireInterval = 0.14f,
            damage = 20f,
            muzzle = new Vector3(0f, 0.035f, 0.205f),
        },
        [ItemId.LaserRifle] = new ItemData
        {
            id = ItemId.LaserRifle,
            name = "Lasergewehr",
            description = "Automatisches Strahlengewehr, verschießt blaue Laser",
            model = "item_rifle",
            maxStack = 1,
            accent = new Color(0.4f, 0.7f, 1f),
            use = ItemUse.Weapon,
            holdPosition = new Vector3(0f, -0.012f, 0.012f),
            holdScale = 1f,
            iconYaw = 70f,
            legendaryName = "Sturmbringer",
            ammo = ItemId.RifleAmmo,
            automatic = true,
            fireInterval = 0.12f,
            damage = 15f,
            boltColor = new Color(0.35f, 0.65f, 1f),
            boltSpeed = 55f,
            muzzle = new Vector3(0f, 0.045f, 0.655f),
            twoHanded = true,
            holdRotation = Quaternion.Euler(58f, 0f, 0f),   // carried barrel down while not aiming
            supportGrip = new Vector3(0f, -0.012f, 0.315f),   // taped foregrip
        },
        [ItemId.MythicRifle] = new ItemData
        {
            id = ItemId.MythicRifle,
            name = "Sirenengesang",
            description = "Mythisches Piratengewehr · fächert 5 Strahlen, durchschlägt Gegner",
            model = "item_mythic_rifle",
            maxStack = 1,
            accent = new Color(0.25f, 1f, 0.85f),
            use = ItemUse.Weapon,
            holdPosition = new Vector3(0f, -0.012f, 0.012f),
            holdScale = 1f,
            iconYaw = 70f,
            ammo = ItemId.None,
            automatic = false,
            fireInterval = 0.5f,
            damage = 22f,
            boltColor = new Color(0.25f, 1f, 0.85f),
            boltSpeed = 44f,
            muzzle = new Vector3(0f, 0.045f, 0.76f),
            rarity = Rarity.Mythic,
            twoHanded = true,
            holdRotation = Quaternion.Euler(58f, 0f, 0f),
            supportGrip = new Vector3(0f, -0.01f, 0.33f),   // leather-wrapped forestock under the kraken
            mythic = true,
            pellets = 5,
            spread = 6.5f,
            pierce = 1,
            charges = 6,
            chargeSeconds = 0.9f,
        },
        [ItemId.Scrap] = new ItemData
        {
            id = ItemId.Scrap,
            name = "Schrott",
            description = "Verbogene Bleche, Zahnräder, Schrauben und Draht",
            model = "item_scrap",
            maxStack = 40,
            accent = new Color(0.78f, 0.66f, 0.45f),
            material = true,
            holdPosition = new Vector3(0f, -0.05f, 0.02f),
            holdScale = 0.9f,
            iconYaw = 210f,
        },
        [ItemId.Snack] = new ItemData
        {
            id = ItemId.Snack,
            name = "Kosmo-Riegel",
            description = "Ein Snack für unterwegs · heilt 8 Leben",
            model = "item_snack",
            accent = new Color(1f, 0.62f, 0.25f),
            use = ItemUse.Eat,
            holdPosition = new Vector3(0f, -0.07f, 0f),
            holdScale = 1f,
            heal = 8f,
            healSeconds = 1.5f,
        },
        [ItemId.EnergyDrink] = new ItemData
        {
            id = ItemId.EnergyDrink,
            name = "Energy Drink",
            description = "Prickelt in der Nase · +25 Ausdauer",
            model = "item_energy_drink",
            accent = new Color(0.55f, 1f, 0.3f),
            use = ItemUse.Eat,
            drink = true,
            holdPosition = new Vector3(0f, -0.075f, 0f),
            holdScale = 1f,
            stamina = 25f,
        },
        [ItemId.Grenade] = new ItemData
        {
            id = ItemId.Grenade,
            name = "Granate",
            description = "Selbstgebaute Lasergranate · explodiert nach 2 s und trifft alles im Umkreis von 4 m",
            model = "item_grenade",
            maxStack = 8,
            accent = new Color(1f, 0.45f, 0.25f),
            use = ItemUse.Throw,
            holdPosition = new Vector3(0f, -0.07f, 0.005f),
            holdScale = 1f,
            damage = 75f,
        },
        [ItemId.PistolAmmo] = new ItemData
        {
            id = ItemId.PistolAmmo,
            name = "Pistolenmunition",
            description = "Grüne Energiezellen für die Laserpistole · 1 Schuss pro Zelle",
            model = "item_ammo_pistol",
            maxStack = 60,
            accent = new Color(0.45f, 1f, 0.5f),
            use = ItemUse.Ammo,
            holdScale = 1f,
            iconYaw = 210f,
        },
        [ItemId.RifleAmmo] = new ItemData
        {
            id = ItemId.RifleAmmo,
            name = "Gewehrmunition",
            description = "Blaue Energieladungen für das Lasergewehr · 1 Schuss pro Ladung",
            model = "item_ammo_rifle",
            maxStack = 90,
            accent = new Color(0.4f, 0.7f, 1f),
            use = ItemUse.Ammo,
            holdScale = 1f,
            iconYaw = 210f,
        },
    };

    static ItemData Part(ItemId id, string name, string description, string model, Color accent, float iconYaw) => new ItemData
    {
        id = id, name = name, description = description, model = model, maxStack = 1, accent = accent,
        shipPart = true, holdScale = 0.9f, holdPosition = new Vector3(0f, -0.08f, 0.02f), iconYaw = iconYaw,
    };

    // Static fields initialise in this order: the colour must exist before AddWear runs.
    public static readonly Color RareColor = Rarities.Color(Rarity.Rare);
    static readonly bool partsAdded = AddParts();
    static readonly bool wearAdded = AddWear();
    static readonly bool modsAdded = AddMods();

    static ItemData Mod(ItemId id, ModSlot slot, Rarity rarity, string name, string description, string model) => new ItemData
    {
        id = id, name = name, description = description, model = "item_mod_" + model, maxStack = 5, accent = Rarities.Color(rarity),
        use = ItemUse.Mod, modSlot = slot, rarity = rarity, holdScale = 1.1f, holdPosition = new Vector3(0f, -0.06f, 0.01f), iconYaw = 210f,
    };

    static bool AddMods()
    {
        all[ItemId.ModFocusBarrel] = Mod(ItemId.ModFocusBarrel, ModSlot.Barrel, Rarity.Uncommon, "Fokuslauf",
            "Schwerer Lauf mit Kühlrippen und grüner Fokuslinse", "focus_barrel");
        all[ItemId.ModFocusBarrel].modDamage = 0.2f;
        all[ItemId.ModSplitBarrel] = Mod(ItemId.ModSplitBarrel, ModSlot.Barrel, Rarity.Rare, "Splitterlauf",
            "Drei gebündelte Läufe – jeder Schuss fächert auf", "split_barrel");
        all[ItemId.ModSplitBarrel].modPellets = 2;
        all[ItemId.ModSplitBarrel].modPelletDamage = 0.55f;
        all[ItemId.ModPrecisionScope] = Mod(ItemId.ModPrecisionScope, ModSlot.Optic, Rarity.Common, "Präzisionsvisier",
            "Langes Zielfernrohr mit blauen Linsen", "precision_scope");
        all[ItemId.ModPrecisionScope].modSpread = 0.4f;
        all[ItemId.ModPrecisionScope].modSpeed = 0.3f;
        all[ItemId.ModBountySight] = Mod(ItemId.ModBountySight, ModSlot.Optic, Rarity.Epic, "Kopfgeldvisier",
            "Leuchtpunktvisier mit Goldrand und Steckbrief", "bounty_sight");
        all[ItemId.ModBountySight].modCrit = 0.18f;
        all[ItemId.ModQuickCell] = Mod(ItemId.ModQuickCell, ModSlot.Cell, Rarity.Rare, "Schnellladezelle",
            "Gelbe Hochstromzelle mit Blitzzeichen", "quick_cell");
        all[ItemId.ModQuickCell].modRate = 0.25f;
        all[ItemId.ModSaverCell] = Mod(ItemId.ModSaverCell, ModSlot.Cell, Rarity.Uncommon, "Sparzelle",
            "Sparsame Kapselzelle mit grüner Ladeanzeige", "saver_cell");
        all[ItemId.ModSaverCell].modAmmoSave = 0.35f;
        all[ItemId.ModPierceCore] = Mod(ItemId.ModPierceCore, ModSlot.Core, Rarity.Epic, "Durchschlagkern",
            "Violetter Kristalldorn in einer Messinghalterung", "pierce_core");
        all[ItemId.ModPierceCore].modPierce = 1;
        all[ItemId.ModEmberCore] = Mod(ItemId.ModEmberCore, ModSlot.Core, Rarity.Legendary, "Glutkern",
            "Glühende Kugel in einem Kardanring", "ember_core");
        all[ItemId.ModEmberCore].modBurn = 0.4f;
        return true;
    }

    static ItemData Wear(ItemId id, WearSlot slot, string name, string description, string model, int armor, Color accent,
                         string perk = null, bool rare = false) => new ItemData
    {
        id = id, name = name, description = description, model = "item_wear_" + model.ToLowerInvariant(), wearModel = model,
        maxStack = 1, accent = accent, use = ItemUse.Wear, wearSlot = slot, armor = armor, perk = perk, rare = rare,
        rarity = rare ? Rarity.Rare : Rarity.Common,
        holdScale = 0.95f, holdPosition = new Vector3(0f, -0.09f, 0.02f), iconYaw = 200f,
    };

    static bool AddWear()
    {
        Color leather = new Color(0.86f, 0.62f, 0.38f);
        all[ItemId.CowboyHat] = Wear(ItemId.CowboyHat, WearSlot.Head, "Cowboyhut",
            "Breitkrempiger Lederhut mit Leuchtband und Schutzbrille", "Hat", 1, leather);
        all[ItemId.Duster] = Wear(ItemId.Duster, WearSlot.Chest, "Staubmantel",
            "Langer Ledermantel, hält Sand, Funken und Steinsplitter ab", "Duster", 3, leather);
        all[ItemId.LeatherGloves] = Wear(ItemId.LeatherGloves, WearSlot.Hands, "Lederhandschuhe",
            "Abgewetzte Stulpenhandschuhe für einen sicheren Griff", "Gloves", 1, leather);
        all[ItemId.Trousers] = Wear(ItemId.Trousers, WearSlot.Legs, "Reiterhose",
            "Robuste Hose mit Gürtel und goldener Schnalle", "Trousers", 2, new Color(0.55f, 0.65f, 0.9f));
        all[ItemId.CowboyBoots] = Wear(ItemId.CowboyBoots, WearSlot.Feet, "Sporenstiefel",
            "Spitze Cowboystiefel mit klirrenden Sporen", "Boots", 1, leather);

        all[ItemId.StarHelmet] = Wear(ItemId.StarHelmet, WearSlot.Head, "Sternfahrer-Helm",
            "Raumhelm mit Goldvisier, Funkantenne und Stirnlampe", "StarHelmet", 4, RareColor, "Stirnlampe: leuchtet im Dunkeln", true);
        all[ItemId.StarHelmet].headLamp = true;
        all[ItemId.PlateVest] = Wear(ItemId.PlateVest, WearSlot.Chest, "Kometenpanzer",
            "Stahlharnisch mit Schulterplatten, Energiezelle und Sheriffstern", "PlateVest", 7, RareColor, null, true);
        all[ItemId.PowerGloves] = Wear(ItemId.PowerGloves, WearSlot.Hands, "Energiehandschuhe",
            "Gepanzerte Handschuhe mit leuchtenden Knöcheln", "PowerGloves", 2, RareColor, "+15 % Waffenschaden", true);
        all[ItemId.PowerGloves].damageBonus = 0.15f;
        all[ItemId.ServoLegs] = Wear(ItemId.ServoLegs, WearSlot.Legs, "Servo-Beinschienen",
            "Panzerhose mit Kniekappen und Servo-Kolben", "ArmorLegs", 4, RareColor, "Rennen kostet 30 % weniger Ausdauer", true);
        all[ItemId.ServoLegs].runCostFactor = 0.7f;
        all[ItemId.RocketBoots] = Wear(ItemId.RocketBoots, WearSlot.Feet, "Raketenstiefel",
            "Stiefel mit Schubdüsen an den Fersen", "RocketBoots", 2, RareColor, "Höhere Sprünge, kein Fallschaden", true);
        all[ItemId.RocketBoots].jumpBonus = 0.5f;
        all[ItemId.RocketBoots].noFallDamage = true;
        return true;
    }

    /// <summary>The five pieces of the Sternfahrer set.</summary>
    public static readonly ItemId[] StarSet = { ItemId.StarHelmet, ItemId.PlateVest, ItemId.PowerGloves, ItemId.ServoLegs, ItemId.RocketBoots };

    public static string SlotName(WearSlot s) => s switch
    {
        WearSlot.Head => "Kopf",
        WearSlot.Chest => "Oberkörper",
        WearSlot.Hands => "Hände",
        WearSlot.Legs => "Beine",
        WearSlot.Feet => "Füße",
        _ => "",
    };

    static bool AddParts()
    {
        all[ItemId.ShipCore] = Part(ItemId.ShipCore, "Energiekern", "Schiffsteil · versorgt das Schiff mit Strom", "part_core", new Color(0.35f, 0.93f, 1f), 30f);
        all[ItemId.ShipCoil] = Part(ItemId.ShipCoil, "Antriebsspule", "Schiffsteil · gehört ins rechte Triebwerk", "part_coil", new Color(1f, 0.62f, 0.3f), 30f);
        all[ItemId.ShipNav] = Part(ItemId.ShipNav, "Navigationsmodul", "Schiffsteil · sitzt vorne auf der Nase", "part_nav", new Color(0.45f, 1f, 0.55f), 200f);
        all[ItemId.ShipPlate] = Part(ItemId.ShipPlate, "Hüllenplatte", "Schiffsteil · flickt das Loch im Rumpf", "part_plate", new Color(0.7f, 0.78f, 0.9f), 200f);
        return true;
    }

    public static ItemData Get(ItemId id) => all.TryGetValue(id, out var d) ? d : null;

    /// <summary>Puts the item's model into a hand socket using its hold pose; returns the model.</summary>
    public static GameObject AttachToHand(ItemId id, Transform socket)
    {
        var data = Get(id);
        if (data == null || socket == null) return null;
        var go = Fx.SpawnModel(data.model, socket);
        if (go == null) return null;
        // Bones may carry import scale: keep the item at its real size.
        float s = socket.lossyScale.x;
        go.transform.localScale = Vector3.one * (data.holdScale / s);
        go.transform.localPosition = data.holdPosition / s;
        go.transform.localRotation = data.holdRotation;
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.gameObject.layer = socket.gameObject.layer;
        return go;
    }
}
