using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

internal sealed class SupplyPanel
{
    private static readonly SupplyGroup[] Groups = Enum.GetValues<SupplyGroup>();
    private readonly Dictionary<SupplyOffer, int> quantities = new();
    private List<SupplyOffer> offers;
    private SupplyGroup group;

    internal bool DrawFilters(Rect rect)
    {
        bool changed = false;
        float step = (rect.width + 4f) / Groups.Length;
        for (int i = 0; i < Groups.Length; i++)
        {
            var tab = Groups[i];
            if (VolunUI.DrawDeckTabButton(new Rect(rect.x + i * step, rect.y, step - 4f, rect.height),
                ("Volun.Store.Group." + tab).Translate(), group == tab) && group != tab)
            {
                group = tab;
                changed = true;
            }
        }
        return changed;
    }

    internal float Draw(float width, VolunteerSystemComponent system, Thing hq, float scrollY)
    {
        if (system == null) return 0f;
        offers ??= SupplyCatalog.Build();
        bool validHQ = QuestPart_VolunSupply.ValidHQ(hq);
        float y = 1f;
        foreach (var offer in offers)
        {
            if (offer.Group != group) continue;
            float height = offer.Permanent ? 86f : 82f;
            if (y + height >= scrollY && y < scrollY + 460f)
                DrawOffer(new Rect(0, y, width, height), offer, system, hq, validHQ);
            y += height + 7f;
        }
        return y;
    }

    private void DrawOffer(Rect r, SupplyOffer offer, VolunteerSystemComponent system, Thing hq, bool validHQ)
    {
        bool owned = offer.Permanent && system.Upgrades.Has(offer.Upgrade);
        bool unlocked = offer.Unlocked(system);
        int quantity = quantities.GetValueOrDefault(offer, 1);
        int affordable = system.Points / offer.Price;
        Color accent = owned ? VolunUI.AccentGreen : unlocked ? VolunUI.AccentGold : VolunUI.TextMuted;
        VolunUI.DrawPanel(r, unlocked ? VolunUI.CardBg : VolunUI.CardBgMuted, VolunUI.BorderMuted);
        Widgets.DrawBoxSolid(new Rect(1f, r.y + 1f, 3f, r.height - 2f), accent);
        float x = 14f;
        string title = offer.Title;
        string details = "";
        if (offer.Permanent)
            details = ("Volun.Store." + offer.Upgrade + ".Desc").Translate();
        else if (offer.Available)
        {
            float size = offer.Items.Length == 1 ? 46f : 29f;
            foreach (var item in offer.Items)
            {
                Rect icon = new Rect(x, r.center.y - size * 0.5f, size, size);
                var stuff = GenStuff.DefaultStuffFor(item);
                Widgets.DrawHighlightIfMouseover(icon);
                Widgets.ThingIcon(icon, item, stuff);
                TooltipHandler.TipRegion(icon, item.LabelCap + "\n" + item.description);
                if (Widgets.ButtonInvisible(icon)) Find.WindowStack.Add(new Dialog_InfoCard(item, stuff));
                x += size + 3f;
            }
            x += 6f;
            details = offer.Model == null ? offer.Items[0].description
                : string.Join(" · ", offer.Items.Select(d => d.LabelCap.ToString()));
        }

        string reason = null;
        if (!offer.Available) reason = "Volun.Store.Missing".Translate();
        else if (system.MissionChapter < offer.Chapter)
            reason = "Volun.Store.Chapter".Translate(offer.Chapter.Named("CHAPTER"));
        else if (offer.Upgrade == MilitaryUpgrade.Orbital && !system.OrbitalSupportUnlocked)
            reason = "Volun.Store.Points".Translate(VolunteerSystemComponent.OrbitalPoints.Named("POINTS"));
        else if (offer.Research != null && !offer.Research.IsFinished)
            reason = "Volun.Store.Research".Translate(offer.Research.LabelCap.Named("NAME"));
        else if (!validHQ) reason = "Volunteers.Supply.Unavailable".Translate();

        float right = r.xMax - 144f;
        float textWidth = right - x - 8f;
        Text.Anchor = TextAnchor.MiddleLeft;
        Text.Font = GameFont.Small;
        GUI.color = VolunUI.TextPrimary;
        Widgets.Label(new Rect(x, r.y + 6f, textWidth, 24f), title.Truncate(textWidth));
        Text.Font = GameFont.Tiny;
        GUI.color = reason == null ? VolunUI.TextSecondary : VolunUI.AccentWarn;
        string description = reason ?? details;
        if (Text.CalcHeight(description, textWidth) > 42f)
            description = description.Replace("\n", " ").Truncate(textWidth);
        Widgets.Label(new Rect(x, r.y + 30f, textWidth, 42f), description);
        TooltipHandler.TipRegion(new Rect(x, r.y + 4f, textWidth, r.height - 8f), title + "\n" + details);
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;

        if (owned)
            VolunUI.DrawBadge(new Rect(right, r.center.y - 13f, 132f, 26f), "Volun.Store.Owned".Translate(),
                VolunUI.ViewportBg, accent, accent);
        else
        {
            if (!offer.Permanent && unlocked)
            {
                if (Widgets.ButtonText(new Rect(right, r.y + 6f, 35f, 29f), "−", active: quantity > 1))
                    quantities[offer] = --quantity;
                if (Widgets.ButtonText(new Rect(right + 97f, r.y + 6f, 35f, 29f), "+", active: quantity < affordable))
                    quantities[offer] = ++quantity;
                Widgets.Label(new Rect(right + 35f, r.y + 6f, 62f, 29f), "×" + quantity);
            }
            bool active = validHQ && unlocked && quantity <= affordable;
            string label = "Volun.Store.Buy".Translate((offer.Price * quantity).Named("COST"));
            if (VolunUI.DrawActionButton(new Rect(right, r.y + (offer.Permanent || !unlocked ? 24f : 41f), 132f, 33f),
                    label, VolunUI.HeaderBg, VolunUI.DeckBg, accent, accent, active,
                    reason ?? "Volun.Store.Short".Translate().ToString()))
                Confirm(system, hq, offer, quantity, details);
        }
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void Confirm(VolunteerSystemComponent system, Thing hq, SupplyOffer offer, int quantity, string details)
    {
        var map = hq.Map;
        var cost = (offer.Price * quantity).Named("COST");
        string prompt = offer.Permanent
            ? "Volun.Store.UpgradeConfirm".Translate(offer.Title.Named("NAME"), cost) + "\n\n" + details
            : "Volun.Store.Confirm".Translate(offer.Title.Named("NAME"), quantity.Named("QTY"),
                cost, map.Parent.LabelCap.Named("BASE")) + (offer.Model == null ? "" : "\n\n" + details);
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(prompt, () =>
        {
            if (system != VolunteerSystemComponent.GetOrCreate() || hq.Map != map
                || !offer.Unlocked(system) || system.Points < offer.Price * quantity || !QuestPart_VolunSupply.ValidHQ(hq))
            {
                Messages.Message("Volun.Store.Changed".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (offer.TryOrder(system, hq, quantity)) quantities.Remove(offer);
        }));
    }
}
