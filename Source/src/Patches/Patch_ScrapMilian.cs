using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 废品米莉安的指挥范围和出舱装备。
/// </summary>
[HarmonyPatch]
public static class Patch_ScrapMilian
{
    private static ThingDef MilianLiningDef => DefDatabase<ThingDef>.GetNamedSilentFail("Milian_Lining");

    // 米莉拉按机体名单放行骑士Ⅱ。甲胄骑兵同样只免除距离限制，不扩大机械师的指挥圈。
    [HarmonyPatch(typeof(MechanitorUtility), nameof(MechanitorUtility.InMechanitorCommandRange))]
    [HarmonyPostfix]
    public static void CuirassierCommandRange(Pawn mech, LocalTargetInfo target, ref bool __result)
    {
        if (__result || mech.def != VolunDefOf.Volun_Scrap_Cuirassier.race || !mech.IsColonyMechPlayerControlled)
        {
            return;
        }
        Map map = mech.Map;
        __result = mech.GetOverseer()?.MapHeld == map && target.Cell.InBounds(map)
            && (!target.HasThing || target.Thing.MapHeld == map);
    }

    // 移除本体强穿的羽线内衬，保留培育袍。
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
