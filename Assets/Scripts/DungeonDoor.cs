using UnityEngine;

// E at the cave mouth on the meadow (in) or at the foot of the stairs in the cave (out).
public class DungeonDoor : Interactable
{
    public Dungeon dungeon;
    public bool inner;
    public Vector3 prompt;

    public override bool Available => dungeon != null && !Dungeon.Busy && Dungeon.PlayerInside == inner && !(inner && Dungeon.BossFight);
    public override float ExtraReach => inner ? 0.9f : 1.5f;
    public override Vector3 PromptAnchor => inner ? transform.position + Vector3.up * 2.1f : prompt;

    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        blocked = false;
        return inner ? "Höhle verlassen" : "Piratenhöhle betreten";
    }

    public override bool Use(PlayerInteraction who)
    {
        if (dungeon == null) return false;
        dungeon.UseDoor();
        return true;
    }
}