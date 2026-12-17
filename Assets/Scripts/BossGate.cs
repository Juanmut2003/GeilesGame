using UnityEngine;

// The iron gate in front of Käpt'n Eisenbart's hall: E pulls it open (the bars sink into the floor). It slams shut
// behind the player when the boss fight starts and opens for good once the captain is beaten.
public class BossGate : Interactable
{
    Transform bars, player;
    Renderer[] renderers;
    bool hidden;
    Vector3 barsHome;
    BoxCollider block;
    float open, target;

    public bool IsOpen => open > 0.6f;

    public void Init(Transform barModel, Transform frameModel)
    {
        bars = barModel;
        if (bars != null) barsHome = bars.localPosition;
        var list = new System.Collections.Generic.List<Renderer>();
        if (bars != null) list.AddRange(bars.GetComponentsInChildren<Renderer>());
        if (frameModel != null) list.AddRange(frameModel.GetComponentsInChildren<Renderer>());
        renderers = list.ToArray();
        block = gameObject.AddComponent<BoxCollider>();
        block.center = new Vector3(0f, 1.6f, 0f);
        block.size = new Vector3(3.6f, 3.2f, 0.35f);
    }

    public override bool Available => target < 0.5f && !Dungeon.BossFight && !Dungeon.CaptainBeaten;
    public override float ExtraReach => 0.9f;
    public override Vector3 PromptAnchor => transform.position + Vector3.up * 2.2f + Vector3.back * 0.4f;

    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        blocked = false;
        return "Tor öffnen";
    }

    public override bool Use(PlayerInteraction who)
    {
        Open();
        return true;
    }

    public void Open()
    {
        if (target >= 1f) return;
        target = 1f;
        Sfx.Play(Sfx.GateGrind, 0.6f);
    }

    public void Close()
    {
        if (target <= 0f) return;
        target = 0f;
        Sfx.Play(Sfx.GateGrind, 0.7f);
    }

    void Update()
    {
        // The camera looks from the south: inside the hall the gate's beam would hide the player, so the
        // gate only casts its shadow while the player stands just north of it.
        if (player == null)
        {
            var pc = FindObjectOfType<PlayerController>();
            if (pc != null) player = pc.transform;
        }
        if (player != null && renderers != null)
        {
            Vector3 l = transform.InverseTransformPoint(player.position);
            bool hide = l.z > 0.1f && l.z < 6.5f && Mathf.Abs(l.x) < 5f;
            if (hide != hidden)
            {
                hidden = hide;
                foreach (var r in renderers)
                    if (r != null) r.shadowCastingMode = hide ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }
        if (open == target) return;
        open = Mathf.MoveTowards(open, target, Time.deltaTime / (target > 0f ? 1.3f : 0.6f));
        if (bars != null) bars.localPosition = barsHome + Vector3.down * 3.3f * Mathf.SmoothStep(0f, 1f, open);
        block.enabled = open < 0.6f;
        if (open == 0f)
        {
            Sfx.Play(Sfx.Thud, 0.6f);
            CameraFollow.Shake(0.12f, 0.25f);
        }
    }
}