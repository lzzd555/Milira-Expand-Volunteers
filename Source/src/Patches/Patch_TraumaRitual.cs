using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers.Patches;

internal static class Patch_TraumaRitual
{
    private static bool Blocked(Pawn pawn, Precept_Ritual ritual)
    {
        // 分娩、起航和皇权活动也使用原版仪式分工界面。
        var def = ritual?.def;
        return def != null && def != PreceptDefOf.ChildBirth && def != PreceptDefOf.GravshipLaunch
            && def != PreceptDefOf.ThroneSpeech && def != PreceptDefOf.AnimaTreeLinking
            && pawn?.health?.hediffSet?.HasHediff(VolunDefOf.Volun_UnforgettablePast) == true;
    }

    private static TaggedString Reason(Pawn pawn) =>
        "Volunteers.Q2.RitualBlocked".Translate(pawn.Named("PAWN"));

    // 自动分配、手动指派和必需角色的开场检查共用此重载。role 为空时检查旁观资格。
    [HarmonyPatch(typeof(RitualRoleAssignments), nameof(RitualRoleAssignments.PawnNotAssignableReason),
        new[] { typeof(Pawn), typeof(RitualRole), typeof(Precept_Ritual), typeof(RitualRoleAssignments),
            typeof(TargetInfo), typeof(bool) },
        new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal,
            ArgumentType.Normal, ArgumentType.Out })]
    private static class Assignment
    {
        private static bool Prefix(Pawn p, Precept_Ritual ritual, ref bool stillAddToPawnList, ref string __result)
        {
            if (!Blocked(p, ritual)) return true;
            stillAddToPawnList = false;
            __result = Reason(p);
            return false;
        }
    }

    // 原版对选中、指定和必需人员会直接返回 true，跳过普通分工检查。
    [HarmonyPatch(typeof(RitualRoleAssignments), nameof(RitualRoleAssignments.CanParticipate))]
    private static class Participation
    {
        private static bool Prefix(RitualRoleAssignments __instance, Pawn pawn, ref TaggedString reason, ref bool __result)
        {
            if (!Blocked(pawn, __instance.Ritual)) return true;
            reason = Reason(pawn);
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(GatheringsUtility), nameof(GatheringsUtility.ShouldPawnKeepAttendingRitual))]
    private static class Attendance
    {
        private static void Postfix(Pawn p, Precept_Ritual ritual, ref bool __result)
        {
            if (__result && Blocked(p, ritual)) __result = false;
        }
    }
}
