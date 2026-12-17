using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// A smuggler's crate that can be searched with E. Holds bandages, ammo, the laser pistol or the rifle;
// the lid swings open while the cowboy rummages, and the crate is restocked after a while.
public class LootCrate : Interactable
{
    public const float StandDistance = 0.66f;   // player root in front of the crate centre while searching
    public float restockSeconds = 240f;

    public Transform lid;

    /// <summary>The first crate ever searched always holds the pistol, so it can be tried right away.</summary>
    public static bool PistolFound { get; private set; }
    /// <summary>The rifle turns up by the third crate after the pistol at the latest.</summary>
    public static bool RifleFound { get; private set; }
    static int cratesSincePistol;

    readonly List<Inventory.Slot> contents = new List<Inventory.Slot>();
    bool rolled, opening;
    float lidAngle, lidTarget, highlight;
    Vector3 lidBaseScale;

    public override bool Available => !opening && (!rolled || contents.Count > 0);
    public override float ExtraReach => 0.45f;
    public override Vector3 PromptAnchor => transform.position + Vector3.up * 1.0f;
    public bool Leftovers => rolled && contents.Count > 0;

    /// <summary>Where the player stands to search and which way he faces.</summary>
    public Vector3 StandPoint => transform.position + transform.forward * StandDistance;
    public Quaternion StandFacing => Quaternion.LookRotation(-transform.forward);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        PistolFound = RifleFound = false;
        cratesSincePistol = 0;
    }



    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        blocked = false;
        return Leftovers ? "Kiste durchsuchen (Rest)" : "Kiste durchsuchen";
    }

    /// <summary>Lid opens; contents are decided the first time.</summary>
    public void BeginSearch()
    {
        opening = true;
        lidTarget = 1f;
        Sfx.Play(Sfx.Creak, 0.55f);
        if (!rolled) Roll();
    }

    /// <summary>Hands the contents over; whatever doesn't fit stays in the crate.</summary>
    public List<Inventory.Slot> TakeContents(Inventory inventory)
    {
        var taken = new List<Inventory.Slot>();
        for (int i = contents.Count - 1; i >= 0; i--)
        {
            var s = contents[i];
            int got = inventory.Add(s.id, s.count, s.gun);
            if (got > 0)
            {
                taken.Add(new Inventory.Slot { id = s.id, count = got, gun = s.gun });
                if (s.id == ItemId.LaserPistol) PistolFound = true;
                if (s.id == ItemId.LaserRifle) RifleFound = true;
            }
            s.count -= got;
            if (s.count <= 0) contents.RemoveAt(i);
            else contents[i] = s;
        }
        opening = false;
        if (contents.Count == 0) StartCoroutine(Restock());
        return taken;
    }

    public void CancelSearch() => opening = false;

    void Roll()
    {
        rolled = true;
        contents.Clear();
        if (!PistolFound && !AnyCrateHolds(ItemId.LaserPistol))
        {
            Put(ItemId.LaserPistol, 1);
            Put(ItemId.PistolAmmo, 15);
            return;
        }
        if (!RifleFound && !AnyCrateHolds(ItemId.LaserRifle) && (++cratesSincePistol >= 3 || Random.value < 0.25f))
        {
            Put(ItemId.LaserRifle, 1);
            Put(ItemId.RifleAmmo, 30);
            return;
        }
        // Usually one or two kinds of loot, ammo for the guns the player has the best odds.
        float r = Random.value;
        if (r < 0.26f) Put(ItemId.PistolAmmo, Random.Range(8, 17));
        else if (r < 0.46f) Put(ItemId.RifleAmmo, Random.Range(15, 31));
        else if (r < 0.6f) Put(ItemId.Bandage, Random.value < 0.55f ? 1 : 2);
        else if (r < 0.73f) Put(ItemId.Snack, Random.Range(1, 3));
        else if (r < 0.83f) Put(ItemId.EnergyDrink, Random.Range(1, 3));
        else if (r < 0.92f) Put(ItemId.Grenade, Random.Range(1, 3));
        else Put(ItemId.Scrap, Random.Range(2, 5));
        if (Random.value < 0.07f)   // now and then a gun of a random rarity
        {
            var id = Random.value < 0.55f ? ItemId.LaserPistol : ItemId.LaserRifle;
            contents.Add(new Inventory.Slot { id = id, count = 1, gun = WeaponState.Create(id, Rarities.Roll()) });
        }
        if (Random.value < 0.12f) Put(WeaponMods.Roll(), 1);
        if (Random.value < 0.07f)   // now and then a piece of the Sternfahrer armour
        {
            var wear = ItemDrop.RareWear();
            if (wear != ItemId.None) Put(wear, 1);
        }
        if (Random.value < 0.45f)
        {
            float e = Random.value;
            if (e < 0.25f) Put(ItemId.Bandage, 1);
            else if (e < 0.5f) Put(Random.value < 0.5f ? ItemId.PistolAmmo : ItemId.RifleAmmo, Random.Range(6, 13));
            else if (e < 0.75f) Put(Random.value < 0.6f ? ItemId.Snack : ItemId.EnergyDrink, 1);
            else Put(ItemId.Scrap, Random.Range(1, 4));
        }
    }

    void Put(ItemId id, int count)
    {
        if (Items.Get(id).use == ItemUse.Weapon)
        {
            contents.Add(new Inventory.Slot { id = id, count = 1, gun = WeaponState.Create(id, Rarity.Common) });
            return;
        }
        int i = contents.FindIndex(s => s.id == id);
        if (i >= 0) contents[i] = new Inventory.Slot { id = id, count = contents[i].count + count };
        else contents.Add(new Inventory.Slot { id = id, count = count });
    }

    public static bool AnyCrateHolds(ItemId id)
    {
        foreach (var i in All)
            if (i is LootCrate c && c.contents.Exists(s => s.id == id))
                return true;
        return false;
    }

    IEnumerator Restock()
    {
        yield return new WaitForSeconds(restockSeconds);
        var player = FindObjectOfType<PlayerController>();
        while (player != null && (player.transform.position - transform.position).sqrMagnitude < 100f)
            yield return new WaitForSeconds(3f);
        lidTarget = 0f;
        rolled = false;
    }

    void Update()
    {
        if (lid == null) return;
        if (lidBaseScale == Vector3.zero) lidBaseScale = lid.localScale;
        // Springy lid: fast swing up with a little bounce, slower close.
        float speed = lidTarget > lidAngle ? 2.6f : 1.4f;
        lidAngle = Mathf.MoveTowards(lidAngle, lidTarget, Time.deltaTime * speed);
        float eased = lidTarget > 0.5f ? EaseOutBack(lidAngle) : Mathf.SmoothStep(0f, 1f, lidAngle);
        lid.localRotation = Quaternion.Euler(-108f * eased, 0f, 0f);

        highlight = Mathf.MoveTowards(highlight, targeted && Available ? 1f : 0f, Time.deltaTime * 5f);
        lid.localScale = lidBaseScale * (1f + highlight * 0.025f * (1f + Mathf.Sin(Time.time * 7f)));
    }

    static float EaseOutBack(float t)
    {
        const float c1 = 1.9f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }
}
