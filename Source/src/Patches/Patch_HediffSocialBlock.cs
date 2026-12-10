using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers.Patches;

/// <summary>
/// 修女禁社交（PLAN §2.4）：带 Volun_UnforgettablePast 的 pawn 无法发起或接收社交互动；
/// 摘除 hediff（Q4 治愈）即自动恢复——状态由 hediff 存在性驱动，无需清理代码。
/// </summary>
[HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith))]
public static class Patch_HediffSocialBlock
{
    private static bool Prefix(Pawn_InteractionsTracker __instance, Pawn recipient, Pawn ___pawn)
    {
        // ___pawn 是交互发起者（TryInteractWith 的实例字段）
        if (HasTrauma(___pawn) || HasTrauma(recipient))
        {
            return false; // 拦截：发起者或接收者任一方带创伤均不发生互动
        }
        return true;
    }

    private static bool HasTrauma(Pawn pawn)
    {
        return pawn != null
            && pawn.health?.hediffSet != null
            && pawn.health.hediffSet.HasHediff(VolunDefOf.Volun_UnforgettablePast);
    }
}
