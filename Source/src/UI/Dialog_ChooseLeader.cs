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
        closeOnAccept = true;
        closeOnClickedOutside = false;
        absorbInputAroundWindow = true;
    }

    public override void OnAcceptKeyPressed()
    {
        Event.current.Use();
        Confirm();
    }

    private void Confirm()
    {
        if (selected == null) return;
        Pawn chosen = selected;
        Close();
        onChosen(chosen);
    }

    public override void DoWindowContents(Rect inRect)
    {
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(0f, 0f, inRect.width, 34f), "Volunteers.ChooseLeader.Title".Translate());
        Text.Font = GameFont.Small;

        Rect hintRect = new Rect(0f, 38f, inRect.width, 44f);
        Widgets.Label(hintRect, "Volunteers.ChooseLeader.Hint".Translate());

        // 候选列表（滚动）
        Rect statusRect = new Rect(0f, inRect.height - 82f, inRect.width, 32f);
        Rect listRect = new Rect(0f, 88f, inRect.width, statusRect.y - 96f);
        Rect viewRect = new Rect(0f, 0f, listRect.width - 16f, candidates.Count * 44f);
        var ev = Event.current;
        if (ev.type == EventType.KeyDown && !ev.alt && !ev.control && !ev.command && candidates.Count > 0)
        {
            int index = ev.keyCode switch
            {
                KeyCode.UpArrow => Math.Max(0, candidates.IndexOf(selected) - 1),
                KeyCode.DownArrow => Math.Min(candidates.Count - 1, candidates.IndexOf(selected) + 1),
                >= KeyCode.Alpha1 and <= KeyCode.Alpha9 => ev.keyCode - KeyCode.Alpha1,
                _ => -1
            };
            if (index >= 0 && index < candidates.Count)
            {
                selected = candidates[index];
                float top = index * 44f;
                scrollPos.y = Mathf.Clamp(scrollPos.y, Mathf.Max(0f, top + 40f - listRect.height), top);
                ev.Use();
            }
        }
        Widgets.BeginScrollView(listRect, ref scrollPos, viewRect);
        for (int i = 0; i < candidates.Count; i++)
        {
            Pawn pawn = candidates[i];
            Rect row = new Rect(0f, i * 44f, viewRect.width, 40f);
            string label = $"{pawn.LabelShortCap} — {pawn.ageTracker.AgeBiologicalYears} {pawn.gender.GetLabel()} · {"Volunteers.ChooseLeader.Skills".Translate(pawn.skills.GetSkill(SkillDefOf.Shooting).Level.Named("SHOOTING"), pawn.skills.GetSkill(SkillDefOf.Intellectual).Level.Named("RESEARCH"))}";
            if (i < 9) label = $"{i + 1}  {label}";
            if (VolunUI.DrawDeckTabButton(row, label.Truncate(row.width - 16f), selected == pawn))
            {
                selected = pawn;
            }
        }
        Widgets.EndScrollView();

        // 名单滚动后仍可核对当前人选。
        string status = selected == null ? "Volunteers.ChooseLeader.Prompt".Translate()
            : "Volunteers.ChooseLeader.Selected".Translate(selected.LabelShortCap.Named("NAME"));
        VolunUI.DrawBadge(statusRect, status.Truncate(statusRect.width - 16f), VolunUI.DeckBg,
            selected == null ? VolunUI.BorderMuted : VolunUI.AccentGold,
            selected == null ? VolunUI.TextSecondary : VolunUI.AccentGold);

        // 底部确认/取消
        Rect confirmRect = new Rect(0f, inRect.height - 40f, inRect.width / 2f - 4f, 36f);
        Rect cancelRect = new Rect(inRect.width / 2f + 4f, inRect.height - 40f, inRect.width / 2f - 4f, 36f);
        if (VolunUI.DrawActionButton(confirmRect, "Volunteers.ChooseLeader.Confirm".Translate(),
                VolunUI.CardBg, VolunUI.HeaderBg, VolunUI.AccentGold, VolunUI.TextPrimary, active: selected != null))
        {
            Confirm();
            return;
        }
        if (Widgets.ButtonText(cancelRect, "Volunteers.ChooseLeader.Cancel".Translate()))
        {
            Close();
        }
    }
}
