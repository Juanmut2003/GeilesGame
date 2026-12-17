using UnityEngine;
using UnityEngine.UI;

// The boss bar at the top of the screen while Käpt'n Eisenbart fights (red glow in his rage), pirate shouts
// floating over their heads, and Announce() for other systems' big messages.
public partial class GameHUD
{
    static readonly Color BossColor = new Color(0.25f, 1f, 0.85f);
    static readonly Color RageColor = new Color(1f, 0.32f, 0.22f);

    RectTransform bossRoot;
    CanvasGroup bossGroup;
    Image bossFill, bossTrail, bossGlow;
    Text bossName, bossSub;
    float bossTrailValue = 1f, bossShake;

    /// <summary>Banner message from outside the HUD (the cave, the boss fight).</summary>
    public void Announce(string message) => ShowDiscovery(message);

    void BuildBossBar()
    {
        const float w = 760f;
        Vector2 top = new Vector2(0.5f, 1f);
        bossRoot = NewRect("BossBar", root, top, top, new Vector2(0f, -150f), new Vector2(w, 70));
        bossGroup = bossRoot.gameObject.AddComponent<CanvasGroup>();
        bossGroup.alpha = 0f;
        bossGroup.blocksRaycasts = false;
        bossGlow = NewImage("Glow", bossRoot, UiSprites.Glow, new Color(BossColor.r, BossColor.g, BossColor.b, 0.18f), Center, Center, new Vector2(0, -14), new Vector2(w * 1.15f, 120), Image.Type.Simple);
        bossName = NewText("Name", bossRoot, "KÄPT'N EISENBART", 26, Color.white, TextAnchor.LowerCenter, top, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(w, 32));
        bossName.fontStyle = FontStyle.Bold;
        bossSub = NewText("Sub", bossRoot, "Herr der Piratenhöhle", 14, new Color(1f, 1f, 1f, 0.6f), TextAnchor.UpperCenter, top, new Vector2(0.5f, 1f), new Vector2(0, -32), new Vector2(w, 20));
        bossSub.fontStyle = FontStyle.Italic;
        var track = NewImage("Track", bossRoot, UiSprites.Rounded, new Color(0f, 0f, 0f, 0.7f), top, new Vector2(0.5f, 1f), new Vector2(0, -54), new Vector2(w, 20));
        var area = NewRect("Area", track.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(3, 3);
        area.offsetMax = new Vector2(-3, -3);
        bossTrail = FillImage("Trail", area, new Color(1f, 0.95f, 0.85f, 0.9f));
        bossFill = FillImage("Fill", area, BossColor);
        NewImage("Rim", track.rectTransform, UiSprites.Outline, new Color(1f, 0.82f, 0.38f, 0.5f), Center, Center, Vector2.zero, new Vector2(w, 20));
        // Half-way notch: that is where he loses his temper.
        NewImage("Notch", track.rectTransform, null, new Color(1f, 1f, 1f, 0.45f), Center, Center, Vector2.zero, new Vector2(2, 20));

        Pirate.Shout += OnPirateShout;
        Enemies.Hit += OnBossHit;
    }

    void OnPirateShout(Vector3 at, string text) => AddFloating(text, new Color(1f, 0.85f, 0.6f), 0f, at, 19);

    void OnBossHit(IEnemy e, float amount, Vector3 point)
    {
        if (e.IsBoss) bossShake = 1f;
    }

    void OnDestroyBossBar()
    {
        Pirate.Shout -= OnPirateShout;
        Enemies.Hit -= OnBossHit;
    }

    void UpdateBossBar(float dt)
    {
        var cap = Pirate.Captain;
        bool show = Dungeon.BossFight && cap != null && !ScreenOpen && !stats.IsDead;
        bossGroup.alpha = Mathf.MoveTowards(bossGroup.alpha, show ? 1f : 0f, dt * (show ? 3f : 1.5f));
        if (bossGroup.alpha <= 0f || cap == null) return;
        float v = cap.Alive ? cap.Health / cap.MaxHealth : 0f;
        if (v > bossTrailValue) bossTrailValue = v;
        else if (Time.time - cap.LastHitTime > 0.4f) bossTrailValue = Mathf.MoveTowards(bossTrailValue, v, dt * 0.35f);
        SetFill(bossFill, v);
        SetFill(bossTrail, bossTrailValue);
        Color c = cap.Enraged ? Color.Lerp(RageColor, new Color(1f, 0.6f, 0.3f), 0.5f + 0.5f * Mathf.Sin(Time.time * 6f)) : BossColor;
        bossFill.color = c;
        bossGlow.color = new Color(c.r, c.g, c.b, 0.14f + (cap.Enraged ? 0.1f * Mathf.Sin(Time.time * 6f) : 0f));
        bossSub.text = cap.Enraged ? "– tobt vor Wut –" : "Herr der Piratenhöhle";
        bossShake = Mathf.MoveTowards(bossShake, 0f, dt * 5f);
        bossRoot.anchoredPosition = new Vector2(Mathf.Sin(Time.time * 70f) * 4f * bossShake, -150f);
    }
}
