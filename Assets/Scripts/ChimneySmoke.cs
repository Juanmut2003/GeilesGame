using UnityEngine;

/// <summary>Grey puffs rising from Fenn's chimney (only while the player is near enough to see them).</summary>
public class ChimneySmoke : MonoBehaviour
{
    float next;
    Transform player;

    void Update()
    {
        if (Time.time < next) return;
        next = Time.time + Random.Range(0.3f, 0.5f);
        if (player == null)
        {
            var pc = FindObjectOfType<PlayerController>();
            if (pc == null) return;
            player = pc.transform;
        }
        if ((player.position - transform.position).sqrMagnitude > 45f * 45f) return;
        Fx.Burst(transform.position, new Color(0.55f, 0.55f, 0.57f, 1f), new Color(0.78f, 0.78f, 0.8f, 1f), 2, 0.3f, 0.2f, -0.12f, 3f, 0.1f);
    }
}
