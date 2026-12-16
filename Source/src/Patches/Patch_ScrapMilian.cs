using System.Linq;
using HarmonyLib;
using Milira;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 废品米莉安兼容补丁：
/// 1) 限制 CompTargetableWeapon.Available：废品单位仅允许装备带指定 weaponTag（Volun_ScrapRanged）的武器，
///    同时覆盖右键菜单与米莉安配置表。
/// 2) 抵消本体 Building_MechGestator.Notify_FormingCompleted 对刚出舱米莉安强穿羽线内衬的逻辑，
///    对废品单位直接移除并销毁该内衬（保留 Milian_GestateRobe 培育袍），使废品米莉安出舱时不自带内衬。
/// </summary>
[HarmonyPatch]
public static class Patch_ScrapMilian
{
    private static ThingDef MilianLiningDef => DefDatabase<ThingDef>.GetNamedSilentFail("Milian_Lining");

    [HarmonyPatch(typeof(CompTargetableWeapon), nameof(CompTargetableWeapon.Available))]
    [HarmonyPostfix]
    public static void CompTargetableWeapon_Available_Postfix(Thing thing, Pawn pawn, ref bool __result)
    {
        if (!ScrapMilianUtility.TryGetRequiredWeaponTag(pawn, out string requiredTag))
        {
            return;
        }
        if (thing?.def?.weaponTags == null)
        {
            __result = false;
            return;
        }
        __result = thing.def.weaponTags.Contains(requiredTag);
    }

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
