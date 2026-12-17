using System.Collections;
using UnityEngine;

// Käpt'n Eisenbart's treasure chest in front of the throne: locked until he is beaten, then E throws the lid
// open and the loot jumps out.
public class TreasureChest : Interactable
{
    public Transform lid;
    bool unlocked, opened;
    float open;
    Light glow;

    static readonly (ItemId id, int count)[] Loot =
    {
        (ItemId.Grenade, 3), (ItemId.EnergyDrink, 2), (ItemId.Snack, 3), (ItemId.Bandage, 2),
        (ItemId.Scrap, 8), (ItemId.RifleAmmo, 40), (ItemId.PistolAmmo, 30),
    };

    public override bool Available => unlocked && !opened;
    public override float ExtraReach => 0.6f;
    public override Vector3 PromptAnchor => transform.position + Vector3.up * 1.15f;

    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        blocked = false;
        return "Schatztruhe öffnen";
    }

    void Awake()
    {
        glow = new GameObject("Glow").AddComponent<Light>();
        glow.transform.SetParent(transform, false);
        glow.transform.localPosition = new Vector3(0f, 1.1f, 0f);
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.82f, 0.4f);
        glow.range = 4f;
        glow.intensity = 0f;
        glow.shadows = LightShadows.None;
        glow.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
    }

    public void Unlock() => unlocked = true;

    public override bool Use(PlayerInteraction who)
    {
        if (!Available) return false;
        opened = true;
        StartCoroutine(Burst());
        return true;
    }

    IEnumerator Burst()
    {
        Sfx.Play(Sfx.Creak, 0.6f);
        yield return new WaitForSeconds(0.35f);
        Sfx.Play(Sfx.Found, 0.6f);
        Vector3 top = transform.position + Vector3.up * 0.7f;
        Fx.Burst(top, new Color(1f, 0.8f, 0.3f, 0.1f), new Color(1f, 1f, 0.8f, 0.2f), 40, 3.2f, 0.05f, -0.2f, 1.2f, 0.2f);
        Fx.Flash(top, new Color(1f, 0.8f, 0.35f), 6f, 6f, 0.4f);
        for (int i = 0; i < Loot.Length; i++)
        {
            float a = (i / (float)Loot.Length * 300f - 150f) * Mathf.Deg2Rad;
            Vector3 dir = transform.rotation * new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            ItemDrop.Spawn(Loot[i].id, Loot[i].count, top, transform.position + dir * Random.Range(1.2f, 1.9f));
            yield return new WaitForSeconds(0.08f);
        }
        // His own blaster, epic or legendary, and two mods.
        {
            var id = Random.value < 0.5f ? ItemId.LaserPistol : ItemId.LaserRifle;
            Vector3 dir = transform.rotation * Vector3.forward;
            ItemDrop.Spawn(id, 1, top, transform.position + dir * 3f, WeaponState.Create(id, Rarities.Roll(Rarity.Epic)));
            yield return new WaitForSeconds(0.12f);
            for (int k = 0; k < 2; k++)
            {
                Vector3 side = transform.rotation * new Vector3(k == 0 ? -0.8f : 0.8f, 0f, 0.6f).normalized;
                ItemDrop.Spawn(WeaponMods.Roll(), 1, top, transform.position + side * 2.2f);
                yield return new WaitForSeconds(0.1f);
            }
        }
        // Eisenbart's spoils: two pieces of Sternfahrer armour, straight ahead of the chest.
        for (int k = 0; k < 2; k++)
        {
            var wear = ItemDrop.RareWear();
            if (wear == ItemId.None) break;
            Vector3 dir = transform.rotation * new Vector3(k == 0 ? -0.35f : 0.35f, 0f, 1f).normalized;
            ItemDrop.Spawn(wear, 1, top, transform.position + dir * 2.3f);
            yield return new WaitForSeconds(0.12f);
        }
    }

    void Update()
    {
        if (unlocked && glow.intensity < 1f && !opened) glow.intensity = 0.6f + 0.3f * Mathf.Sin(Time.time * 3f);
        if (!opened) return;
        open = Mathf.MoveTowards(open, 1f, Time.deltaTime * 2.5f);
        float e = Mathf.SmoothStep(0f, 1f, open);
        if (lid != null) lid.localRotation = Quaternion.Euler(-112f * e - 10f * Mathf.Sin(e * Mathf.PI), 0f, 0f);
        glow.intensity = 1.8f * e;
    }
}