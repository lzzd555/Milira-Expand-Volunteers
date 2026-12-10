using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 恐惧扫描参数（PLAN §2.4）：参数化便于平衡调整。
/// </summary>
public class HediffCompProperties_FearOfMilira : HediffCompProperties
{
    /// <summary>扫描间隔（tick）。</summary>
    public int scanIntervalTicks = 250;

    /// <summary>感知半径（格）。</summary>
    public float radius = 5f;

    /// <summary>每次检测的触发概率（检测到族人时）。</summary>
    public float baseChancePerScan = 0.15f;

    public HediffCompProperties_FearOfMilira()
    {
        compClass = typeof(HediffComp_FearOfMilira);
    }
}

/// <summary>
/// 修女创伤恐惧（PLAN §2.4）：挂 Volun_UnforgettablePast 上；
/// 每 250 tick 扫半径 5 格内的米莉拉/米莉安 → 概率触发 Volun_PanicBreakdown（恐惧崩溃）。
/// 治愈摘除 hediff 即组件随之消失，逻辑自动停止——无需清理代码。
/// </summary>
public class HediffComp_FearOfMilira : HediffComp
{
    private int nextScanTick;

    private HediffCompProperties_FearOfMilira Props => (HediffCompProperties_FearOfMilira)props;

    public override void CompPostTick(ref float severityAdjustment)
    {
        base.CompPostTick(ref severityAdjustment);
        Pawn pawn = parent.pawn;
        if (pawn == null || !pawn.Spawned || pawn.Dead)
        {
            return;
        }
        if (nextScanTick == 0)
        {
            nextScanTick = Find.TickManager.TicksGame + Props.scanIntervalTicks;
            return;
        }
        if (Find.TickManager.TicksGame < nextScanTick)
        {
            return;
        }
        nextScanTick = Find.TickManager.TicksGame + Props.scanIntervalTicks;

        if (!AnyMiliraNearby(pawn, Props.radius))
        {
            return;
        }
        if (Rand.Chance(Props.baseChancePerScan))
        {
            TriggerPanicBreakdown(pawn);
        }
    }

    public override void CompExposeData()
    {
        base.CompExposeData();
        Scribe_Values.Look(ref nextScanTick, "nextScanTick", 0);
    }

    private static bool IsMiliraRace(ThingDef def)
    {
        // 本体种族：米莉拉 Milira_Race；米莉安系列 Milian_Mechanoid_*（Pawn/Knight/Bishop/Rook/King/特型）
        return def != null && (def.defName == "Milira_Race" || def.defName.StartsWith("Milian_"));
    }

    private static bool AnyMiliraNearby(Pawn pawn, float radius)
    {
        foreach (Pawn other in pawn.Map.mapPawns.AllPawnsSpawned)
        {
            if (other == pawn || other.Dead)
            {
                continue;
            }
            if (!IsMiliraRace(other.def))
            {
                continue;
            }
            if (other.Position.DistanceToSquared(pawn.Position) <= radius * radius)
            {
                return true;
            }
        }
        return false;
    }

    private static void TriggerPanicBreakdown(Pawn pawn)
    {
        if (pawn.InMentalState)
        {
            return; // 已在崩溃/其他精神状态中
        }
        // 强制触发：恐惧崩溃不走随机精神崩溃抗性（创伤驱动，PLAN §2.4）
        pawn.mindState.mentalStateHandler.TryStartMentalState(VolunDefOf.Volun_PanicBreakdown, forced: true);
    }
}
