using System;
using System.Collections;
using UnityEngine;

// Health and stamina. Running and jumping spend stamina; falls and fire cost health.
public class PlayerStats : MonoBehaviour
{
    [Header("Health")]
    public float maxHealth = 100f;
    public float fallDamageSpeed = 10.5f;   // impact speed (m/s) above which landing hurts
    public float fallDamagePerSpeed = 7f;

    [Header("Stamina")]
    public float maxStamina = 100f;
    public float runCostPerSecond = 16f;
    public float jumpCost = 12f;
    public float regenPerSecond = 26f;
    public float regenDelay = 0.9f;
    public float exhaustedUntil = 0.3f;     // fraction of max needed to run again after running dry

    public float Health { get; private set; }
    public float Stamina { get; private set; }
    public bool Exhausted { get; private set; }
    public bool IsDead { get; private set; }
    public float BoostTime { get; private set; }
    public float BoostDuration { get; private set; }
    public bool Boosted => BoostTime > 0f;
    public float PendingHeal => healPool;
    public float DeathTime { get; private set; }

    public event Action<float> Damaged;
    public event Action StaminaDenied;
    public event Action Died;
    public event Action Respawned;

    public Vector3 respawnPoint = new Vector3(0, 0.05f, 0);

    float lastSpend = -10f;
    float healPool, healRate;
    Light boostLight;
    Transform model;

    void Awake()
    {
        Health = maxHealth;
        Stamina = maxStamina;
    }

    void Start()
    {
        model = transform.Find("Model");
        boostLight = new GameObject("BoostGlow").AddComponent<Light>();
        boostLight.transform.SetParent(transform, false);
        boostLight.transform.localPosition = new Vector3(0, 1.1f, 0);
        boostLight.type = LightType.Point;
        boostLight.color = new Color(0.35f, 0.95f, 1f);
        boostLight.range = 4f;
        boostLight.intensity = 0f;
        boostLight.shadows = LightShadows.None;
    }

    public bool CanRun => !IsDead && (Boosted || (!Exhausted && Stamina > 0f));

    Inventory inv;
    Inventory Inv => inv != null ? inv : inv = GetComponent<Inventory>();

    public void SpendRunning(float dt)
    {
        if (Boosted) return;
        float factor = Inv != null ? Inv.RunCostFactor : 1f;
        Stamina = Mathf.Max(0f, Stamina - runCostPerSecond * factor * dt);
        lastSpend = Time.time;
        if (Stamina <= 0f) Exhausted = true;
    }

    public bool TrySpend(float amount)
    {
        if (IsDead) return false;
        if (Boosted) return true;
        if (Exhausted || Stamina < amount * 0.5f)
        {
            StaminaDenied?.Invoke();
            return false;
        }
        Stamina = Mathf.Max(0f, Stamina - amount);
        lastSpend = Time.time;
        if (Stamina <= 0f) Exhausted = true;
        return true;
    }

    public void Damage(float amount)
    {
        if (IsDead || amount <= 0f) return;
        if (Inv != null) amount *= 1f - Inv.ArmorReduction;   // the armour takes its share
        Health = Mathf.Max(0f, Health - amount);
        healPool = 0f;
        Damaged?.Invoke(amount);
        Sfx.Play(Sfx.Hurt, 0.8f);
        if (Health <= 0f) StartCoroutine(Die());
    }

    public void OnLanded(float impactSpeed)
    {
        if (Inv != null && Inv.NoFallDamage)
        {
            if (impactSpeed > fallDamageSpeed) Fx.Burst(transform.position + Vector3.up * 0.1f, new Color(1f, 0.6f, 0.2f, 0.6f), new Color(1f, 0.9f, 0.6f, 0f), 14, 2.2f, 0.05f, 0f, 0.35f, 0.02f);
            return;   // the rocket boots brake the fall
        }
        if (impactSpeed > fallDamageSpeed)
            Damage(Mathf.Round((impactSpeed - fallDamageSpeed) * fallDamagePerSpeed));
    }

    public void HealOverTime(float amount, float seconds)
    {
        healPool += amount;
        healRate = Mathf.Max(healRate, healPool / Mathf.Max(0.1f, seconds));
    }

    public void RestoreStamina(float amount)
    {
        Stamina = Mathf.Min(maxStamina, Stamina + amount);
        if (Stamina >= maxStamina * exhaustedUntil) Exhausted = false;
    }

    public void AddBoost(float seconds)
    {
        BoostTime = Mathf.Min(BoostTime + seconds, 60f);
        BoostDuration = Mathf.Max(BoostTime, BoostDuration);
        Exhausted = false;
    }

    void Update()
    {
        float dt = Time.deltaTime;

        if (healPool > 0f && !IsDead)
        {
            float h = Mathf.Min(healPool, healRate * dt);
            healPool -= h;
            Health = Mathf.Min(maxHealth, Health + h);
            if (Health >= maxHealth) healPool = 0f;
        }
        if (healPool <= 0f) healRate = 0f;

        if (Boosted)
        {
            BoostTime = Mathf.Max(0f, BoostTime - dt);
            Stamina = Mathf.MoveTowards(Stamina, maxStamina, 120f * dt);
            if (!Boosted) BoostDuration = 0f;
        }
        else if (Time.time - lastSpend > regenDelay)
        {
            Stamina = Mathf.Min(maxStamina, Stamina + regenPerSecond * (Exhausted ? 0.75f : 1f) * dt);
        }
        if (Exhausted && Stamina >= maxStamina * exhaustedUntil) Exhausted = false;

        if (boostLight != null)
        {
            float target = Boosted ? 1.4f + 0.3f * Mathf.Sin(Time.time * 5f) : 0f;
            boostLight.intensity = Mathf.MoveTowards(boostLight.intensity, target, 4f * dt);
            boostLight.enabled = boostLight.intensity > 0.01f;
        }
    }

    IEnumerator Die()
    {
        IsDead = true;
        DeathTime = Time.time;
        healPool = 0f;
        Died?.Invoke();
        // Topple over backwards.
        for (float t = 0; t < 0.6f; t += Time.deltaTime)
        {
            if (model != null)
                model.localRotation = Quaternion.Euler(-85f * Mathf.SmoothStep(0, 1, t / 0.6f), 0, 0);
            yield return null;
        }
        yield return new WaitForSeconds(2.2f);

        var rb = GetComponent<Rigidbody>();
        rb.velocity = Vector3.zero;
        rb.position = respawnPoint;
        transform.position = respawnPoint;
        if (model != null) model.localRotation = Quaternion.identity;
        Health = maxHealth;
        Stamina = maxStamina;
        Exhausted = false;
        BoostTime = 0f;
        IsDead = false;
        Respawned?.Invoke();
    }

    void OnTriggerStay(Collider other)
    {
        var hazard = other.GetComponentInParent<Hazard>();
        if (hazard != null) hazard.Touch(this);
    }
}
