using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>队伍到达后才生成候选名单。工时、预计完工时刻和基础经验对所有人相同。</summary>
internal sealed class Dialog_DispatchWorker : Window
{
    private readonly QuestPart_VolunDispatch part;
    private readonly Caravan party;
    private readonly List<Pawn> roster;
    private readonly float freeMass;
    private Vector2 scroll;

    public override Vector2 InitialSize => new(664f, 470f);

    internal Dialog_DispatchWorker(QuestPart_VolunDispatch part, Caravan party)
    {
        this.part = part;
        this.party = party;
        roster = party.PawnsListForReading.FindAll(p => p.RaceProps.Humanlike);
        freeMass = party.MassCapacity - party.MassUsage;
        forcePause = true;
        doCloseX = true;
        doCloseButton = true;
        absorbInputAroundWindow = true;
    }

    public override void DoWindowContents(Rect rect)
    {
        var mission = part.Mission;
        var skill = mission.skill;
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(0, 0, rect.width - 30f, 34f), mission.LabelCap + " · " + DispatchText.Place(mission));
        Text.Font = GameFont.Small;
        string summary = "Volun.Dispatch.Assign".Translate(part.Quote.Requirements(mission).Named("WORK"),
            part.ExpectedFinish.Named("FINISH"), part.Quote.Experience.Named("XP"),
            freeMass.ToString("0.##").Named("MASS"));
        float header = Text.CalcHeight(summary, rect.width);
        Widgets.Label(new Rect(0, 38f, rect.width, header + 2f), summary);
        Rect outer = new Rect(0, 50f + header, rect.width, rect.height - 100f - header);
        const float row = 72f;
        Rect view = new Rect(0f, 0f, outer.width - 18f, row * roster.Count);
        Widgets.BeginScrollView(outer, ref scroll, view);
        float y = 0f;
        foreach (var pawn in roster)
        {
            string problem = part.Blocked(pawn);
            bool eligible = problem == null;
            int level = eligible ? pawn.skills.GetSkill(skill).Level : 0;
            Color accent = !eligible ? VolunUI.TextMuted : level < 8 ? VolunUI.AccentWarn : VolunUI.AccentGreen;
            VolunUI.DrawPanel(new Rect(0f, y, view.width, row - 6f), VolunUI.CardBg, VolunUI.BorderMuted);
            Widgets.ThingIcon(new Rect(6f, y + 7f, 52f, 52f), pawn);
            string label = pawn.LabelShortCap;
            if (eligible) label += $"   ·   {skill.LabelCap} {level}   ·   {DispatchText.Rating(level)}";
            float textWidth = view.width - 202f;
            GUI.color = VolunUI.TextPrimary;
            Widgets.Label(new Rect(65f, y + 7f, textWidth, 24f), label.Truncate(textWidth));
            Text.Font = GameFont.Tiny;
            string details = eligible ? Pay(level) : problem.Translate().ToString();
            GUI.color = accent;
            Widgets.Label(new Rect(65f, y + 34f, textWidth, 23f), details.Truncate(textWidth));
            TooltipHandler.TipRegion(new Rect(65f, y, textWidth, row - 6f), label + "\n" + details);
            Text.Font = GameFont.Small;
            GUI.color = Color.white;
            if (VolunUI.DrawActionButton(new Rect(view.width - 128f, y + 15f, 116f, 36f),
                "Volun.Dispatch.Select".Translate(), VolunUI.HeaderBg, VolunUI.DeckBg, accent, accent, eligible, details))
                Confirm(pawn, level);
            y += row;
        }
        Widgets.EndScrollView();
    }

    private string Pay(int level) => "Volun.Dispatch.Pay".Translate(
        part.Quote.DispatchPoints(level).Named("PAY"), VolunteerQuote.Rations(level).Named("COUNT"),
        DispatchResults.FoodMass(level).ToString("0.##").Named("MASS"));

    private void Confirm(Pawn pawn, int level)
    {
        string text = "Volun.Dispatch.Start".Translate(pawn.LabelShortCap.Named("WORKER"),
            part.Quote.Hours.Named("HOURS"), part.ExpectedFinish.Named("FINISH")) + "\n\n" + Pay(level);
        if (level < 8) text += "\n\n" + "Volun.Dispatch.Low".Translate();
        if (DispatchResults.FoodMass(level) > freeMass)
            text += "\n\n" + "Volun.Dispatch.Heavy".Translate();
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, () =>
        {
            if (part.StartWork(party, pawn)) Close();
        }));
    }
}
