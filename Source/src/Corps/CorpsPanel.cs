using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public sealed partial class CorpsCommand
{
    private sealed class RenameCorps : Dialog_Rename<GuerrillaCorps>
    {
        internal RenameCorps(GuerrillaCorps unit) : base(unit) { }
        protected override AcceptanceReport NameIsValid(string value) =>
            !string.IsNullOrWhiteSpace(value) && !value.Contains('<') && !value.Contains('>');
    }

    public float Draw(float width, VolunteerSystemComponent system, Thing hq, float scrollY)
    {
        const float step = 126f;
        int now = GenTicks.TicksGame;
        bool valid = QuestPart_VolunSupply.ValidHQ(hq);
        bool ready = false;
        foreach (var unit in corps)
            if (unit.Stock.Count != 0) { ready = true; break; }

        GUI.color = Color.white;
        if (Button(0, 4, width - 280, "Volun.Corps.Create".Translate(Cost.Named("COST")),
            valid && system.Points >= Cost, VolunUI.AccentGold))
            ChooseOrder(system, hq, null);
        if (Button(width - 272, 4, 132, "Volun.Corps.Batch".Translate(), valid && Count > 1, VolunUI.AccentCyan))
            ChooseGroup(system, hq);
        if (Button(width - 132, 4, 132, "Volun.Corps.CollectAll".Translate(), valid && ready, VolunUI.AccentGreen))
            Collect(hq, null, now);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.UpperLeft;
        string hint = "Volun.Corps.Hint".Translate();
        if (logistics) hint += " " + "Volun.Corps.Faster".Translate();
        GUI.color = VolunUI.TextSecondary;
        float guideHeight = Text.CalcHeight(hint, width);
        Widgets.Label(new Rect(0, 44, width, guideHeight + 2), hint);
        GUI.color = Color.white;
        float start = 52 + guideHeight;
        int first = Mathf.Max(0, Mathf.FloorToInt((scrollY - start) / step));
        for (int i = first; i < Count && start + i * step < scrollY + 580f; i++)
        {
            var unit = corps[i];
            var order = unit.Order;
            float y = start + i * step;
            bool hasGoods = unit.Stock.Count != 0;
            var accent = hasGoods ? VolunUI.AccentGreen : VolunUI.AccentCyan;
            VolunUI.DrawPanel(new Rect(0, y, width, step - 8), VolunUI.CardBg, VolunUI.BorderMuted);
            Widgets.DrawBoxSolid(new Rect(1, y + 1, 3, step - 10), accent);
            float inner = width - 155;
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.Font = GameFont.Small;
            DrawLine(14, y + 6, inner, unit.RenamableLabel, VolunUI.TextPrimary);
            Text.Font = GameFont.Tiny;
            if (order != null)
            {
                DrawLine(14, y + 31, inner, order.Label + "   ·   " + order.Reward, VolunUI.TextSecondary);
                int duration = order.Duration(logistics);
                int elapsed = Mathf.Max(0, now - unit.Started) % duration;
                string left = (duration - elapsed).ToStringTicksToPeriod(shortForm: true, canUseDecimals: true);
                VolunUI.DrawProgressBar(new Rect(14, y + 58, inner, 19),
                    elapsed / (float)duration, new Color(0.18f, 0.46f, 0.61f),
                    "Volun.Corps.Next".Translate(left.Named("LEFT")));
            }
            DrawLine(14, y + 84, inner, Inventory(unit), hasGoods ? accent : VolunUI.TextMuted);
            if (Button(width - 126, y + 8, 114, "Volun.Corps.Rename".Translate(), valid, VolunUI.TextSecondary))
                Find.WindowStack.Add(new RenameCorps(unit));
            if (Button(width - 126, y + 43, 114, "Volun.Corps.Change".Translate(), valid, VolunUI.AccentCyan))
                ChooseOrder(system, hq, new List<GuerrillaCorps> { unit });
            if (Button(width - 126, y + 78, 114, "Volun.Corps.Collect".Translate(), valid && hasGoods, VolunUI.AccentGreen))
                Collect(hq, unit, now);
        }
        return start + Count * step;
    }

    private static bool Button(float x, float y, float w, string label, bool enabled, Color accent) =>
        VolunUI.DrawActionButton(new Rect(x, y, w, 31), label, VolunUI.HeaderBg,
            VolunUI.PanelBg, accent, accent, enabled);

    private static void DrawLine(float x, float y, float width, string label, Color color)
    {
        var rect = new Rect(x, y, width, 24);
        GUI.color = color;
        Widgets.Label(rect, label.Truncate(width));
        TooltipHandler.TipRegion(rect, label);
        GUI.color = Color.white;
    }

    private static string Inventory(GuerrillaCorps unit)
    {
        if (unit.Stock.Count == 0) return "Volun.Corps.Empty".Translate();
        var text = new StringBuilder();
        foreach (var (def, count) in unit.Stock)
        {
            if (text.Length > 0) text.Append("   ·   ");
            text.Append(def.LabelCap.ToString()).Append(" ×").Append(count);
        }
        return "Volun.Corps.Stock".Translate(text.ToString().Named("GOODS"));
    }

    private void ChooseGroup(VolunteerSystemComponent system, Thing hq)
    {
        var menu = new List<FloatMenuOption>();
        foreach (var order in CorpsOrder.Orders)
        {
            var group = corps.FindAll(unit => unit.Order == order);
            if (group.Count > 0)
                menu.Add(new FloatMenuOption(order.Label + " ×" + group.Count, () => ChooseOrder(system, hq, group)));
        }
        if (menu.Count > 0) Find.WindowStack.Add(new FloatMenu(menu));
    }

    private void ChooseOrder(VolunteerSystemComponent system, Thing hq, List<GuerrillaCorps> targets)
    {
        var menu = new List<FloatMenuOption>();
        foreach (var order in CorpsOrder.Orders)
        {
            bool locked = system.MissionChapter < order.Chapter;
            string label = order.Label + "   ·   " + order.Reward + " / " +
                order.Duration(logistics).ToStringTicksToPeriod(shortForm: true, canUseDecimals: true);
            if (locked) label += "   " + "Volun.Corps.Locked".Translate(order.Chapter.Named("CHAPTER"));
            bool disabled = locked || targets?[0].Order == order || (order.DefName != null && order.Product == null);
            menu.Add(new FloatMenuOption(label, disabled ? null : () => Confirm(system, hq, targets, order)));
        }
        Find.WindowStack.Add(new FloatMenu(menu));
    }

    private void Confirm(VolunteerSystemComponent system, Thing hq, List<GuerrillaCorps> targets, CorpsOrder order)
    {
        string prompt = targets == null
            ? "Volun.Corps.BuildPrompt".Translate(Cost.Named("COST"), order.Label.Named("TASK"))
            : "Volun.Corps.ChangePrompt".Translate(targets.Count.Named("COUNT"), order.Label.Named("TASK"));
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(prompt, () =>
        {
            if (!QuestPart_VolunSupply.ValidHQ(hq) || !Assign(system, order, targets, GenTicks.TicksGame))
                Messages.Message("Volun.Corps.Failed".Translate(), MessageTypeDefOf.RejectInput, false);
        }));
    }
}
