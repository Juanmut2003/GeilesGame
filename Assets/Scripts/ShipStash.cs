using UnityEngine;

// The storage chest at the foot of the starboard bunk in the barracks: E opens the inventory with the chest's
// 24 slots next to the backpack (Inventory slots Size..Total-1). The lid swings open while the window is up.
public class ShipStash : Interactable
{
    Transform lid;
    Light glow;
    float open;

    public static ShipStash Create(Transform ship, Vector3 local, float yaw)
    {
        var go = new GameObject("ShipStash");
        go.transform.SetParent(ship, false);
        go.transform.localPosition = local;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        var s = go.AddComponent<ShipStash>();
        Fx.SpawnModel("ship_stash", go.transform);
        var lidModel = Fx.SpawnModel("ship_stash_lid", go.transform);
        if (lidModel != null)
        {
            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(go.transform, false);
            hinge.localPosition = new Vector3(0f, 0.38f, -0.16f);
            lidModel.transform.SetParent(hinge, false);
            lidModel.transform.localPosition = Vector3.zero;
            s.lid = hinge;
        }
        var box = go.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.2f, 0f);
        box.size = new Vector3(0.68f, 0.4f, 0.34f);

        s.glow = new GameObject("Glow").AddComponent<Light>();
        s.glow.transform.SetParent(go.transform, false);
        s.glow.transform.localPosition = new Vector3(0f, 0.55f, 0f);
        s.glow.type = LightType.Point;
        s.glow.color = new Color(1f, 0.85f, 0.5f);
        s.glow.range = 1.6f;
        s.glow.intensity = 0f;
        s.glow.shadows = LightShadows.None;
        s.glow.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        return s;
    }

    public override bool Available => ShipInterior.PlayerInside && !GameHUD.StashOpen;
    public override float ExtraReach => 0.55f;
    public override Vector3 PromptAnchor => transform.position + Vector3.up * 0.8f;

    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        blocked = false;
        return "Lagerkiste öffnen";
    }

    public override bool Use(PlayerInteraction who)
    {
        var hud = GameHUD.Instance;
        if (hud == null) return false;
        hud.OpenStash();
        return GameHUD.StashOpen;
    }

    void Update()
    {
        float target = GameHUD.StashOpen ? 1f : 0f;
        if (open == target) return;
        if (target > open && open == 0f) Sfx.Play(Sfx.Creak, 0.5f);
        open = Mathf.MoveTowards(open, target, Time.unscaledDeltaTime * (target > 0f ? 3.2f : 4.5f));
        float e = Mathf.SmoothStep(0f, 1f, open);
        // Overshoots a little as it flops open.
        float angle = -100f * e - 8f * Mathf.Sin(e * Mathf.PI) * (target > 0f ? 1f : 0f);
        if (lid != null) lid.localRotation = Quaternion.Euler(angle, 0f, 0f);
        glow.intensity = 1.2f * e;
        if (open == 0f) Sfx.Play(Sfx.Thud, 0.25f);
    }
}
