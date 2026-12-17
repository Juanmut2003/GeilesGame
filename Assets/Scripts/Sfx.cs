using System;
using UnityEngine;

// Small synthesized sound effects, so the game needs no audio files.
public static class Sfx
{
    const int Rate = 44100;
    static AudioSource source;
    static AudioClip pop, crunch, chime, tick, hurt, denied, whoosh;

    public static AudioClip Pop => pop ? pop : pop = Make("Pop", 0.16f, t =>
        Mathf.Sin(Phase(t, 380f, 980f, 0.16f)) * Mathf.Exp(-t * 26f) * 0.9f + Noise() * Mathf.Exp(-t * 120f) * 0.15f);

    public static AudioClip Crunch => crunch ? crunch : crunch = MakeFiltered("Crunch", 0.2f, 0.35f, t =>
    {
        float env = Burst(t, 0f, 45f) + 0.7f * Burst(t, 0.045f, 60f) + 0.5f * Burst(t, 0.095f, 70f);
        return Noise() * env;
    });

    public static AudioClip Chime => chime ? chime : chime = Make("Chime", 0.9f, t =>
    {
        float a = Mathf.Sin(2 * Mathf.PI * 880f * t) * Mathf.Exp(-t * 5f);
        float b = t > 0.08f ? Mathf.Sin(2 * Mathf.PI * 1318.5f * (t - 0.08f)) * Mathf.Exp(-(t - 0.08f) * 4.5f) : 0f;
        float c = t > 0.16f ? Mathf.Sin(2 * Mathf.PI * 1760f * (t - 0.16f)) * Mathf.Exp(-(t - 0.16f) * 5f) * 0.6f : 0f;
        return (a + b + c) * 0.32f;
    });

    public static AudioClip Tick => tick ? tick : tick = Make("Tick", 0.05f, t =>
        Mathf.Sin(2 * Mathf.PI * 2100f * t) * Mathf.Exp(-t * 110f) * 0.5f);

    public static AudioClip Hurt => hurt ? hurt : hurt = Make("Hurt", 0.28f, t =>
        Mathf.Sin(Phase(t, 190f, 70f, 0.28f)) * Mathf.Exp(-t * 11f) * 0.9f + Noise() * Mathf.Exp(-t * 40f) * 0.25f);

    public static AudioClip Denied => denied ? denied : denied = Make("Denied", 0.22f, t =>
    {
        float f = t < 0.1f ? 330f : 247f;
        float env = t < 0.1f ? Mathf.Exp(-t * 18f) : Mathf.Exp(-(t - 0.1f) * 18f);
        return Mathf.Sign(Mathf.Sin(2 * Mathf.PI * f * t)) * env * 0.12f;
    });

    public static AudioClip Whoosh => whoosh ? whoosh : whoosh = MakeFiltered("Whoosh", 0.3f, 0.08f, t =>
        Noise() * Mathf.Sin(Mathf.PI * t / 0.3f) * 0.6f);

    static AudioClip laser, zap, creak, rummage, unwrap, found;

    /// <summary>"Pew": a bright square-ish sweep down with a fizzy tail.</summary>
    public static AudioClip Laser => laser ? laser : laser = Make("Laser", 0.2f, t =>
    {
        float ph = Phase(t, 1650f, 260f, 0.2f);
        float tone = Mathf.Sin(ph) * 0.6f + Mathf.Sin(ph * 2.01f) * 0.25f + Mathf.Sign(Mathf.Sin(ph)) * 0.12f;
        return (tone * Mathf.Exp(-t * 14f) + Noise() * Mathf.Exp(-t * 60f) * 0.2f) * 0.55f;
    });

    static AudioClip rifleShot, dryClick, doorHiss, explosion, gulp, clink;

    /// <summary>Grenade: a sharp crack and a long rumbling boom.</summary>
    public static AudioClip Explosion => explosion ? explosion : explosion = MakeFiltered("Explosion", 1.6f, 0.12f, t =>
        Noise() * (Mathf.Exp(-t * 3.2f) * 0.9f + Burst(t, 0f, 40f) * 0.6f) + Mathf.Sin(Phase(t, 75f, 28f, 1.2f)) * Mathf.Exp(-t * 2.6f) * 0.8f);

    /// <summary>A gulp from a can.</summary>
    public static AudioClip Gulp => gulp ? gulp : gulp = Make("Gulp", 0.22f, t =>
        Mathf.Sin(Phase(t, 260f, 120f, 0.22f)) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.22f)) * 0.55f + Noise() * Burst(t, 0.02f, 60f) * 0.15f);

    /// <summary>Small metal tink (grenade pin, bouncing grenade, dropped loot).</summary>
    public static AudioClip Clink => clink ? clink : clink = Make("Clink", 0.25f, t =>
        (Mathf.Sin(t * 2f * Mathf.PI * 2350f) * 0.6f + Mathf.Sin(t * 2f * Mathf.PI * 3720f) * 0.35f) * Mathf.Exp(-t * 22f) * 0.5f);

    /// <summary>Pneumatic door: a hiss of air and a soft clunk.</summary>
    public static AudioClip DoorHiss => doorHiss ? doorHiss : doorHiss = MakeFiltered("DoorHiss", 0.6f, 0.3f, t =>
        Noise() * Mathf.Exp(-t * 5f) * Mathf.Clamp01(t / 0.03f) * 0.5f + Mathf.Sin(Phase(t, 110f, 60f, 0.6f)) * Burst(t, 0.42f, 25f) * 0.6f);

    /// <summary>Rifle: shorter, deeper "thup" with a crackle, so fast fire doesn't get shrill.</summary>
    public static AudioClip RifleShot => rifleShot ? rifleShot : rifleShot = Make("RifleShot", 0.16f, t =>
    {
        float ph = Phase(t, 900f, 140f, 0.16f);
        float tone = Mathf.Sin(ph) * 0.55f + Mathf.Sign(Mathf.Sin(ph * 0.5f)) * 0.18f + Mathf.Sin(ph * 3.02f) * 0.12f;
        return (tone * Mathf.Exp(-t * 20f) + Noise() * Mathf.Exp(-t * 45f) * 0.35f) * 0.6f;
    });

    /// <summary>Empty gun: a dry metallic double click.</summary>
    public static AudioClip DryClick => dryClick ? dryClick : dryClick = Make("DryClick", 0.12f, t =>
        (Mathf.Sin(2 * Mathf.PI * 3200f * t) * 0.5f + Noise() * 0.5f) * (Burst(t, 0f, 160f) + Burst(t, 0.055f, 190f) * 0.7f) * 0.5f);

    public static AudioClip Zap => zap ? zap : zap = MakeFiltered("Zap", 0.14f, 0.5f, t =>
        (Noise() * 0.8f + Mathf.Sin(Phase(t, 900f, 200f, 0.14f)) * 0.5f) * Mathf.Exp(-t * 30f));

    public static AudioClip Creak => creak ? creak : creak = Make("Creak", 0.45f, t =>
    {
        float f = 140f + 60f * Mathf.Sin(t * 9f);
        float rasp = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * f * t)) * (0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * 31f * t));
        return rasp * Mathf.Sin(Mathf.PI * t / 0.45f) * 0.08f + Noise() * Burst(t, 0.36f, 40f) * 0.25f;
    });

    public static AudioClip Rummage => rummage ? rummage : rummage = MakeFiltered("Rummage", 0.5f, 0.22f, t =>
        Noise() * (Burst(t, 0f, 25f) + 0.8f * Burst(t, 0.12f, 30f) + 0.6f * Burst(t, 0.21f, 22f) + 0.9f * Burst(t, 0.34f, 28f)) * 0.7f);

    public static AudioClip Unwrap => unwrap ? unwrap : unwrap = MakeFiltered("Unwrap", 0.6f, 0.15f, t =>
        Noise() * Mathf.Sin(Mathf.PI * t / 0.6f) * (0.5f + 0.5f * Mathf.Sin(t * 60f)) * 0.5f);

    public static AudioClip Found => found ? found : found = Make("Found", 1.0f, t =>
    {
        float n1 = Mathf.Sin(2 * Mathf.PI * 523.25f * t) * Mathf.Exp(-t * 6f);
        float n2 = t > 0.09f ? Mathf.Sin(2 * Mathf.PI * 659.25f * (t - 0.09f)) * Mathf.Exp(-(t - 0.09f) * 6f) : 0f;
        float n3 = t > 0.18f ? Mathf.Sin(2 * Mathf.PI * 783.99f * (t - 0.18f)) * Mathf.Exp(-(t - 0.18f) * 5f) : 0f;
        float n4 = t > 0.27f ? Mathf.Sin(2 * Mathf.PI * 1046.5f * (t - 0.27f)) * Mathf.Exp(-(t - 0.27f) * 3.5f) : 0f;
        return (n1 + n2 + n3 + n4) * 0.25f;
    });

    static AudioClip rumble, growl, thud, crack, crumble;

    /// <summary>Ground breaking open: deep filtered noise with a slow wobble.</summary>
    public static AudioClip Rumble => rumble ? rumble : rumble = MakeFiltered("Rumble", 2.2f, 0.025f, t =>
        Noise() * (0.6f + 0.4f * Mathf.Sin(t * 13f)) * Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01((2.2f - t) / 0.8f) * 3.2f);

    /// <summary>Stone grinding groan.</summary>
    public static AudioClip Growl => growl ? growl : growl = Make("Growl", 0.9f, t =>
    {
        float f = 62f + 10f * Mathf.Sin(t * 5f) - 14f * t;
        float saw = Mathf.Repeat(f * t, 1f) * 2f - 1f;
        float grind = Noise() * (0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * 23f * t));
        float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.9f));
        return (saw * 0.45f + grind * 0.25f) * env * 0.6f;
    });

    public static AudioClip Thud => thud ? thud : thud = Make("Thud", 0.45f, t =>
        Mathf.Sin(Phase(t, 95f, 38f, 0.45f)) * Mathf.Exp(-t * 9f) * 0.95f + Noise() * Mathf.Exp(-t * 30f) * 0.35f);

    public static AudioClip Crack => crack ? crack : crack = MakeFiltered("Crack", 0.16f, 0.6f, t =>
        Noise() * (Burst(t, 0f, 55f) + 0.5f * Burst(t, 0.03f, 70f)) + Mathf.Sin(2 * Mathf.PI * 320f * t) * Mathf.Exp(-t * 40f) * 0.3f);

    public static AudioClip Crumble => crumble ? crumble : crumble = MakeFiltered("Crumble", 1.1f, 0.3f, t =>
    {
        float env = 0f;
        for (int k = 0; k < 9; k++) env += Burst(t, k * 0.1f + (k % 3) * 0.013f, 22f) * (1f - k * 0.08f);
        return Noise() * env * 0.55f + Mathf.Sin(Phase(t, 80f, 40f, 1.1f)) * Mathf.Exp(-t * 4f) * 0.4f;
    });

    static AudioClip siren, pirateShot, arr, roar, charge, gateGrind, fanfare, broadside, cloth;

    /// <summary>Putting on or taking off a piece of clothing: a soft rustle with a buckle click.</summary>
    public static AudioClip Cloth => cloth ? cloth : cloth = MakeFiltered("Cloth", 0.35f, 0.12f, t =>
        Noise() * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t / 0.3f)) * 0.55f + Mathf.Sin(t * 2f * Mathf.PI * 2400f) * Burst(t, 0.24f, 90f) * 0.25f);

    /// <summary>"Sirenengesang": a gliding, chorused song with a soft crack, rather than a pew.</summary>
    public static AudioClip Siren => siren ? siren : siren = Make("Siren", 0.62f, t =>
    {
        float glide = 1f + 0.18f * Mathf.Exp(-t * 7f);
        float a = Mathf.Sin(2 * Mathf.PI * 587.3f * glide * t + 2.2f * Mathf.Sin(2 * Mathf.PI * 6.5f * t));
        float b = Mathf.Sin(2 * Mathf.PI * 880f * glide * t + 1.6f * Mathf.Sin(2 * Mathf.PI * 7.1f * t)) * 0.6f;
        float c = Mathf.Sin(2 * Mathf.PI * 1174.7f * glide * t) * 0.3f * Mathf.Exp(-t * 4f);
        float voice = (a + b + c) * Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 4.2f) * 0.32f;
        float crack = Noise() * Mathf.Exp(-t * 55f) * 0.35f + Mathf.Sin(Phase(t, 700f, 180f, 0.3f)) * Mathf.Exp(-t * 18f) * 0.3f;
        return voice + crack;
    });

    /// <summary>Pirate blaster: a rough, lower "zap-pow".</summary>
    public static AudioClip PirateShot => pirateShot ? pirateShot : pirateShot = Make("PirateShot", 0.22f, t =>
    {
        float ph = Phase(t, 820f, 150f, 0.22f);
        float tone = Mathf.Sign(Mathf.Sin(ph)) * 0.35f + Mathf.Sin(ph * 1.5f) * 0.3f;
        return (tone * Mathf.Exp(-t * 15f) + Noise() * Mathf.Exp(-t * 35f) * 0.3f) * 0.45f;
    });

    /// <summary>A gruff pirate "Arr!": buzzy low voice through two vowel-ish formants.</summary>
    public static AudioClip Arr => arr ? arr : arr = MakeFiltered("Arr", 0.5f, 0.35f, t =>
    {
        float f = 120f + 25f * Mathf.Sin(t * 6f) - 30f * t;
        float saw = Mathf.Repeat(f * t, 1f) * 2f - 1f;
        float roll = 0.65f + 0.35f * Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 28f * t));   // rolled R
        float env = Mathf.Clamp01(t / 0.04f) * Mathf.Clamp01((0.5f - t) / 0.2f);
        return (saw * (0.7f + 0.3f * Mathf.Sin(2 * Mathf.PI * 700f * t)) * roll) * env * 0.5f;
    });

    /// <summary>The captain's furious bellow.</summary>
    public static AudioClip Roar => roar ? roar : roar = MakeFiltered("Roar", 1.3f, 0.3f, t =>
    {
        float f = 85f + 30f * Mathf.Sin(t * 3f) - 20f * t;
        float saw = Mathf.Repeat(f * t, 1f) * 2f - 1f;
        float env = Mathf.Clamp01(t / 0.1f) * Mathf.Clamp01((1.3f - t) / 0.5f);
        return (saw * 0.6f + Noise() * 0.35f) * (0.75f + 0.25f * Mathf.Sin(2 * Mathf.PI * 19f * t)) * env * 0.7f;
    });

    /// <summary>Charging whine (sniper sight, broadside wind-up).</summary>
    public static AudioClip Charge => charge ? charge : charge = Make("Charge", 1.05f, t =>
    {
        float tone = Mathf.Sin(Phase(t, 300f, 1500f, 1.05f)) * 0.5f + Mathf.Sin(Phase(t, 600f, 3000f, 1.05f)) * 0.15f;
        return tone * Mathf.Clamp01(t / 0.6f) * (0.8f + 0.2f * Mathf.Sin(t * 60f)) * 0.22f;
    });

    /// <summary>Iron bars grinding along stone.</summary>
    public static AudioClip GateGrind => gateGrind ? gateGrind : gateGrind = MakeFiltered("GateGrind", 1.4f, 0.12f, t =>
    {
        float ratchet = Burst(Mathf.Repeat(t, 0.11f), 0f, 70f);
        float env = Mathf.Clamp01(t / 0.1f) * Mathf.Clamp01((1.4f - t) / 0.3f);
        return (Noise() * (0.4f + 0.6f * ratchet) + Mathf.Sin(2 * Mathf.PI * 55f * t) * 0.3f) * env * 0.9f;
    });

    /// <summary>Big moment: a bright rising arpeggio over a low chord.</summary>
    public static AudioClip Fanfare => fanfare ? fanfare : fanfare = Make("Fanfare", 1.8f, t =>
    {
        float[] notes = { 392f, 523.25f, 659.25f, 783.99f, 1046.5f };
        float v = 0f;
        for (int i = 0; i < notes.Length; i++)
        {
            float s = i * 0.11f;
            if (t < s) continue;
            float u = t - s;
            v += (Mathf.Sin(2 * Mathf.PI * notes[i] * u) + 0.3f * Mathf.Sin(4 * Mathf.PI * notes[i] * u)) * Mathf.Exp(-u * (i == notes.Length - 1 ? 1.6f : 4f));
        }
        float pad = (Mathf.Sin(2 * Mathf.PI * 130.8f * t) + Mathf.Sin(2 * Mathf.PI * 196f * t)) * Mathf.Clamp01(t / 0.2f) * Mathf.Exp(-t * 1.2f) * 0.4f;
        return (v * 0.22f + pad * 0.3f);
    });

    /// <summary>Broadside: a cannon "boom" with a ringing tail.</summary>
    public static AudioClip Broadside => broadside ? broadside : broadside = MakeFiltered("Broadside", 1.0f, 0.2f, t =>
        Noise() * (Burst(t, 0f, 9f) * 0.9f + Burst(t, 0.06f, 14f) * 0.5f) + Mathf.Sin(Phase(t, 110f, 40f, 1.0f)) * Mathf.Exp(-t * 4f) * 0.9f);

    static AudioClip splash, hyperdrive, warpOut;
    static readonly AudioClip[] voice = new AudioClip[4];

    /// <summary>A small splash: a plop and fizzing water.</summary>
    public static AudioClip Splash => splash ? splash : splash = MakeFiltered("Splash", 0.5f, 0.3f, t =>
        Noise() * (Burst(t, 0f, 12f) * 0.7f + Burst(t, 0.05f, 7f) * 0.35f) + Mathf.Sin(Phase(t, 600f, 180f, 0.12f)) * Burst(t, 0f, 30f) * 0.5f);

    /// <summary>The jump drive spinning up: a rising whine over a deep rumble, ending in a boom.</summary>
    public static AudioClip Hyperdrive => hyperdrive ? hyperdrive : hyperdrive = Make("Hyperdrive", 3.6f, t =>
    {
        float up = Mathf.Clamp01(t / 2.8f);
        float whine = Mathf.Sin(Phase(t, 120f, 1500f, 3.6f)) * 0.22f * up * up;
        float hum = Mathf.Sin(2 * Mathf.PI * 55f * t + Mathf.Sin(t * 9f)) * 0.3f * Mathf.Clamp01(t / 0.4f);
        float boom = t > 2.9f ? Noise() * Mathf.Exp(-(t - 2.9f) * 4f) * 0.6f + Mathf.Sin(Phase(t - 2.9f, 90f, 30f, 0.7f)) * Mathf.Exp(-(t - 2.9f) * 3f) * 0.7f : 0f;
        return whine + hum * (1f - Mathf.Clamp01((t - 2.9f) * 3f)) + boom;
    });

    /// <summary>Dropping out of hyperspace: a falling sweep.</summary>
    public static AudioClip WarpOut => warpOut ? warpOut : warpOut = Make("WarpOut", 1.2f, t =>
        Mathf.Sin(Phase(t, 1400f, 90f, 1.2f)) * Mathf.Exp(-t * 2.2f) * 0.35f + Noise() * Mathf.Exp(-t * 5f) * 0.15f);

    /// <summary>One "syllable" of a character talking (four pitches, picked at random).</summary>
    public static AudioClip Voice(int k)
    {
        k = Mathf.Abs(k) % voice.Length;
        if (voice[k] != null) return voice[k];
        float f = 150f + k * 22f;
        return voice[k] = Make("Voice" + k, 0.09f, t =>
        {
            float ph = 2 * Mathf.PI * f * t * (1f + 0.6f * t);
            float tone = Mathf.Sin(ph) + 0.5f * Mathf.Sin(ph * 2f) + 0.25f * Mathf.Sin(ph * 3f);
            return tone * Mathf.Sin(Mathf.PI * t / 0.09f) * 0.16f;
        });
    }

    public static void Play(AudioClip clip, float volume = 1f)
    {
        if (source == null)
        {
            var listener = UnityEngine.Object.FindObjectOfType<AudioListener>();
            var host = listener != null ? listener.gameObject : new GameObject("Sfx");
            if (listener == null) host.AddComponent<AudioListener>();
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }
        source.PlayOneShot(clip, volume);
    }

    static float Phase(float t, float f0, float f1, float len)
    {
        // Integral of a linear frequency sweep.
        float k = (f1 - f0) / len;
        return 2 * Mathf.PI * (f0 * t + 0.5f * k * t * t);
    }

    static float Burst(float t, float start, float decay) => t < start ? 0f : Mathf.Exp(-(t - start) * decay);

    static readonly System.Random rng = new System.Random(5);
    static float Noise() => (float)rng.NextDouble() * 2f - 1f;

    static AudioClip Make(string name, float seconds, Func<float, float> wave)
    {
        int n = Mathf.CeilToInt(seconds * Rate);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float fade = Mathf.Clamp01((seconds - t) / 0.01f) * Mathf.Clamp01(t / 0.002f);
            data[i] = wave(t) * fade;
        }
        var clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static AudioClip MakeFiltered(string name, float seconds, float smoothing, Func<float, float> wave)
    {
        float y = 0f;
        return Make(name, seconds, t =>
        {
            y += (wave(t) - y) * smoothing;
            return y * 1.6f;
        });
    }
}
