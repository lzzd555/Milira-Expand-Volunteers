using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 修女创伤/治愈的常态心情（P1 移入 P2 的 ThoughtDefs，PLAN P1 任务 11）。
/// 状态由 hediff 存在性驱动：摘除创伤即自动失效，无需清理代码。
/// </summary>
public class ThoughtWorker_UnforgettablePast : ThoughtWorker
{
    protected override ThoughtState CurrentStateInternal(Pawn p)
    {
        return p.health?.hediffSet?.HasHediff(VolunDefOf.Volun_UnforgettablePast) == true
            ? ThoughtState.ActiveAtStage(0)
            : ThoughtState.Inactive;
    }
}

public class ThoughtWorker_BrightFuture : ThoughtWorker
{
    protected override ThoughtState CurrentStateInternal(Pawn p)
    {
        return p.health?.hediffSet?.HasHediff(VolunDefOf.Volun_BrightFuture) == true
            ? ThoughtState.ActiveAtStage(0)
            : ThoughtState.Inactive;
    }
}
