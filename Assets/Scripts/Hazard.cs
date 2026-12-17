using UnityEngine;

// Trigger zone that hurts the player in ticks while they stand in it (e.g. the campfire).
public class Hazard : MonoBehaviour
{
    public float damagePerTick = 6f;
    public float tickInterval = 0.5f;

    float nextTick;

    public void Touch(PlayerStats stats)
    {
        if (Time.time < nextTick) return;
        nextTick = Time.time + tickInterval;
        stats.Damage(damagePerTick);
    }
}
