using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Blends ground locomotion (Idle/Walk/Run), air poses (JumpUp/Fall), the Land squat and the full-body Pickup/Search.
// Walk and Run share one gait phase that advances with distance travelled, so planted feet don't slide.
// Upper-body layers on top: Aim (pistol arm raised), AimRifle (rifle shouldered), Eat (right arm + head) and Bandage (both arms + head).
[RequireComponent(typeof(Animator))]
public class CowboyAnimator : MonoBehaviour
{
    // Distance per gait cycle; must match WALK_STRIDE / RUN_STRIDE in BlenderScripts/space_cowboy.py.
    public float walkStride = 1.1f;
    public float runStride = 2.0f;
    public float walkSpeed = 1.8f;
    public float runSpeed = 4.2f;
    public float speedSmoothing = 12f;
    public string clipPath = "Models/SpaceCowboy";

    public float Speed { get; set; }
    public bool Grounded { get; set; } = true;
    public float VerticalSpeed { get; set; }
    /// <summary>-1 plays the gait backwards (walking backwards while aiming).</summary>
    public float MoveSign { get; set; } = 1f;
    public bool Aiming { get; set; }
    /// <summary>Aim with the two-handed rifle pose instead of the one-handed pistol pose.</summary>
    public bool AimTwoHanded { get; set; }
    public bool Searching { get; set; }
    /// <summary>How far the pistol arm is raised (0..1).</summary>
    public float AimWeight { get; private set; }

    /// <summary>Empty transform in the right fist, upright in the rest pose: held items go here.</summary>
    public Transform HandSocket { get; private set; }
    /// <summary>Centre of the hole in the closed left fist; forward runs along the grip, up out of the back of the hand.</summary>
    public Transform LeftGrip { get; private set; }
    public Transform Head { get; private set; }
    public bool Ready => graph.IsValid();
    public float PickupLength => Length(Slot.Pickup);
    public float EatLength => eatPlayable.GetAnimationClip().length;
    public float BandageLength => bandagePlayable.GetAnimationClip().length;

    enum Slot { Idle, Walk, Run, JumpUp, Fall, Land, Pickup, Search, Count }

    static readonly HashSet<string> EatBones = new HashSet<string> { "UpperArm.R", "Forearm.R", "Hand.R", "Neck", "Head" };
    static readonly HashSet<string> AimBones = new HashSet<string> { "UpperArm.R", "Forearm.R", "Hand.R" };
    static readonly HashSet<string> RifleBones = new HashSet<string>
        { "Chest", "UpperArm.R", "Forearm.R", "Hand.R", "UpperArm.L", "Forearm.L", "Hand.L", "Neck", "Head" };
    static readonly HashSet<string> BandageBones = new HashSet<string>
        { "UpperArm.R", "Forearm.R", "Hand.R", "UpperArm.L", "Forearm.L", "Hand.L", "Neck", "Head" };

    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationLayerMixerPlayable layers;
    AnimationClipPlayable eatPlayable, aimPlayable, bandagePlayable, rifleAimPlayable;
    readonly AnimationClipPlayable[] playables = new AnimationClipPlayable[(int)Slot.Count];
    float phase, idleTime, airTime, landTime = 10f, landStrength;
    float pickupTime = 10f, eatTime = 10f, bandageTime = 10f, aimTime, searchWeight;
    float smoothedSpeed, airWeight, upWeight, twoHand;

    void Start()
    {
        var clips = Resources.LoadAll<AnimationClip>(clipPath)
            .Where(c => !c.name.StartsWith("__preview__"))
            .ToArray();
        var bones = GetComponentsInChildren<Transform>(true);
        Head = bones.FirstOrDefault(b => b.name == "Head");
        CreateHandSocket(bones);

        var animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        graph = PlayableGraph.Create("Cowboy");
        mixer = AnimationMixerPlayable.Create(graph, (int)Slot.Count);
        for (int i = 0; i < (int)Slot.Count; i++)
        {
            var playable = AnimationClipPlayable.Create(graph, Find(clips, ((Slot)i).ToString()));
            playable.SetSpeed(0);
            graph.Connect(playable, 0, mixer, i);
            playables[i] = playable;
        }

        aimPlayable = Layer(clips, "Aim");
        eatPlayable = Layer(clips, "Eat");
        bandagePlayable = Layer(clips, "Bandage");
        rifleAimPlayable = Layer(clips, "AimRifle");
        layers = AnimationLayerMixerPlayable.Create(graph, 5);
        graph.Connect(mixer, 0, layers, 0);
        graph.Connect(aimPlayable, 0, layers, 1);
        graph.Connect(eatPlayable, 0, layers, 2);
        graph.Connect(bandagePlayable, 0, layers, 3);
        graph.Connect(rifleAimPlayable, 0, layers, 4);
        layers.SetInputWeight(0, 1f);
        for (int i = 1; i < 5; i++) layers.SetInputWeight(i, 0f);
        layers.SetLayerMaskFromAvatarMask(1, BuildMask(bones, AimBones));
        layers.SetLayerMaskFromAvatarMask(2, BuildMask(bones, EatBones));
        layers.SetLayerMaskFromAvatarMask(3, BuildMask(bones, BandageBones));
        layers.SetLayerMaskFromAvatarMask(4, BuildMask(bones, RifleBones));

        var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
        output.SetSourcePlayable(layers);
        graph.Play();
    }

    AnimationClipPlayable Layer(AnimationClip[] clips, string name)
    {
        var p = AnimationClipPlayable.Create(graph, Find(clips, name));
        p.SetSpeed(0);
        return p;
    }

    static AnimationClip Find(AnimationClip[] clips, string name)
    {
        var clip = clips.FirstOrDefault(c => c.name.EndsWith("|" + name) || c.name == name);
        if (clip == null) Debug.LogError("Animation fehlt: " + name);
        return clip;
    }

    AvatarMask BuildMask(Transform[] bones, HashSet<string> active)
    {
        var mask = new AvatarMask { transformCount = bones.Length };
        int found = 0;
        for (int i = 0; i < bones.Length; i++)
        {
            bool on = active.Contains(bones[i].name);
            if (on) found++;
            mask.SetTransformPath(i, PathOf(bones[i]));
            mask.SetTransformActive(i, on);
        }
        if (found != active.Count) Debug.LogError($"Animationsmaske: nur {found} von {active.Count} Knochen gefunden");
        return mask;
    }

    string PathOf(Transform t)
    {
        if (t == transform) return "";
        string path = t.name;
        for (var p = t.parent; p != null && p != transform; p = p.parent)
            path = p.name + "/" + path;
        return path;
    }

    void CreateHandSocket(Transform[] bones)
    {
        var hand = bones.FirstOrDefault(b => b.name == "Hand.R");
        var forearm = bones.FirstOrDefault(b => b.name == "Forearm.R");
        HandSocket = new GameObject("ItemSocket").transform;
        if (hand == null || forearm == null)
        {
            Debug.LogError("Hand.R nicht gefunden");
            HandSocket.SetParent(transform, false);
            return;
        }
        // Still in the bind pose here: a few cm past the wrist along the forearm, upright in world space.
        Vector3 along = (hand.position - forearm.position).normalized;
        HandSocket.SetParent(hand, false);
        HandSocket.position = hand.position + along * 0.06f + transform.forward * 0.015f;
        HandSocket.rotation = transform.rotation;

        // The fists are modelled around a grip that leans back 16 degrees (space_cowboy.py, gloves).
        var handL = bones.FirstOrDefault(b => b.name == "Hand.L");
        if (handL == null) return;
        LeftGrip = new GameObject("LeftGrip").transform;
        LeftGrip.SetParent(handL, false);
        LeftGrip.position = handL.position + transform.rotation * new Vector3(-0.004f, -0.12f, 0.007f);
        Vector3 axis = transform.rotation * new Vector3(0f, -1f, -0.28f).normalized;
        LeftGrip.rotation = Quaternion.LookRotation(axis, -transform.right);
    }

    public void Land(float impactSpeed)
    {
        landTime = 0f;
        landStrength = Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(2f, 8f, impactSpeed));
        airWeight = 0f;
    }

    public void PlayPickup() => pickupTime = 0f;
    public void PlayEat() => eatTime = 0f;
    public void PlayBandage() => bandageTime = 0f;

    void Update()
    {
        if (!graph.IsValid()) return;
        float dt = Time.deltaTime;
        smoothedSpeed = Mathf.Lerp(smoothedSpeed, Speed, 1f - Mathf.Exp(-speedSmoothing * dt));
        float s = smoothedSpeed;

        float moveWeight = Mathf.Clamp01(s / walkSpeed);
        float runWeight = Mathf.Clamp01((s - walkSpeed) / (runSpeed - walkSpeed));

        if (!Grounded && airWeight == 0f) airTime = 0f;
        airWeight = Mathf.MoveTowards(airWeight, Grounded ? 0f : 1f, dt * (Grounded ? 8f : 14f));
        upWeight = Mathf.MoveTowards(upWeight, Mathf.Clamp01((VerticalSpeed + 0.5f) / 3f), dt * 6f);

        float landLength = Length(Slot.Land);
        landTime += dt;
        float landWeight = Grounded
            ? (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(landLength * 0.45f, landLength, landTime)))
              * landStrength * Mathf.Lerp(1f, 0.35f, moveWeight)
            : 0f;

        float pickupLength = Length(Slot.Pickup);
        pickupTime += dt;
        float pickupWeight = Mathf.Clamp01(pickupTime / 0.1f) * Mathf.Clamp01((pickupLength - pickupTime) / 0.12f);

        searchWeight = Mathf.MoveTowards(searchWeight, Searching ? 1f : 0f, dt / (Searching ? 0.22f : 0.3f));
        float searchW = Mathf.SmoothStep(0f, 1f, searchWeight) * (1f - pickupWeight);

        float rest = (1f - pickupWeight) * (1f - searchW);
        float ground = (1f - airWeight) * (1f - landWeight) * rest;
        SetWeight(Slot.Idle, ground * (1f - moveWeight));
        SetWeight(Slot.Walk, ground * moveWeight * (1f - runWeight));
        SetWeight(Slot.Run, ground * moveWeight * runWeight);
        SetWeight(Slot.JumpUp, airWeight * upWeight * rest);
        SetWeight(Slot.Fall, airWeight * (1f - upWeight) * rest);
        SetWeight(Slot.Land, (1f - airWeight) * landWeight * rest);
        SetWeight(Slot.Pickup, pickupWeight);
        SetWeight(Slot.Search, searchW);

        float eatLength = EatLength;
        eatTime += dt;
        layers.SetInputWeight(2, Mathf.Clamp01(eatTime / 0.12f) * Mathf.Clamp01((eatLength - eatTime) / 0.15f));
        eatPlayable.SetTime(Mathf.Min(eatTime, eatLength - 0.001f));

        float bandageLength = BandageLength;
        bandageTime += dt;
        layers.SetInputWeight(3, Mathf.Clamp01(bandageTime / 0.15f) * Mathf.Clamp01((bandageLength - bandageTime) / 0.2f));
        bandagePlayable.SetTime(Mathf.Min(bandageTime, bandageLength - 0.001f));

        AimWeight = Mathf.MoveTowards(AimWeight, Aiming ? 1f : 0f, dt / (Aiming ? 0.14f : 0.22f));
        // Switching guns while aimed crossfades between the one- and two-handed pose.
        twoHand = Mathf.MoveTowards(twoHand, AimTwoHanded ? 1f : 0f, dt / 0.15f);
        float aimW = Mathf.SmoothStep(0f, 1f, AimWeight);
        layers.SetInputWeight(1, aimW * (1f - twoHand));
        layers.SetInputWeight(4, aimW * twoHand);
        aimTime += dt;
        aimPlayable.SetTime(Mathf.Repeat(aimTime, aimPlayable.GetAnimationClip().length));
        rifleAimPlayable.SetTime(Mathf.Repeat(aimTime, rifleAimPlayable.GetAnimationClip().length));

        float stride = Mathf.Lerp(walkStride, runStride, runWeight);
        phase = Mathf.Repeat(phase + (MoveSign < 0f ? -1f : 1f) * s / stride * dt, 1f);
        idleTime += dt;
        airTime += dt;

        SetTime(Slot.Walk, phase * Length(Slot.Walk));
        SetTime(Slot.Run, phase * Length(Slot.Run));
        SetTime(Slot.Idle, Mathf.Repeat(idleTime, Length(Slot.Idle)));
        SetTime(Slot.JumpUp, Mathf.Repeat(airTime, Length(Slot.JumpUp)));
        SetTime(Slot.Fall, Mathf.Repeat(airTime, Length(Slot.Fall)));
        SetTime(Slot.Land, Mathf.Min(landTime, landLength - 0.001f));
        SetTime(Slot.Pickup, Mathf.Min(pickupTime, pickupLength - 0.001f));
        SetTime(Slot.Search, Mathf.Repeat(idleTime, Length(Slot.Search)));
    }

    float Length(Slot slot) => playables[(int)slot].GetAnimationClip().length;
    void SetWeight(Slot slot, float w) => mixer.SetInputWeight((int)slot, w);
    void SetTime(Slot slot, float t) => playables[(int)slot].SetTime(t);

    void OnDestroy()
    {
        if (graph.IsValid())
            graph.Destroy();
    }
}
