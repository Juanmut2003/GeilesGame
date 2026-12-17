using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One line of a conversation: text, then either the next line or a list of answers.</summary>
public class DialogNode
{
    public string text;
    public DialogNode next;
    public List<(string label, Func<DialogNode> pick)> choices;
    /// <summary>Runs when the line appears (hand over a reward, accept a quest).</summary>
    public Action onShow;
}

// Talking to characters: a box above the hotbar with the speaker's name, the line typed out letter by letter
// (with little voice blips) and numbered answers. E / Space / click continues, 1-3 or a click picks an answer,
// Esc ends the talk. Also the "!" / "?" marker floating over Fenn while he has news.
public partial class GameHUD
{
    public static bool DialogOpen { get; private set; }
    /// <summary>The current line is still being typed out (the speaker gestures).</summary>
    public static bool DialogTyping { get; private set; }

    const float DialogW = 1000f;
    RectTransform dialogBox;
    CanvasGroup dialogGroup;
    Image dialogPanel, dialogAccent;
    Text dialogName, dialogRole, dialogText, dialogHint;
    readonly List<(Image bg, Text text)> choiceViews = new List<(Image, Text)>();
    DialogNode dialogNode;
    Action dialogClose;
    float dialogTyped, dialogFade, dialogVoiceAt;
    int dialogVisible, dialogTotal, dialogOpenedFrame = -1, dialogHover = -1;
    bool dialogBuilt;
    Color dialogColor;
    Transform dialogSpeaker;

    RectTransform npcMarker;
    Text npcMarkerText;
    CanvasGroup npcMarkerGroup;

    public bool StartDialog(string speaker, string role, Color accent, DialogNode first, Action onClose, Transform speakerAt = null)
    {
        if (DialogOpen || Traveling || stats.IsDead || interaction.Busy || first == null) return false;
        if (!dialogBuilt) BuildDialog();
        SetInventoryOpen(false);
        SetMapOpen(false);
        DialogOpen = true;
        dialogOpenedFrame = Time.frameCount;
        controller.UiLocked = true;
        inventory.SelectionLocked = true;
        dialogGroup.blocksRaycasts = true;
        dialogClose = onClose;
        dialogSpeaker = speakerAt;
        dialogColor = accent;
        dialogName.text = speaker;
        dialogName.color = accent;
        dialogRole.text = role;
        dialogAccent.color = accent;
        ShowLine(first);
        Sfx.Play(Sfx.Pop, 0.3f);
        return true;
    }

    public void EndDialog()
    {
        if (!DialogOpen) return;
        DialogOpen = false;
        DialogTyping = false;
        dialogNode = null;
        dialogSpeaker = null;
        CameraFollow.FocusShift = Vector3.zero;
        controller.UiLocked = false;
        inventory.SelectionLocked = false;
        dialogGroup.blocksRaycasts = false;
        var close = dialogClose;
        dialogClose = null;
        close?.Invoke();
        Sfx.Play(Sfx.Tick, 0.3f);
    }

    /// <summary>Tests: what the box shows right now.</summary>
    public string DialogLine => dialogNode != null ? dialogNode.text : null;
    public int DialogChoiceCount => dialogNode?.choices != null ? dialogNode.choices.Count : 0;

    /// <summary>Continue (finish typing, next line or close). Tests call this; players press E / Space / click.</summary>
    public void DialogAdvance()
    {
        if (!DialogOpen || dialogNode == null) return;
        if (dialogVisible < dialogTotal)
        {
            FinishTyping();
            return;
        }
        if (dialogNode.choices != null && dialogNode.choices.Count > 0) return;
        if (dialogNode.next != null)
        {
            ShowLine(dialogNode.next);
            Sfx.Play(Sfx.Tick, 0.25f);
        }
        else EndDialog();
    }

    public void DialogChoose(int index)
    {
        if (!DialogOpen || dialogNode?.choices == null || index < 0 || index >= dialogNode.choices.Count) return;
        if (dialogVisible < dialogTotal)
        {
            FinishTyping();
            return;
        }
        var next = dialogNode.choices[index].pick();
        Sfx.Play(Sfx.Pop, 0.35f);
        if (next != null) ShowLine(next);
        else EndDialog();
    }

    void FinishTyping()
    {
        dialogTyped = dialogVisible = dialogTotal;
        dialogText.text = dialogNode.text;
        DialogTyping = false;
    }

    void ShowLine(DialogNode node)
    {
        dialogNode = node;
        dialogTyped = 0f;
        dialogVisible = -1;
        dialogTotal = VisibleLength(node.text);
        int n = node.choices != null ? node.choices.Count : 0;
        for (int i = 0; i < choiceViews.Count; i++)
        {
            bool on = i < n;
            choiceViews[i].bg.gameObject.SetActive(on);
            if (on) choiceViews[i].text.text = $"<color=#{ColorUtility.ToHtmlStringRGB(dialogColor)}><b>{i + 1}</b></color>    {node.choices[i].label}";
        }
        float h = 178f + n * 42f;
        dialogBox.sizeDelta = new Vector2(DialogW, h);
        dialogPanel.rectTransform.sizeDelta = new Vector2(DialogW, h);
        node.onShow?.Invoke();
    }

    static int VisibleLength(string s)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '<') { int e = s.IndexOf('>', i); if (e > i) { i = e; continue; } }
            n++;
        }
        return n;
    }

    /// <summary>The first count visible characters of a rich text, with any open tags closed again.</summary>
    static string RichPrefix(string s, int count)
    {
        var sb = new StringBuilder();
        var open = new Stack<string>();
        int n = 0;
        for (int i = 0; i < s.Length && n < count; i++)
        {
            if (s[i] == '<')
            {
                int e = s.IndexOf('>', i);
                if (e > i)
                {
                    string tag = s.Substring(i + 1, e - i - 1);
                    if (tag.StartsWith("/")) { if (open.Count > 0) open.Pop(); }
                    else open.Push(tag.Split('=')[0]);
                    sb.Append(s, i, e - i + 1);
                    i = e;
                    continue;
                }
            }
            sb.Append(s[i]);
            n++;
        }
        while (open.Count > 0) sb.Append("</").Append(open.Pop()).Append('>');
        return sb.ToString();
    }

    void BuildDialog()
    {
        dialogBuilt = true;
        Vector2 bottom = new Vector2(0.5f, 0f);
        dialogBox = NewRect("Dialog", root, bottom, bottom, new Vector2(0f, 186f), new Vector2(DialogW, 178f));
        dialogBox.SetSiblingIndex(fade.rectTransform.GetSiblingIndex());
        dialogGroup = dialogBox.gameObject.AddComponent<CanvasGroup>();
        dialogGroup.alpha = 0f;
        dialogGroup.blocksRaycasts = false;
        Vector2 top = new Vector2(0f, 1f);
        dialogPanel = NewImage("Panel", dialogBox, UiSprites.Rounded, new Color(0.04f, 0.045f, 0.07f, 0.94f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(DialogW, 178f));
        dialogPanel.raycastTarget = true;
        NewImage("Rim", dialogPanel.rectTransform, UiSprites.Outline, new Color(1f, 1f, 1f, 0.08f), Center, Center, Vector2.zero, Vector2.zero).rectTransform.anchorMax = Vector2.one;
        var rim = dialogPanel.rectTransform.GetChild(0) as RectTransform;
        rim.anchorMin = Vector2.zero;
        rim.offsetMin = rim.offsetMax = Vector2.zero;
        dialogAccent = NewImage("Accent", dialogBox, UiSprites.Rounded, Color.white, top, top, new Vector2(0f, -22f), new Vector2(5f, 44f));
        dialogName = NewText("Name", dialogBox, "", 26, Color.white, TextAnchor.UpperLeft, top, top, new Vector2(26f, -14f), new Vector2(400f, 34f));
        dialogName.fontStyle = FontStyle.Bold;
        dialogRole = NewText("Role", dialogBox, "", 15, new Color(1f, 1f, 1f, 0.5f), TextAnchor.UpperLeft, top, top, new Vector2(28f, -46f), new Vector2(500f, 22f));
        dialogRole.fontStyle = FontStyle.Italic;
        dialogText = NewText("Text", dialogBox, "", 21, new Color(1f, 1f, 1f, 0.95f), TextAnchor.UpperLeft, top, top, new Vector2(28f, -78f), new Vector2(DialogW - 56f, 90f));
        dialogText.horizontalOverflow = HorizontalWrapMode.Wrap;
        dialogText.supportRichText = true;
        dialogText.lineSpacing = 1.12f;
        for (int i = 0; i < 3; i++)
        {
            var bg = NewImage("Choice", dialogBox, UiSprites.Rounded, new Color(1f, 1f, 1f, 0.06f), top, top, new Vector2(22f, -170f - i * 42f), new Vector2(DialogW - 44f, 36f));
            bg.raycastTarget = true;
            var tx = NewText("Label", bg.rectTransform, "", 19, Color.white, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(DialogW - 80f, 30f));
            tx.supportRichText = true;
            bg.gameObject.SetActive(false);
            choiceViews.Add((bg, tx));
        }
        dialogHint = NewText("Hint", dialogBox, "E / Leertaste / Klick  ▸  weiter", 14, new Color(1f, 1f, 1f, 0.5f), TextAnchor.LowerRight,
                             new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20f, -20f), new Vector2(420f, 22f));
        dialogHint.fontStyle = FontStyle.Italic;
    }

    void BuildNpcMarker()
    {
        npcMarker = NewRect("NpcMarker", root, Center, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(44, 44));
        npcMarker.SetSiblingIndex(0);
        npcMarkerGroup = npcMarker.gameObject.AddComponent<CanvasGroup>();
        npcMarkerGroup.alpha = 0f;
        npcMarkerGroup.blocksRaycasts = false;
        NewImage("Glow", npcMarker, UiSprites.Glow, new Color(Fenn.Accent.r, Fenn.Accent.g, Fenn.Accent.b, 0.55f), Center, Center, Vector2.zero, new Vector2(80, 80), Image.Type.Simple);
        NewImage("Badge", npcMarker, UiSprites.Circle, new Color(0.08f, 0.07f, 0.05f, 0.9f), Center, Center, Vector2.zero, new Vector2(40, 40), Image.Type.Simple);
        NewImage("Ring", npcMarker, UiSprites.Ring, Fenn.Accent, Center, Center, Vector2.zero, new Vector2(40, 40), Image.Type.Simple);
        npcMarkerText = NewText("Mark", npcMarker, "!", 30, Fenn.Accent, TextAnchor.MiddleCenter, Center, Center, new Vector2(0, 1), new Vector2(40, 40));
        npcMarkerText.fontStyle = FontStyle.Bold;
    }

    void UpdateDialog(float dt)
    {
        if (npcMarker == null) BuildNpcMarker();
        UpdateNpcMarker(dt);
        if (!dialogBuilt) return;
        dialogFade = Mathf.MoveTowards(dialogFade, DialogOpen ? 1f : 0f, dt * 7f);
        dialogGroup.alpha = dialogFade;
        dialogBox.anchoredPosition = new Vector2(0f, 186f - 16f * (1f - Mathf.SmoothStep(0f, 1f, dialogFade)));
        if (!DialogOpen || dialogNode == null) { DialogTyping = false; return; }
        if (stats.IsDead) { EndDialog(); return; }
        Cursor.visible = true;
        // Frame both speakers above the dialog box: look between them, a little further south (lower on screen).
        if (dialogSpeaker != null)
        {
            Vector3 mid = (dialogSpeaker.position - player.position) * 0.5f;
            mid.y = 0f;
            CameraFollow.FocusShift = mid + new Vector3(0f, 0f, -2.6f);
        }

        // Type the line out; a voice blip every few letters.
        dialogTyped += dt * 52f;
        int visible = Mathf.Min(dialogTotal, Mathf.FloorToInt(dialogTyped));
        if (visible != dialogVisible)
        {
            dialogVisible = visible;
            dialogText.text = RichPrefix(dialogNode.text, visible);
            if (visible < dialogTotal && Time.unscaledTime > dialogVoiceAt)
            {
                dialogVoiceAt = Time.unscaledTime + 0.075f;
                Sfx.Play(Sfx.Voice(UnityEngine.Random.Range(0, 4)), 0.32f);
            }
        }
        DialogTyping = visible < dialogTotal;
        bool choices = dialogNode.choices != null && dialogNode.choices.Count > 0;
        float blink = 0.35f + 0.3f * Mathf.Sin(Time.unscaledTime * 5f);
        dialogHint.text = DialogTyping ? "E / Klick  ▸  überspringen" : choices ? "1 – " + dialogNode.choices.Count + " oder Klick  ▸  antworten" : dialogNode.next != null ? "E / Leertaste / Klick  ▸  weiter" : "E / Leertaste / Klick  ▸  Gespräch beenden";
        dialogHint.color = new Color(1f, 1f, 1f, DialogTyping ? 0.35f : blink + 0.2f);
        foreach (var c in choiceViews) c.text.color = new Color(1f, 1f, 1f, DialogTyping ? 0.35f : 1f);

        // Mouse over an answer.
        dialogHover = -1;
        var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        for (int i = 0; choices && i < dialogNode.choices.Count; i++)
        {
            var bg = choiceViews[i].bg;
            bool over = RectTransformUtility.RectangleContainsScreenPoint(bg.rectTransform, Input.mousePosition, uiCam);
            if (over) dialogHover = i;
            bg.color = over && !DialogTyping ? new Color(dialogColor.r, dialogColor.g, dialogColor.b, 0.25f) : new Color(1f, 1f, 1f, 0.06f);
        }

        if (Time.frameCount == dialogOpenedFrame) return;
        if (Input.GetKeyDown(KeyCode.Escape)) { EndDialog(); return; }
        if (choices)
            for (int i = 0; i < dialogNode.choices.Count; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) { DialogChoose(i); return; }
        bool click = Input.GetMouseButtonDown(0);
        if (click && dialogHover >= 0) { DialogChoose(dialogHover); return; }
        if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || click) DialogAdvance();
    }

    void UpdateNpcMarker(float dt)
    {
        var fenn = Fenn.Instance;
        bool show = fenn != null && Quests.FennHasNews && !fenn.Talking && interaction.Target != fenn && !ScreenOpen && !stats.IsDead && !Dungeon.PlayerInside && !ShipInterior.PlayerInside;
        Vector2 at = Vector2.zero;
        if (show)
        {
            float d = Vector3.Distance(player.position, fenn.transform.position);
            at = WorldToCanvas(fenn.HeadTop);
            show = d < 45f && at.y > -9000f;
        }
        npcMarkerGroup.alpha = Mathf.MoveTowards(npcMarkerGroup.alpha, show ? 1f : 0f, dt * 5f);
        if (npcMarkerGroup.alpha <= 0f) return;
        if (show) npcMarker.anchoredPosition = at + new Vector2(0f, 52f + Mathf.Sin(Time.time * 3f) * 5f);
        npcMarkerText.text = Quests.Pirates == Quests.PirateState.Active && Quests.FennWaiting ? "?" : "!";
        npcMarker.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(Time.time * 6f));
    }
}
