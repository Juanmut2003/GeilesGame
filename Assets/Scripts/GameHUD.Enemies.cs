using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Health bars over hurt enemies, damage numbers where the laser hits, and a kill counter.
public partial class GameHUD
{
    static readonly Color EnemyColor = new Color(1f, 0.45f, 0.16f);

    class EnemyBar
    {
        public RectTransform rect;
        public CanvasGroup alpha;
        public Image fill, trail;
        public float trailValue = 1f, shown;
    }

    readonly Dictionary<IEnemy, EnemyBar> enemyBars = new Dictionary<IEnemy, EnemyBar>();
    RectTransform enemyBarRoot, killPanel;
    Text killText;
    float killPop;

    void BuildEnemyUi()
    {
        enemyBarRoot = NewRect("EnemyBars", root, Center, Center, Vector2.zero, Vector2.zero);
        enemyBarRoot.SetAsFirstSibling();

        killPanel = NewImage("Kills", root, UiSprites.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.6f), new Vector2(1, 1), new Vector2(1, 1),
                             new Vector2(MiniRight - MiniSize - 16f - 14f, MiniTop), new Vector2(230, 44)).rectTransform;
        var dot = NewImage("Core", killPanel, UiSprites.Circle, EnemyColor, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(16, 16), Image.Type.Simple);
        dot.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.5f);
        killText = NewText("Text", killPanel, "Gegner besiegt: 0", 17, Color.white, TextAnchor.MiddleLeft,
                           new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(40, 0), new Vector2(200, 30));
        killText.fontStyle = FontStyle.Bold;

        Enemies.Hit += OnEnemyHit;
        Enemies.Killed += OnEnemyKilled;
        BuildBossBar();
    }

    void OnDestroy()
    {
        Enemies.Hit -= OnEnemyHit;
        Enemies.Killed -= OnEnemyKilled;
        ShipQuest.Announce -= ShowDiscovery;
        Quests.Announce -= ShowDiscovery;
        OnDestroyShipUi();
        OnDestroyBossBar();
    }

    void OnEnemyHit(IEnemy e, float amount, Vector3 point)
    {
        AddFloating($"-{amount:0}", new Color(1f, 0.78f, 0.4f), 0f, point + Vector3.up * 0.2f, 22);
    }

    void OnEnemyKilled(IEnemy e, string word)
    {
        killText.text = $"Gegner besiegt: {Enemies.Kills}";
        killPop = 1f;
        AddFloating(word, EnemyColor, 20f, e.BarAnchor, 26);
    }

    EnemyBar NewEnemyBar()
    {
        var b = new EnemyBar();
        b.rect = NewRect("Bar", enemyBarRoot, Center, Center, Vector2.zero, new Vector2(96, 12));
        b.alpha = b.rect.gameObject.AddComponent<CanvasGroup>();
        b.alpha.alpha = 0f;
        NewImage("Track", b.rect, UiSprites.Rounded, new Color(0f, 0f, 0f, 0.65f), Center, Center, Vector2.zero, new Vector2(96, 12));
        var area = NewRect("Area", b.rect, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(2, 2);
        area.offsetMax = new Vector2(-2, -2);
        b.trail = FillImage("Trail", area, new Color(1f, 0.95f, 0.85f, 0.9f));
        b.fill = FillImage("Fill", area, EnemyColor);
        return b;
    }

    void UpdateEnemyUi(float dt)
    {
        killPop = Mathf.MoveTowards(killPop, 0f, dt * 3f);
        killPanel.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(killPop * Mathf.PI));
        killPanel.gameObject.SetActive(Enemies.Kills > 0 && !ScreenOpen);

        foreach (var g in Enemies.All)
        {
            bool want = g.Alive && !g.IsBoss && g.Health < g.MaxHealth && Time.time - g.LastHitTime < 6f;
            if (!enemyBars.TryGetValue(g, out var b))
            {
                if (!want) continue;
                enemyBars[g] = b = NewEnemyBar();
            }
            float v = g.Alive ? g.Health / g.MaxHealth : 0f;
            if (v > b.trailValue) b.trailValue = v;
            else if (Time.time - g.LastHitTime > 0.35f) b.trailValue = Mathf.MoveTowards(b.trailValue, v, dt * 0.8f);
            SetFill(b.fill, v);
            SetFill(b.trail, b.trailValue);
            b.shown = Mathf.MoveTowards(b.shown, want && !ScreenOpen ? 1f : 0f, dt * (want ? 8f : 2f));
            b.alpha.alpha = b.shown;
            if (b.shown > 0f)
                b.rect.anchoredPosition = WorldToCanvas(g.BarAnchor);
        }
    }
}
