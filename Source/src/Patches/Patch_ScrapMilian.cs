using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 废品米莉安兼容补丁：
/// 抵消本体 Building_MechGestator.Notify_FormingCompleted 对刚出舱米莉安强穿羽线内衬的逻辑，
/// 对废品单位直接移除并销毁该内衬（保留 Milian_GestateRobe 培育袍），使废品米莉安出舱时不自带内衬。
/// </summary>
[HarmonyPatch]
public static class Patch_ScrapMilian
{
    private static ThingDef MilianLiningDef => DefDatabase<ThingDef>.GetNamedSilentFail("Milian_Lining");

    [HarmonyPatch(typeof(Building_MechGestator), nameof(Building_MechGestator.Notify_FormingCompleted))]
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Low)]
    public static void Gestator_NotifyFormingCompleted_Postfix(Building_MechGestator __instance)
    {
        Pawn pawn = __instance?.innerContainer?.FirstOrDefault(t => t is Pawn) as Pawn;
        if (pawn == null || pawn.ageTracker == null || pawn.ageTracker.AgeChronologicalTicks != 0)
        {
            return;
        }
        if (!ScrapMilianUtility.IsScrapMilian(pawn) || pawn.apparel == null)
        {
            return;
        }
        ThingDef liningDef = MilianLiningDef;
        if (liningDef == null)
        {
            return;
        }
        foreach (Apparel lining in pawn.apparel.WornApparel.Where(a => a.def == liningDef).ToList())
        {
            pawn.apparel.Remove(lining);
            lining.Destroy();
        }
    }
}
