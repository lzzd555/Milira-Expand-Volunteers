using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>暂停中的剧情窗口。只播放任务提供的场景，回看和快进都不能替玩家选择。</summary>
internal sealed class Dialog_VolunteerDialogue : Window
{
    // 预留说话人标签、Medium 字号正文、舒适选项条与底部提示栏。
    private const float PanelHeight = 346f;
    private const float MinSpaceAbovePanel = 200f;

    private readonly string title;
    private readonly Func<DialogueVoice, Pawn> actor;
    private readonly Action<Dialog_VolunteerDialogue> finish;
    private readonly Action previewCleanup;
    private readonly StringBuilder transcript = new();
    private readonly HashSet<Pawn> failedPortraits = new();
    private readonly Pawn player;
    private readonly string playerName;
    private Pawn visitor;
    private string visitorName;
    private DialogueLine line;
    private string name;
    private string body;
    private string[] replies;
    private string visible;
    private float started;
    private string history;
    private Vector2 historyScroll;
    private Vector2 panelScroll;
    private float measuredWidth;
    private float bodyHeight;
    private float[] rowHeights;
    private float choiceWidth;
    private float choicesHeight;
    private bool PlayerSpeaking => line.Voice == DialogueVoice.Player;
    private bool IsNarration => line.Voice == DialogueVoice.Narrator;

    private static string Local(string key) => ("Volunteers.Dialogue." + key).Translate();
    private readonly string review = Local("History");
    private readonly string back = Local("Return");
    private readonly string skip = Local("Skip");
    private readonly string reveal = Local("Reveal");
    private readonly string next = Local("Next");
    private readonly string reply = Local("Reply");

    public override Vector2 InitialSize => new(UI.screenWidth, UI.screenHeight);
    protected override float Margin => 0f;

    internal static bool Busy => Find.WindowStack == null || Find.WindowStack.NonImmediateDialogWindowOpen;
    internal static bool AnyDialogueOpen => Find.WindowStack == null
        || Find.WindowStack.IsOpen<Dialog_VolunteerDialogue>()
        || Find.WindowStack.IsOpen<Dialog_ChooseLeader>();

    internal Dialog_VolunteerDialogue(string title, DialogueLine first, Func<DialogueVoice, Pawn> actor,
        Action<Dialog_VolunteerDialogue> finish, Action previewCleanup = null)
    {
        this.title = title;
        this.actor = actor;
        this.finish = finish;
        this.previewCleanup = previewCleanup;
        player = actor(DialogueVoice.Player);
        playerName = Available(player) ? player.LabelShortCap.ToString() : Local("Player");
        forcePause = absorbInputAroundWindow = true;
        doWindowBackground = drawShadow = false;
        grayOutIfOtherDialogOpen = false;
        Show(first);
    }

    private static bool Available(Pawn pawn) => pawn != null && !pawn.Destroyed && !pawn.Dead;

    private void Show(DialogueLine current)
    {
        line = current;
        name = PlayerSpeaking ? playerName : IsNarration ? "" : Local(line.Voice.ToString());
        if (!PlayerSpeaking)
        {
            // 旁白描述画面中的人物，不把旁白台词算作她的发言。
            visitor = actor(line.Portrait ?? line.Voice);
            visitorName = !IsNarration ? name
                : Available(visitor) ? visitor.LabelShortCap.ToString() : null;
        }
        body = Local(line.Key).Replace("{PLAYER}", playerName);
        replies = Array.ConvertAll(line.Replies, r => Local(r.Key));
        panelScroll = Vector2.zero;
        measuredWidth = 0f;
        if (IsNarration)
            transcript.AppendLine(body).AppendLine();
        else
            transcript.Append(name).Append("   ").AppendLine(body).AppendLine();
        visible = "";
        started = Time.realtimeSinceStartup;
    }

    private void Advance()
    {
        if (visible.Length < body.Length) visible = body;
        else if (line.Next != null) Show(line.Next);
    }

    private void SkipToChoice()
    {
        while (line.Next != null) Show(line.Next);
        visible = body;
    }

    private void Select(int index)
    {
        var choice = line.Replies[index];
        if (choice.Next == null)
        {
            // 选人窗叠在本窗上。取消后保留当前页，不重复交付研究图。
            finish(this);
            return;
        }
        if (choice.Next.Voice != DialogueVoice.Player)
            transcript.Append(playerName).Append("   ").AppendLine(replies[index]).AppendLine();
        choice.OnSelect?.Invoke();
        Show(choice.Next);
    }

    public override void OnAcceptKeyPressed()
    {
        Event.current.Use();
        if (history != null) return;
        if (visible == body && line.Next == null && replies.Length == 0)
            finish(this);
        else
            Advance();
    }

    public override void OnCancelKeyPressed()
    {
        Event.current.Use();
        if (history != null) history = null;
        else if (previewCleanup != null) Close();
        else SkipToChoice();
    }

    public override void PostClose()
    {
        base.PostClose();
        previewCleanup?.Invoke();
    }

    // 只测量框内的滚动内容，不用台词长度或选项数量调整面板和人物位置。
    private void Measure(float width)
    {
        if (measuredWidth == width) return;
        measuredWidth = width;
        var prevFont = Text.Font;
        try
        {
            Text.Font = GameFont.Medium;
            bodyHeight = Mathf.Max(36f, Text.CalcHeight(body, width) + 6f);

            choicesHeight = 0f;
            rowHeights = new float[replies.Length];
            if (replies.Length == 0)
            {
                choiceWidth = 0f;
                return;
            }

            float longest = 0f;
            for (int i = 0; i < replies.Length; i++)
                longest = Mathf.Max(longest, Text.CalcSize(replies[i]).x);

            float maxChoiceWidth = Mathf.Min(740f, width);
            float minChoiceWidth = Mathf.Min(440f, width);
            choiceWidth = Mathf.Clamp(longest + 96f, minChoiceWidth, maxChoiceWidth);
            float textWidth = Mathf.Max(120f, choiceWidth - 62f);
            for (int i = 0; i < replies.Length; i++)
            {
                rowHeights[i] = Mathf.Max(38f, Text.CalcHeight(replies[i], textWidth) + 10f);
                choicesHeight += rowHeights[i] + 6f;
            }
        }
        finally
        {
            Text.Font = prevFont;
        }
    }

    public override void DoWindowContents(Rect rect)
    {
        var oldFont = Text.Font;
        var oldAnchor = Text.Anchor;
        var oldColor = GUI.color;
        try
        {
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.DrawBoxSolid(rect, new Color(0.02f, 0.03f, 0.045f, 0.22f));
            float width = Mathf.Min(980f, rect.width - 48f);
            float left = (rect.width - width) / 2f;
            if (history != null)
            {
                DrawHistory(new Rect(left, 32f, width, rect.height - 64f));
                return;
            }

            if (Event.current.type == EventType.Repaint && visible.Length < body.Length)
            {
                float elapsed = Time.realtimeSinceStartup - started;
                int count = Mathf.Min(body.Length, Mathf.FloorToInt(elapsed * Mathf.Max(25f, body.Length / 3.2f)));
                if (count > visible.Length) visible = body.Substring(0, count);
            }

            bool waiting = visible.Length == body.Length && line.Next == null;
            var header = new Rect(left, 20f, width, 46f);
            VolunUI.DrawPanel(header, VolunUI.DeckBg, VolunUI.BorderMuted);
            Widgets.DrawTextureFitted(new Rect(left + 10f, header.y + 7f, 32f, 32f), VolunTextures.OpenHQ, 1f);
            var heading = new Rect(left + 52f, header.y, width - 316f, header.height);
            Label(heading, title.Truncate(heading.width), VolunUI.TextPrimary);
            if (VolunUI.DrawDeckTabButton(new Rect(header.xMax - 116f, header.y + 6f, 110f, 34f), review, false))
            {
                visible = body;
                history = transcript.ToString();
                historyScroll = Vector2.zero;
                return;
            }
            if (!waiting && VolunUI.DrawDeckTabButton(new Rect(header.xMax - 256f, header.y + 6f, 134f, 34f), skip, false))
            {
                SkipToChoice();
                return;
            }

            var accent = line.Voice switch
            {
                DialogueVoice.Vera => VolunUI.AccentGreen,
                DialogueVoice.Matins => VolunUI.AccentCyan,
                DialogueVoice.Player => new Color(0.62f, 0.86f, 0.96f),
                DialogueVoice.Narrator => VolunUI.TextSecondary,
                _ => VolunUI.AccentGold
            };

            Measure(width - 76f);
            float contentHeight = bodyHeight + (waiting && replies.Length > 0 ? 14f + choicesHeight : 0f);
            float height = Mathf.Min(PanelHeight, rect.height - MinSpaceAbovePanel);
            var panel = new Rect(left, rect.yMax - height - 24f, width, height);
            var stage = new Rect(left, header.yMax + 8f, width, panel.y - header.yMax - 16f);
            DrawStage(stage, accent);
            DrawStory(panel, accent, contentHeight, waiting);
            if (!waiting && Widgets.ButtonInvisible(new Rect(left, stage.y, width, panel.yMax - stage.y))) Advance();
        }
        finally
        {
            Text.Anchor = oldAnchor;
            Text.Font = oldFont;
            GUI.color = oldColor;
        }
    }

    private void DrawStage(Rect stage, Color accent)
    {
        if (Event.current.type != EventType.Repaint) return;
        bool paired = Available(player) && visitorName != null;
        float offset = paired ? stage.width * 0.23f : 0f;
        float side = Mathf.Min(480f, Mathf.Min(stage.height - 40f, stage.width * 0.45f));
        if (visitorName != null)
            DrawActor(stage.center.x - offset, stage.yMax, side, visitor, visitorName,
                !PlayerSpeaking && line.Voice != DialogueVoice.Narrator, accent);
        if (Available(player))
            DrawActor(stage.center.x + offset, stage.yMax, side, player, playerName, PlayerSpeaking, accent);
    }

    private void DrawActor(float center, float bottom, float side, Pawn pawn, string label, bool active, Color accent)
    {
        // 高亮只改变绘制尺寸，避免随说话人切换生成新的肖像缓存。
        var frame = new Rect(center - side / 2f, bottom - side - 38f, side, side);
        Texture portrait = null;
        if (Available(pawn) && !failedPortraits.Contains(pawn))
        {
            try
            {
                portrait = PortraitsCache.Get(pawn, frame.size, Rot4.South, cameraZoom: 1.18f,
                    renderHeadgear: false, healthStateOverride: PawnHealthState.Mobile);
            }
            catch (Exception ex)
            {
                failedPortraits.Add(pawn);
                Log.WarningOnce($"[MiliraVolunteers] Dialogue portrait unavailable: {ex.Message}", pawn.thingIDNumber);
            }
        }
        GUI.color = active ? Color.white : new Color(0.84f, 0.86f, 0.88f);
        if (portrait != null) GUI.DrawTexture(active ? frame : frame.ContractedBy(side * 0.025f), portrait);
        else Widgets.DrawTextureFitted(frame, VolunTextures.OpenHQ, 0.45f);
        GUI.color = Color.white;

        float width = Mathf.Clamp(Text.CalcSize(label).x + 36f, 108f, 248f);
        var plate = new Rect(center - width / 2f, bottom - 34f, width, 32f);
        VolunUI.DrawPanel(plate, VolunUI.DeckBg, active ? accent : VolunUI.BorderMuted);
        if (active) Widgets.DrawBoxSolid(new Rect(plate.x, plate.y, 4f, plate.height), accent);
        Label(plate, label.Truncate(width - 20f), active ? accent : VolunUI.TextSecondary, TextAnchor.MiddleCenter);
    }

    private void DrawStory(Rect panel, Color accent, float contentHeight, bool waiting)
    {
        VolunUI.DrawPanel(panel, VolunUI.DeckBg, VolunUI.BorderMuted);
        if (!IsNarration)
        {
            float edge = PlayerSpeaking ? panel.xMax - 5f : panel.x;
            Widgets.DrawBoxSolid(new Rect(edge, panel.y, 5f, panel.height), accent);

            Text.Font = GameFont.Small;
            float badgeWidth = Mathf.Clamp(Text.CalcSize(name).x + 28f, 96f, panel.width - 56f);
            float badgeX = PlayerSpeaking ? panel.xMax - 28f - badgeWidth : panel.x + 28f;
            var badge = new Rect(badgeX, panel.y + 12f, badgeWidth, 28f);
            VolunUI.DrawPanel(badge, VolunUI.HeaderBg, VolunUI.BorderMuted);
            float stripX = PlayerSpeaking ? badge.xMax - 3f : badge.x;
            Widgets.DrawBoxSolid(new Rect(stripX, badge.y, 3f, badge.height), accent);
            Label(badge.ContractedBy(10f, 0f), name.Truncate(badge.width - 20f), accent, TextAnchor.MiddleCenter);
            VolunUI.DrawDivider(panel.x + 28f, panel.y + 48f, panel.width - 56f, VolunUI.BorderMuted);
        }

        // 高 UI 缩放下保留姓名与提示栏，只滚动正文和选项。
        float top = IsNarration ? 26f : 58f;
        var area = new Rect(panel.x + 28f, panel.y + top, panel.width - 56f, panel.height - top - 38f);
        var view = new Rect(0f, 0f, measuredWidth, contentHeight);
        int selected = -1;
        Widgets.BeginScrollView(area, ref panelScroll, view);
        try
        {
            Text.Font = GameFont.Medium;
            Label(new Rect(0f, 0f, view.width, bodyHeight), visible,
                IsNarration ? VolunUI.TextSecondary : VolunUI.TextPrimary,
                TextAnchor.UpperLeft);
            Text.Font = GameFont.Small;
            if (waiting) selected = DrawReplies(accent);
        }
        finally
        {
            Text.Font = GameFont.Small;
            Widgets.EndScrollView();
        }

        var foot = new Rect(panel.xMax - 228f, panel.yMax - 36f, 200f, 28f);
        if (waiting && replies.Length == 0)
        {
            if (VolunUI.DrawDeckTabButton(foot, next, false)) finish(this);
        }
        else
        {
            Text.Font = GameFont.Tiny;
            Label(foot, waiting ? reply : visible == body ? next : reveal, accent, TextAnchor.MiddleRight);
            Text.Font = GameFont.Small;
            if (selected >= 0) Select(selected);
        }
    }

    private int DrawReplies(Color accent)
    {
        if (Event.current.type == EventType.KeyDown && !Event.current.alt && !Event.current.control && !Event.current.command)
        {
            int index = Event.current.keyCode - KeyCode.Alpha1;
            if (index >= 0 && index < replies.Length)
            {
                Event.current.Use();
                return index;
            }
        }
        float y = bodyHeight + 14f;
        for (int i = 0; i < replies.Length; i++)
        {
            float height = rowHeights[i];
            var row = new Rect(0f, y, choiceWidth, height);
            bool hover = Mouse.IsOver(row);
            VolunUI.DrawPanel(row, hover ? VolunUI.HeaderBg : VolunUI.CardBg, hover ? accent : VolunUI.BorderMuted);
            Text.Font = GameFont.Small;
            Label(new Rect(0f, y, 36f, height), (i + 1).ToString(), accent, TextAnchor.MiddleCenter);
            Widgets.DrawBoxSolid(new Rect(36f, y + 7f, 1f, height - 14f), VolunUI.BorderMuted);
            Text.Font = GameFont.Medium;
            Label(new Rect(48f, y, choiceWidth - 62f, height), replies[i], hover ? Color.white : VolunUI.TextPrimary);
            if (Widgets.ButtonInvisible(row))
            {
                Text.Font = GameFont.Small;
                return i;
            }
            y += height + 6f;
        }
        Text.Font = GameFont.Small;
        return -1;
    }

    private void DrawHistory(Rect panel)
    {
        VolunUI.DrawPanel(panel, VolunUI.DeckBg, VolunUI.BorderBright);
        Text.Font = GameFont.Medium;
        Label(new Rect(panel.x + 24f, panel.y + 12f, panel.width - 180f, 36f), review, VolunUI.AccentGold);
        Text.Font = GameFont.Small;
        if (VolunUI.DrawDeckTabButton(new Rect(panel.xMax - 140f, panel.y + 12f, 120f, 36f), back, false))
        {
            history = null;
            return;
        }
        var area = new Rect(panel.x + 24f, panel.y + 64f, panel.width - 48f, panel.height - 88f);
        float width = area.width - 20f;
        var view = new Rect(0f, 0f, width, Text.CalcHeight(history, width) + 8f);
        Widgets.BeginScrollView(area, ref historyScroll, view);
        Widgets.Label(view, history);
        Widgets.EndScrollView();
    }

    private static void Label(Rect rect, string text, Color color, TextAnchor anchor = TextAnchor.MiddleLeft)
    {
        Text.Anchor = anchor;
        GUI.color = color;
        Widgets.Label(rect, text);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
    }
}
