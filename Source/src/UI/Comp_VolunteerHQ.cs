using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 义勇军指挥部入口（PLAN §3.1 入口层）：建成即系统入口（建筑由 Q1 研究图解锁，无需额外权限）。
/// 开窗 action 先消费待触发剧情（Q3/Q4），再打开窗口。
/// </summary>
public class Comp_VolunteerHQ : ThingComp
{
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

        if (DebugSettings.godMode && Prefs.DevMode)
        {
            yield return new Command_Action
            {
                defaultLabel = "DEV: +100 点数",
                action = () =>
                {
                    VolunteerSystemComponent.GetOrCreate()?.EarnPoints(100);
                    Messages.Message($"[DEV] points=+100 (total={VolunteerSystemComponent.GetOrCreate()?.totalPointsEarned})", MessageTypeDefOf.SilentInput, false);
                },
            };
            yield return new Command_Action
            {
                defaultLabel = "DEV: 重置剧情 flags",
                action = () => VolunteerSystemComponent.GetOrCreate()?.DebugResetStoryFlags(),
            };
        }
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
