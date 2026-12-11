using System.Collections.Generic;
using MiliraVolunteers;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace MiliraVolunteers;

/// <summary>
/// 义勇军指挥部四页窗口（PLAN §2.2/P3）：任务 / 招募 / 据点 / 科技。
/// P3 为骨架 + 真实数据绑定（点数/累计/档位），各页功能 P5/P6 实装。
/// 分页绘制结构参照 Ratkin Underground+ 的 Dialog_RKURadio。
/// </summary>
public class Dialog_VolunteerHQ : Window
{
    private enum Tab { Missions, Recruit, Outposts, Tech }

    private Tab currentTab = Tab.Missions;
    private static readonly Tab[] TabOrder = { Tab.Missions, Tab.Recruit, Tab.Outposts, Tab.Tech };

    public override Vector2 InitialSize => new Vector2(760f, 520f);

    public Dialog_VolunteerHQ()
    {
        doCloseX = true;
        closeOnClickedOutside = false;
        absorbInputAroundWindow = true;
    }

    public override void DoWindowContents(Rect inRect)
    {
        VolunteerSystemComponent system = VolunteerSystemComponent.GetOrCreate();
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(0f, 0f, inRect.width, 34f), "Volunteers.HQ.Title".Translate());
        Text.Font = GameFont.Small;

        // 顶部状态条：点数 / 累计 / 将军档位
        Rect statusRect = new Rect(0f, 36f, inRect.width, 24f);
        GUI.color = new Color(1f, 0.9f, 0.5f);
        Widgets.Label(statusRect, "Volunteers.HQ.Status".Translate(
            (system?.points ?? 0).Named("POINTS"),
            (system?.totalPointsEarned ?? 0).Named("TOTAL"),
            (system?.GeneralAbilityTier ?? 0).Named("TIER")));
        GUI.color = Color.white;

        // 页签行
        float tabWidth = (inRect.width - 20f) / TabOrder.Length;
        for (int i = 0; i < TabOrder.Length; i++)
        {
            var tab = TabOrder[i];
            Rect tabRect = new Rect(i * tabWidth, 66f, tabWidth - 4f, 30f);
            bool selected = tab == currentTab;
            if (Widgets.ButtonText(tabRect, TabLabel(tab)))
            {
                if (currentTab != tab)
                {
                    currentTab = tab;
                }
            }
            if (selected)
            {
                Widgets.DrawBoxSolid(tabRect, new Color(0.25f, 0.3f, 0.35f, 0.6f));
            }
        }

        // 内容区
        Rect content = new Rect(0f, 104f, inRect.width, inRect.height - 104f);
        Widgets.DrawBoxSolid(content, new Color(0.15f, 0.17f, 0.2f, 0.4f));
        switch (currentTab)
        {
            case Tab.Missions: DrawMissions(content, system); break;
            case Tab.Recruit: DrawRecruit(content, system); break;
            case Tab.Outposts: DrawOutposts(content, system); break;
            case Tab.Tech: DrawTech(content, system); break;
        }
    }

    private static string TabLabel(Tab tab)
    {
        return tab switch
        {
            Tab.Missions => "Volunteers.HQ.TabMissions".Translate(),
            Tab.Recruit => "Volunteers.HQ.TabRecruit".Translate(),
            Tab.Outposts => "Volunteers.HQ.TabOutposts".Translate(),
            Tab.Tech => "Volunteers.HQ.TabTech".Translate(),
            _ => "?",
        };
    }

    private static void DrawMissions(Rect rect, VolunteerSystemComponent system)
    {
        var list = new Listing_Standard();
        list.Begin(rect.ContractedBy(16f));
        list.Label("Volunteers.HQ.Missions.Header".Translate());
        list.GapLine();
        list.Label("Volunteers.HQ.Missions.Placeholder".Translate());
        list.Label("Volunteers.HQ.Missions.PoolState".Translate(0.Named("COUNT")));
        list.End();
    }

    private static void DrawRecruit(Rect rect, VolunteerSystemComponent system)
    {
        var list = new Listing_Standard();
        list.Begin(rect.ContractedBy(16f));
        list.Label("Volunteers.HQ.Recruit.Header".Translate());
        list.GapLine();
        list.Label("Volunteers.HQ.Recruit.Placeholder".Translate());
        list.Label("Volunteers.HQ.Recruit.ExiledState".Translate((system?.totalPointsEarned ?? 0).Named("TOTAL")));
        list.End();
    }

    private static void DrawOutposts(Rect rect, VolunteerSystemComponent system)
    {
        var list = new Listing_Standard();
        list.Begin(rect.ContractedBy(16f));
        list.Label("Volunteers.HQ.Outposts.Header".Translate());
        list.GapLine();
        list.Label("Volunteers.HQ.Outposts.Placeholder".Translate());
        list.Label("Volunteers.HQ.Outposts.State".Translate((system?.outposts?.Count ?? 0).Named("COUNT")));
        list.End();
    }

    private const int Scrap1BlueprintCost = 100;

    private static void DrawTech(Rect rect, VolunteerSystemComponent system)
    {
        var list = new Listing_Standard();
        list.Begin(rect.ContractedBy(16f));
        list.Label("Volunteers.HQ.Tech.Header".Translate());
        list.GapLine();
        list.Label("Volunteers.HQ.Tech.State".Translate((system?.unlockedResearches?.Count ?? 0).Named("COUNT")));
        list.Gap(8f);

        // Volun_Tech_Scrap1（破旧废品：废品 1 & 废品 2）蓝图兑换
        ResearchProjectDef scrap1 = VolunDefOf.Volun_Tech_Scrap1;
        bool baseDone = VolunDefOf.Volun_Tech_Base?.IsFinished == true;
        bool scrap1Done = scrap1?.IsFinished == true;
        int currentPoints = system?.points ?? 0;

        Rect cardRect = list.GetRect(88f);
        Widgets.DrawBoxSolid(cardRect, new Color(0.10f, 0.12f, 0.15f, 0.75f));
        Widgets.DrawBox(cardRect);

        Rect inner = cardRect.ContractedBy(10f);
        Rect infoRect = new Rect(inner.x, inner.y, inner.width - 170f, inner.height);
        Rect btnRect = new Rect(inner.xMax - 155f, inner.y + 16f, 155f, 36f);

        Text.Font = GameFont.Small;
        Widgets.Label(new Rect(infoRect.x, infoRect.y, infoRect.width, 24f), "Volunteers.HQ.Tech.Scrap1Title".Translate(Scrap1BlueprintCost.Named("COST")));
        GUI.color = new Color(0.82f, 0.85f, 0.88f);
        Widgets.Label(new Rect(infoRect.x, infoRect.y + 24f, infoRect.width, 44f), "Volunteers.HQ.Tech.Scrap1Desc".Translate());
        GUI.color = Color.white;

        if (scrap1Done)
        {
            GUI.color = new Color(0.6f, 0.9f, 0.6f);
            Widgets.ButtonText(btnRect, "Volunteers.HQ.Tech.Mastered".Translate(), active: false);
            GUI.color = Color.white;
        }
        else if (!baseDone)
        {
            GUI.color = Color.gray;
            Widgets.ButtonText(btnRect, "Volunteers.HQ.Tech.NeedBase".Translate(), active: false);
            GUI.color = Color.white;
        }
        else if (currentPoints < Scrap1BlueprintCost)
        {
            GUI.color = new Color(0.95f, 0.7f, 0.55f);
            Widgets.ButtonText(btnRect, "Volunteers.HQ.Tech.NeedPoints".Translate(Scrap1BlueprintCost.Named("COST")), active: false);
            GUI.color = Color.white;
        }
        else if (Widgets.ButtonText(btnRect, "Volunteers.HQ.Tech.Exchange".Translate(Scrap1BlueprintCost.Named("COST"))))
        {
            if (system != null && scrap1 != null)
            {
                system.points -= Scrap1BlueprintCost;
                ResearchGate.UnlockResearch(scrap1);
                Find.ResearchManager.FinishProject(scrap1, doCompletionDialog: false, researcher: null, doCompletionLetter: false);
                SoundDefOf.ResearchStart.PlayOneShotOnCamera();
                Messages.Message("Volunteers.HQ.Tech.UnlockedMsg".Translate(scrap1.LabelCap), MessageTypeDefOf.PositiveEvent, false);
            }
        }

        list.Gap(12f);
        GUI.color = new Color(0.7f, 0.72f, 0.75f);
        list.Label("Volunteers.HQ.Tech.FuturePlaceholder".Translate());
        GUI.color = Color.white;
        list.End();
    }
}
