using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 义勇军指挥部入口（PLAN §3.1 入口层）：建成即系统入口（建筑由 Q1 研究图解锁，无需额外权限）。
/// 开窗 action 先消费待触发剧情（Q2/Q3），再打开窗口。
/// </summary>
public class Comp_VolunteerHQ : ThingComp
{
    public override string CompInspectStringExtra()
    {
        return QuestPart_VolunSupply.ValidHQ(parent)
            ? VolunteerSystemComponent.GetOrCreate()?.StoryGuidance()
            : null;
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        foreach (Gizmo g in base.CompGetGizmosExtra())
        {
            yield return g;
        }

        yield return new Command_Action
        {
            defaultLabel = "Volunteers.OpenHQ".Translate(),
            defaultDesc = "Volunteers.OpenHQDesc".Translate(),
            icon = VolunTextures.OpenHQ,
            action = OpenWindow,
        };

        if (QuestPart_VolunSupply.ValidHQ(parent))
        {
            if (FortressRescue.HasPlacement)
            {
                yield return new Command_Action
                {
                    defaultLabel = "Volunteers.Q3.Settle".Translate(),
                    defaultDesc = "Volunteers.Q3.SettleDesc".Translate(),
                    icon = VolunTextures.OpenHQ,
                    action = () => FortressRescue.OpenPlacement(parent.Map),
                };
            }
            foreach (var part in QuestPart_VolunSupply.Active())
            {
                if (!part.CanDeliverAt(parent)) continue;
                yield return new Command_Action
                {
                    defaultLabel = "Volunteers.Supply.Deliver".Translate(),
                    defaultDesc = "Volunteers.Supply.StockTip".Translate(),
                    icon = VolunTextures.OpenHQ,
                    action = ChooseDelivery,
                };
                break;
            }
        }

        if (DebugSettings.godMode && Prefs.DevMode)
        {
            var system = VolunteerSystemComponent.GetOrCreate();
            if (system?.Q3InProgress == true)
            {
                yield return new Command_Action
                {
                    defaultLabel = "Volunteers.HQ.Dev.CompleteQ3".Translate(),
                    action = system.MarkQ3Completed,
                };
            }
            yield return new Command_Action
            {
                defaultLabel = "DEV: +100 点数",
                action = () =>
                {
                    VolunteerSystemComponent.GetOrCreate()?.EarnPoints(100);
                    Messages.Message($"[DEV] points=+100 (total={VolunteerSystemComponent.GetOrCreate()?.TotalPointsEarned})", MessageTypeDefOf.SilentInput, false);
                },
            };
            yield return new Command_Action
            {
                defaultLabel = "DEV: 重置剧情 flags",
                action = () => VolunteerSystemComponent.GetOrCreate()?.DebugResetStoryFlags(),
            };
        }
    }

    private void ChooseDelivery()
    {
        var options = new List<FloatMenuOption>();
        foreach (var part in QuestPart_VolunSupply.Active())
        {
            if (!part.CanDeliverAt(parent)) continue;
            foreach (var option in part.Quote.Supplies)
            {
                int have = VolunteerStock.Count(parent.Map, option.thingDef);
                string label = "Volunteers.Supply.Option".Translate(part.Mission.LabelCap.Named("NAME"),
                    VolunteerMissionDef.OptionLabel(option).Named("GOODS"), have.Named("HAVE"),
                    part.Quote.Reward.Named("POINTS"));
                options.Add(new FloatMenuOption(label, have >= option.count
                    ? () => part.Deliver(parent, option)
                    : null));
            }
        }
        if (options.Count > 0) Find.WindowStack.Add(new FloatMenu(options));
    }

    private void OpenWindow()
    {
        VolunteerSystemComponent system = VolunteerSystemComponent.GetOrCreate();
        if (system == null)
        {
            return;
        }
        system.TryConsumeStoryTriggersOnOpen();
        Find.WindowStack.Add(new Dialog_VolunteerHQ(parent));
    }
}
