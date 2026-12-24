using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// Q1 选领袖窗口（PLAN §2.5）：动态列出玩家殖民者，选出义勇军将军
/// （原版 Dialog_NodeTree 无动态列表能力，故自定义 Window）。
/// 窗口本身不落存档；选定结果由 hediff + storyFlags 承载。
/// </summary>
public class Dialog_ChooseLeader : Window
{
    private readonly List<Pawn> candidates;
    private readonly Action<Pawn> onChosen;
    private Pawn selected;
    private Vector2 scrollPos;

    public override Vector2 InitialSize => new Vector2(460f, 620f);

    public Dialog_ChooseLeader(List<Pawn> candidates, Action<Pawn> onChosen)
    {
        this.candidates = candidates;
        this.onChosen = onChosen;
        forcePause = true;
        doCloseX = true;
        closeOnClickedOutside = false;
        absorbInputAroundWindow = true;
    }

    public override void DoWindowContents(Rect inRect)
    {
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(0f, 0f, inRect.width, 34f), "Volunteers.ChooseLeader.Title".Translate());
        Text.Font = GameFont.Small;

        Rect hintRect = new Rect(0f, 38f, inRect.width, 44f);
        Widgets.Label(hintRect, "Volunteers.ChooseLeader.Hint".Translate());

        // 候选列表（滚动）
        Rect listRect = new Rect(0f, 88f, inRect.width, inRect.height - 88f - 44f);
        Rect viewRect = new Rect(0f, 0f, listRect.width - 16f, candidates.Count * 44f);
        Widgets.BeginScrollView(listRect, ref scrollPos, viewRect);
        for (int i = 0; i < candidates.Count; i++)
        {
            Pawn pawn = candidates[i];
            Rect row = new Rect(0f, i * 44f, viewRect.width, 40f);
            if (selected == pawn)
            {
                Widgets.DrawBoxSolid(row, new Color(0.3f, 0.4f, 0.3f, 0.6f));
            }
            string label = $"{pawn.LabelShortCap} — {pawn.ageTracker.AgeBiologicalYears} {pawn.gender.GetLabel()} · {"Volunteers.ChooseLeader.Skills".Translate(pawn.skills.GetSkill(SkillDefOf.Shooting).Level.Named("SHOOTING"), pawn.skills.GetSkill(SkillDefOf.Intellectual).Level.Named("RESEARCH"))}";
            if (Widgets.ButtonText(row, label))
            {
                selected = pawn;
            }
        }
        Widgets.EndScrollView();

        // 底部确认/取消
        Rect confirmRect = new Rect(0f, inRect.height - 40f, inRect.width / 2f - 4f, 36f);
        Rect cancelRect = new Rect(inRect.width / 2f + 4f, inRect.height - 40f, inRect.width / 2f - 4f, 36f);
        if (Widgets.ButtonText(confirmRect, "Volunteers.ChooseLeader.Confirm".Translate(), active: selected != null))
        {
            Pawn chosen = selected;
            Close();
            onChosen(chosen);
        }
        if (Widgets.ButtonText(cancelRect, "Volunteers.ChooseLeader.Cancel".Translate()))
        {
            Close();
        }
    }
}
