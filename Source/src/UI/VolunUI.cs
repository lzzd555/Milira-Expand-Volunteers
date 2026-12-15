using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace MiliraVolunteers;

/// <summary>
/// 义勇军指挥部控制台 IMGUI 配色与基础绘制辅助（匹配 HQ.png 深灰橄榄 + 黄铜金 + 雷达青）。
/// 所有绘制方法内部均成对恢复 GUI.color / Text.Font / Text.Anchor，不污染外层状态。
/// </summary>
public static class VolunUI
{
    public static readonly Color PanelBg = new Color(0.11f, 0.13f, 0.15f, 0.92f);
    public static readonly Color ViewportBg = new Color(0.08f, 0.095f, 0.115f, 0.94f);
    public static readonly Color HeaderBg = new Color(0.13f, 0.16f, 0.19f, 0.96f);
    public static readonly Color CardBg = new Color(0.135f, 0.16f, 0.185f, 0.94f);
    public static readonly Color CardBgMuted = new Color(0.11f, 0.125f, 0.145f, 0.78f);
    public static readonly Color DeckBg = new Color(0.095f, 0.11f, 0.13f, 0.96f);

    public static readonly Color BorderMuted = new Color(0.30f, 0.36f, 0.41f, 0.85f);
    public static readonly Color BorderBright = new Color(0.48f, 0.56f, 0.63f, 0.95f);

    public static readonly Color AccentGold = new Color(0.86f, 0.67f, 0.28f, 1f);
    public static readonly Color AccentCyan = new Color(0.34f, 0.78f, 0.92f, 1f);
    public static readonly Color AccentGreen = new Color(0.42f, 0.82f, 0.52f, 1f);
    public static readonly Color AccentWarn = new Color(0.92f, 0.56f, 0.36f, 1f);

    public static readonly Color TextPrimary = new Color(0.93f, 0.95f, 0.96f, 1f);
    public static readonly Color TextSecondary = new Color(0.70f, 0.76f, 0.81f, 1f);
    public static readonly Color TextMuted = new Color(0.50f, 0.56f, 0.61f, 1f);

    public static void DrawPanel(Rect rect, Color bg, Color border, int borderThickness = 1)
    {
        Color prevColor = GUI.color;
        Widgets.DrawBoxSolid(rect, bg);
        if (borderThickness > 0)
        {
            GUI.color = border;
            Widgets.DrawBox(rect, borderThickness);
        }
        GUI.color = prevColor;
    }

    public static void DrawDivider(float x, float y, float width, Color color)
    {
        Widgets.DrawBoxSolid(new Rect(x, y, width, 1f), color);
    }

    public static void DrawStatusLine(Rect rect, Color dotColor, string label, string value, Color valueColor)
    {
        Color prevColor = GUI.color;
        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;

        GUI.color = dotColor;
        Widgets.Label(new Rect(rect.x, rect.y, 12f, rect.height), "●");

        GUI.color = TextSecondary;
        float labelWidth = rect.width * 0.52f;
        Widgets.Label(new Rect(rect.x + 13f, rect.y, labelWidth - 13f, rect.height), label);

        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = valueColor;
        Widgets.Label(new Rect(rect.x + labelWidth, rect.y, rect.width - labelWidth, rect.height), value);

        Text.Anchor = prevAnchor;
        Text.Font = prevFont;
        GUI.color = prevColor;
    }

    public static void DrawProgressBar(Rect rect, float fillPercent, Color fillColor, string centerText)
    {
        Color prevColor = GUI.color;
        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;

        float clamped = Mathf.Clamp01(fillPercent);
        DrawPanel(rect, new Color(0.055f, 0.065f, 0.08f, 0.96f), BorderMuted, 1);

        if (clamped > 0.001f)
        {
            Rect inner = rect.ContractedBy(2f);
            inner.width *= clamped;
            Widgets.DrawBoxSolid(inner, fillColor);
        }

        if (!string.IsNullOrEmpty(centerText))
        {
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = TextPrimary;
            Widgets.Label(rect, centerText);
        }

        Text.Anchor = prevAnchor;
        Text.Font = prevFont;
        GUI.color = prevColor;
    }

    public static void DrawBadge(Rect rect, string text, Color bg, Color border, Color textColor)
    {
        Color prevColor = GUI.color;
        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;

        DrawPanel(rect, bg, border, 1);
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = textColor;
        Widgets.Label(rect, text);

        Text.Anchor = prevAnchor;
        Text.Font = prevFont;
        GUI.color = prevColor;
    }

    public static bool DrawDeckTabButton(Rect rect, string label, bool selected, bool showAlertDot = false)
    {
        Color prevColor = GUI.color;
        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;

        bool hovered = Mouse.IsOver(rect);
        Color bg = selected
            ? new Color(0.24f, 0.20f, 0.11f, 0.97f)
            : (hovered ? new Color(0.18f, 0.21f, 0.25f, 0.96f) : new Color(0.13f, 0.155f, 0.185f, 0.94f));
        Color border = selected ? AccentGold : (hovered ? BorderBright : BorderMuted);
        Color textColor = selected ? new Color(1f, 0.94f, 0.78f, 1f) : (hovered ? TextPrimary : TextSecondary);

        DrawPanel(rect, bg, border, 1);
        if (selected)
        {
            Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, 3f), AccentGold);
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = textColor;
        Widgets.Label(rect, label);

        if (showAlertDot)
        {
            Rect dotRim = new Rect(rect.xMax - 13f, rect.y + 6f, 7f, 7f);
            Widgets.DrawBoxSolid(dotRim.ExpandedBy(1f), new Color(0.08f, 0.09f, 0.11f, 1f));
            Widgets.DrawBoxSolid(dotRim, AccentGold);
        }

        MouseoverSounds.DoRegion(rect);
        bool clicked = Widgets.ButtonInvisible(rect);
        if (clicked)
        {
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
        }

        Text.Anchor = prevAnchor;
        Text.Font = prevFont;
        GUI.color = prevColor;
        return clicked;
    }

    public static bool DrawActionButton(
        Rect rect,
        string label,
        Color bg,
        Color hoverBg,
        Color border,
        Color textColor,
        bool active = true,
        string disabledTooltip = null)
    {
        Color prevColor = GUI.color;
        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;

        bool hovered = active && Mouse.IsOver(rect);
        Color finalBg = active ? (hovered ? hoverBg : bg) : new Color(0.11f, 0.125f, 0.14f, 0.85f);
        Color finalBorder = active ? (hovered ? BorderBright : border) : BorderMuted;
        Color finalText = active ? textColor : TextMuted;

        DrawPanel(rect, finalBg, finalBorder, 1);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = finalText;
        Widgets.Label(rect, label);

        bool clicked = false;
        if (active)
        {
            MouseoverSounds.DoRegion(rect);
            clicked = Widgets.ButtonInvisible(rect);
        }
        else if (!string.IsNullOrEmpty(disabledTooltip))
        {
            TooltipHandler.TipRegion(rect, disabledTooltip);
        }

        Text.Anchor = prevAnchor;
        Text.Font = prevFont;
        GUI.color = prevColor;
        return clicked;
    }
}
